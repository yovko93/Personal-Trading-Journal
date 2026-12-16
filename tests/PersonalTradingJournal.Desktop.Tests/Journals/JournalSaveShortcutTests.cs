using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Desktop.Views.Calendar;
using PersonalTradingJournal.Desktop.Views.Journals;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalSaveShortcutTests
{
    [Fact]
    public async Task ControlSFromTheTextFieldCompletesExistingDraftsInJournalAndCalendar()
    {
        const string host = "PTJ_JOURNAL_SHORTCUT_TEST_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(JournalSaveShortcutTests), "journal-shortcuts", host,
                TimeSpan.FromMinutes(2), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }

        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var calendar = await CalendarSummaryFixture.CreateAsync(journalRepository: db.Repository,
            journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>());
        var day = calendar.Weeks[0].Days[5];
        var first = (await db.Repository.CreateAsync(new(day.Date, null, "Calendar draft", IsDraft: true))).Journal!.Entry;
        var second = (await db.Repository.CreateAsync(new(day.Date.AddDays(1), null, "Journal draft", IsDraft: true))).Journal!.Entry;
        await calendar.SelectDayCommand.ExecuteAsync(day);
        await calendar.OpenDayJournalCommand.ExecuteAsync(Assert.Single(calendar.DayJournals));
        var journal = await db.OpenEditorAsync(second.TradingDate);
        await CalendarStaTest.RunAsync(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            System.Windows.Application.Current.Resources = CalendarViewLayoutTests.SharedThemeResources("Light");
            var trace = new UiCaseTrace("Journal Ctrl+S");
            using var source = new HwndSource(new HwndSourceParameters("Journal shortcut")
                { WindowStyle = 0, Width = 1000, Height = 720 });
            var dayView = new CalendarDayDetailsView { DataContext = calendar };
            source.RootVisual = dayView;
            Flush();
            var inline = Assert.IsType<InlineJournalView>(InlineJournalViewTests.FindInlineView(dayView));
            SaveFromField((TextBox)inline.FindName("InlineText"), calendar.InlineJournal!, "Calendar draft");
            trace.Pump(() => calendar.JournalLoadTask);
            Assert.False(Assert.Single(calendar.DayJournals).Details.Entry.IsDraft);
            var view = new JournalView { DataContext = journal };
            source.RootVisual = view;
            Flush();
            SaveFromField((TextBox)view.FindName("JournalText"), journal, "Journal draft");
            source.RootVisual = null;
            calendar.Deactivate();

            void SaveFromField(TextBox field, JournalViewModel editor, string text)
            {
                Assert.Equal(text, field.Text);
                Assert.True(field.IsVisible && !field.IsReadOnly);
                Assert.True(editor.IsDraft && editor.IsEditorOpen);
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.S) { RoutedEvent = Keyboard.KeyDownEvent };
                SyntheticKeyboardState.WithControl(() => field.RaiseEvent(key));
                Assert.True(key.Handled);
                trace.Pump(() => editor.SaveCommand.ExecutionTask!);
                Assert.False(editor.IsEditorOpen);
            }
        }, "Ctrl+S from the Journal and Calendar text fields");
        foreach (var draft in new[] { first, second })
        {
            var saved = (await db.Repository.GetAsync(draft.TradingDate))!.Entry;
            Assert.Equal(draft.Id, saved.Id);
            Assert.Equal(draft.Text, saved.Text);
            Assert.False(saved.IsDraft);
        }
    }

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
}
