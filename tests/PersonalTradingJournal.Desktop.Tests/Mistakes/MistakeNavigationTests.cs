using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.Notebook;
using PersonalTradingJournal.Desktop.Tests.Setups;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Mistakes;

namespace PersonalTradingJournal.Desktop.Tests.Mistakes;

[Collection(ExclusiveWpfCollection.Name)]
[Trait(ExclusiveWpfCollection.Trait, ExclusiveWpfCollection.Value)]
public sealed class MistakeNavigationTests
{
    [Fact]
    public async Task LastRowReturnsKeyboardFocusAfterViewEditAndConflict()
    {
        const string host = "PTJ_MISTAKE_NAVIGATION_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(MistakeNavigationTests), "mistake-navigation", host,
                TimeSpan.FromSeconds(60), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }

        await CalendarStaTest.RunAsync(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown,
                Resources = CalendarViewLayoutTests.SharedThemeResources("Dark") };
            var now = DateTimeOffset.UnixEpoch;
            var rows = Enumerable.Range(1, 25).Select(n => new TradingMistakeListItem(
                Guid.NewGuid(), $"Entry {n}", null, true, now, now)).ToArray();
            var reader = new FakeTradingMistakeReader { DetailsToReturn = rows[^1].ToDetails() };
            reader.EnqueueResult(rows);
            var vm = TradingMistakesViewModelTests.Create(reader);
            vm.EnsureLoadedAsync().GetAwaiter().GetResult();
            var view = new TradingMistakesView { DataContext = vm };
            var window = NotebookMenuLayout.Window(view, 460, 680);
            try
            {
                window.Show();
                window.UpdateLayout();
                var last = SetupExampleViewTests.Children(view).OfType<Button>().Single(b =>
                    b.Name == "RowView" && Equals(b.CommandParameter, rows[^1].Id));
                var scroll = (ScrollViewer)view.FindName("PageScroll");
                UiKeyboardProbe.Space(last);
                var close = (Button)view.FindName("CloseMistake");
                Until(() => close.IsKeyboardFocused && scroll.VerticalOffset == 0);
                UiKeyboardProbe.Space(close);
                Until(() => last.IsKeyboardFocused && scroll.VerticalOffset > 0);
                var more = ((StackPanel)last.Parent).Children.OfType<Button>().Single(b => b.Name == "RowMore");
                UiKeyboardProbe.Space(more);
                Until(() => more.ContextMenu.IsOpen);
                var edit = more.ContextMenu.Items.OfType<MenuItem>().Single(item => item.Name == "RowEdit");
                Until(() => edit.IsLoaded && edit.IsVisible && edit.IsEnabled);
                Assert.True(edit.Focus());
                edit.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(edit),
                    Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
                var input = (TextBox)view.FindName("MistakeNameInput");
                Until(() => input.IsKeyboardFocused && scroll.VerticalOffset == 0);
                Assert.Equal(rows[^1].Name, input.Text);
                input.Text = "My draft";
                var save = SetupExampleViewTests.Children(view).OfType<Button>().Single(b => ReferenceEquals(b.Command, vm.EditorSave));
                UiKeyboardProbe.Space(save);
                Until(() => vm.Missing && ((TextBlock)view.FindName("EditError")).IsKeyboardFocused);
                Assert.Equal("My draft", input.Text);
                var cancel = SetupExampleViewTests.Children(view).OfType<Button>().Single(b => ReferenceEquals(b.Command, vm.EditorCancel));
                UiKeyboardProbe.Space(cancel);
                Until(() => last.IsKeyboardFocused && scroll.VerticalOffset > 0);
            }
            finally { window.Close(); app.Shutdown(); }
        });
    }

    private static void Until(Func<bool> predicate, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(predicate))] string? condition = null)
    {
        var clock = Stopwatch.StartNew();
        while (!predicate() && clock.Elapsed < TimeSpan.FromSeconds(4))
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Assert.True(predicate(), condition);
    }
}
