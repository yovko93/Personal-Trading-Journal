using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Desktop.Views.Journals;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Journals;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Storage;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

[Collection(ExclusiveWpfCollection.Name)]
[Trait(ExclusiveWpfCollection.Trait, ExclusiveWpfCollection.Value)]
public sealed class JournalViewTests
{
    // Owned only by this test's STA and released before that dispatcher shuts down.
    // The application shares styles between page instances too; reparsing the same
    // resource XML for all detached views adds work unrelated to their assertions.
    private readonly Dictionary<string, ResourceDictionary> _themes = new();

    [Fact]
    public async Task CompiledEditorBindingsScopeVetoAndLightDarkNormalHighDpiLayouts()
    {
        const string text = "  Plan\r\n\nТърпение 📈\t  ";
        var cases = new[] { ("Light", 960, 96), ("Dark", 960, 96), ("Light", 480, 240), ("Dark", 480, 240) };
        var editors = new List<JournalViewModel>();
        foreach (var _ in cases) editors.Add(await CreateAsync(text));
        var dialogs = new FakeDialogService();
        var dateEditors = new[] { await CreateAsync("saved", dialogs), await CreateAsync("saved", dialogs) };
        var empty = await CreateAsync(null);
        var tradeEditors = new[] { await WithTradeAsync(), await WithTradeAsync() };
        var recovery = new List<JournalViewModel>();
        var unreadable = new List<JournalViewModel>();
        if (Environment.GetEnvironmentVariable("PTJ_JOURNAL_EDITOR_TEST_HOST") == "1")
        {
            var temp = Directory.CreateTempSubdirectory("PTJ-Recovery-Layout-");
            try
            {
                var paths = new LocalApplicationPaths(temp.FullName);
                var store = new JournalRecoveryStore(paths);
                var slot = store.Open(new(2026, 9, 9), null);
                Assert.True(slot.TryReplace(new(Guid.NewGuid(), null, null, null, "Pending", "", "", "")));
                foreach (var _ in cases)
                {
                    var vm = await CreateAsync(null, recovery: store);
                    vm.OpenEditorCommand.Execute(null);
                    await vm.FocusTask;
                    recovery.Add(vm);
                }
                File.WriteAllBytes(Assert.Single(Directory.GetFiles(Path.Combine(paths.DataDirectory, "JournalRecovery"), "*.dpapi")), [1, 2, 3]);
                foreach (var _ in cases)
                {
                    var vm = await CreateAsync(null, recovery: store);
                    vm.OpenEditorCommand.Execute(null);
                    await vm.FocusTask;
                    unreadable.Add(vm);
                }
            }
            finally { temp.Delete(recursive: true); }
        }
        string longText = string.Join("\n", Enumerable.Range(1, 45).Select(i => $"Journal line {i}: full saved content remains readable without ellipsis."));
        var longNotes = new List<JournalViewModel>();
        foreach (var _ in cases) longNotes.Add(await CreateAsync(longText));
        var reviews = new List<(JournalViewModel Draft, JournalViewModel Completed)>();
        foreach (var _ in cases)
        {
            reviews.Add((await CreateAsync("", review: new("I followed the plan.", "", "")),
                await CreateAsync("", draft: false, review: new("  I waited for my entry.\r\n", "I chased one Trade.", "I will wait for confirmation."))));
        }
        await OnSta(() =>
        {
            // One Application and STA for this supervised child, matching production BAML's
            // application-level StaticResource lookup without polluting the main test host.
            _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                for (int i = 0; i < cases.Length; i++)
                {
                    var (theme, width, dpi) = cases[i];
                    CheckLayout(editors[i], text, theme, width, dpi);
                    CheckReviewLayout(reviews[i].Draft, theme, width, dpi, completed: false);
                    CheckReviewLayout(reviews[i].Completed, theme, width, dpi, completed: true);
                    CheckLongSavedNotes(longNotes[i], longText, theme, width, dpi);
                    CheckRecoveryLayout(recovery[i], theme, width, dpi);
                    CheckRecoveryLayout(unreadable[i], theme, width, dpi, unreadable: true);
                }
                CheckDateInput(dateEditors[0], dialogs, "en-US");
                CheckDateInput(dateEditors[1], dialogs, "bg-BG");
                CheckEmptyAndValidation(empty);
                var previous = SynchronizationContext.Current;
                try
                {
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                    CheckTradeReturn(tradeEditors[0], "Light", 480, 240);
                    CheckTradeReturn(tradeEditors[1], "Dark", 960, 96);
                }
                finally { SynchronizationContext.SetSynchronizationContext(previous); }
                Assert.Equal(2, _themes.Count);
                Assert.NotSame(_themes["Light"], _themes["Dark"]);
            }
            finally
            {
                using (CalendarStaTest.Phase("Journal fixture cleanup"))
                using (CalendarStaTest.Timing("Journal fixture cleanup")) _themes.Clear();
            }
        });
    }

    private static async Task<JournalViewModel> WithTradeAsync()
    {
        var close = new DateTimeOffset(2026, 9, 8, 22, 0, 0, TimeSpan.Zero).AddTicks(9_876_543);
        const decimal entry = 100.9876m, exit = 110.9876m;
        var trade = new TradeListItem(Guid.NewGuid(), Guid.NewGuid(), "Demo", Guid.NewGuid(), "ES", TradeDirection.Long,
            TradeStatus.Closed, close.AddMinutes(-5), close, 0m, entry, exit, null, 10m, null, "USD", 1m);
        var reader = new FakeTradingCalendarDayReader
        {
            Handler = (q, ct) => Task.FromResult(TradingCalendarDayDetails.Create(q, close >= q.ClosedFromUtc ? [trade] : [], ct))
        };
        var details = new FakeTradeDetailReader();
        var detail = new TradeDetail(trade.Id, trade.TradingAccountId, "Demo", trade.InstrumentId, "ES", "Test instrument",
            null, null, null, trade.Direction, trade.Status, trade.OpenedAtUtc, close, 0m, entry, exit, null, 10m, null, 1m, "USD",
            [new(Guid.NewGuid(), 1, trade.OpenedAtUtc, ExecutionSide.Buy, 1m, entry, null, null, null, null, null, null),
             new(Guid.NewGuid(), 2, close, ExecutionSide.Sell, 1m, exit, null, null, null, null, null, null)], "Test description");
        details.EnqueueResult(detail);
        details.EnqueueResult(detail);
        var vm = new JournalViewModel(new ReadRepository("Saved", true, null, false), new FakeTradingAccountReader(),
            new FakeDialogService(), new JournalTradeContextViewModel(reader, new FakeTradingAccountReader(), details), new FixedTimeProvider());
        await vm.ActivateAsync();
        vm.OpenEditorCommand.Execute(null);
        await vm.FocusTask;
        return vm;
    }

    private void CheckTradeReturn(JournalViewModel vm, string theme, int width, int dpi)
    {
        using var phase = CalendarStaTest.Phase($"Trade Details return {theme}/{width}");
        var trace = new UiCaseTrace("Journal Trade Details");
        var (view, root) = Layout(vm, theme, width);
        using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Journal")
            { WindowStyle = 0, Width = width, Height = 720 });
        // The native window is sized in physical pixels. Keep the fixture dimensions in DIPs at any host scale.
        root.Width = width;
        root.Height = 720;
        source.SizeToContent = SizeToContent.WidthAndHeight;
        source.RootVisual = root;
        Flush();
        Assert.Equal(width, view.ActualWidth, 1);
        Assert.Equal(720, view.ActualHeight, 1);
        var editor = (TextBox)view.FindName("JournalText");
        editor.Text = "Unsaved text for review";
        editor.Select(8, 4);
        var context = (JournalTradeContextView)view.FindName("DayTrades");
        var period = (ComboBox)context.FindName("TradePeriod");
        Assert.Equal(1, period.SelectedIndex);
        period.SelectedIndex = 0;
        trace.Pump(() => vm.TradeContext.LoadTask);
        Assert.True(vm.TradeContext.IsEmpty);
        period.SelectedIndex = 1;
        trace.Pump(() => vm.TradeContext.LoadTask);
        Assert.Equal(JournalTradePeriod.TradingSession, vm.TradeContext.Period);
        var instant = new DateTimeOffset(2026, 9, 8, 22, 0, 0, TimeSpan.Zero);
        Assert.Equal(LocalClock.Text(instant, "yyyy-MM-dd\nHH:mm:ss"), Assert.Single(vm.TradeContext.Rows).ClosingTime);
        var expander = (Expander)context.FindName("TradeDetailsTable");
        expander.IsExpanded = true;
        Flush();
        var page = (ScrollViewer)view.FindName("JournalScroller");
        var table = (ScrollViewer)context.FindName("ContextScroller");
        var open = Assert.Single(Descendants(table).OfType<Button>(), b => Equals(b.Content, "View"));
        var details = (JournalTradeDetailsView)view.FindName("TradeDetails");
        var back = (Button)details.FindName("BackToJournal");
        Assert.Same(vm.TradeContext.CloseTradeCommand, back.Command);
        bool focusedWhenVisible = false;
        back.GotFocus += (_, _) => focusedWhenVisible = back.IsVisible && back.IsEnabled;
        foreach (bool escape in new[] { false, true })
        {
            focusedWhenVisible = false;
            open.Focus();
            page.ScrollToBottom();
            table.ScrollToHorizontalOffset(12);
            Flush();
            double y = page.VerticalOffset, x = table.HorizontalOffset;
            Assert.True(y > 0 && x > 0);
            open.Command.Execute(open.CommandParameter);
            trace.Pump(() => vm.TradeContext.ViewTradeCommand.ExecutionTask!);
            Flush();
            Assert.True(details.IsVisible && back.IsEnabled);
            Assert.False(page.IsEnabled);
            Assert.True(focusedWhenVisible);
            var focused = FocusManager.GetFocusedElement(FocusManager.GetFocusScope(details));
            Assert.Same(back, focused);
            Assert.DoesNotContain(Descendants(details), item => item is TextBox);
            var labels = Descendants(details).OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("Test description", labels);
            Assert.Contains(labels, t => t.Contains("Estimated Net"));
            Assert.Contains("Opened " + LocalClock.Stamp(instant.AddMinutes(-5)), labels);
            Assert.Contains("Closed " + LocalClock.Stamp(instant), labels);
            Assert.Contains(LocalClock.Stamp(instant.AddMinutes(-5)), labels);
            Assert.Contains(LocalClock.Stamp(instant), labels);
            Assert.Contains("Average entry 100", labels);
            Assert.Contains("Average exit 110", labels);
            Assert.Contains("Price 100.9876", labels);
            Assert.Contains("Price 110.9876", labels);
            Assert.Equal(100.9876m, vm.TradeContext.Detail!.AverageEntryPrice);
            Assert.Equal(110.9876m, vm.TradeContext.Detail.AverageExitPrice);
            Assert.Contains("Buy", labels);
            Assert.Contains("Sell", labels);
            if (escape)
            {
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                focused.RaiseEvent(key);
                Assert.True(key.Handled);
            }
            else
            {
                Render(root, theme, width, dpi, "trade-details-");
                back.Command.Execute(null);
            }
            Flush();
            Assert.False(details.IsVisible);
            Assert.True(page.IsEnabled && expander.IsExpanded);
            Assert.Equal(y, page.VerticalOffset, 1);
            Assert.Equal(x, table.HorizontalOffset, 1);
            Assert.True(vm.IsEditorOpen && vm.IsDirty);
            Assert.Equal("Unsaved text for review", vm.Text);
            Assert.Equal("text", editor.SelectedText);
            Assert.Equal(1, period.SelectedIndex);
        }
        source.RootVisual = null;
        vm.Deactivate();
    }

    private void CheckRecoveryLayout(JournalViewModel vm, string theme, int width, int dpi, bool unreadable = false)
    {
        using var phase = CalendarStaTest.Phase($"Recovery {theme} {width} DIP / {dpi} DPI");
        var (view, root) = Layout(vm, theme, width);
        var inline = new InlineJournalView { DataContext = vm };
        inline.Measure(new Size(width, double.PositiveInfinity));
        inline.Arrange(new Rect(0, 0, width, inline.DesiredSize.Height));
        inline.UpdateLayout();
        foreach (var host in new UserControl[] { view, inline })
        {
            var banner = Assert.IsType<JournalRecoveryView>(host.FindName("RecoveryHost"));
            if (unreadable)
            {
                var retry = Assert.IsType<Button>(banner.FindName("RetryRecovery"));
                var remove = Assert.IsType<Button>(banner.FindName("RemoveUnreadableCopy"));
                Assert.Same(vm.RetryRecoveryCommand, retry.Command);
                Assert.Same(vm.RemoveUnreadableCopyCommand, remove.Command);
                foreach (var button in new[] { retry, remove })
                {
                    Assert.True(button.IsEnabled);
                    Assert.InRange(button.ActualWidth, 50, width);
                    Assert.InRange(button.TranslatePoint(new Point(button.ActualWidth, 0), host).X, 1, width);
                }
                continue;
            }
            var restore = Assert.IsType<Button>(banner.FindName("RestoreFields"));
            Assert.Same(vm.RestoreFieldsCommand, restore.Command);
            Assert.True(restore.IsEnabled);
            Assert.InRange(restore.TranslatePoint(new Point(restore.ActualWidth, 0), host).X, 1, width);
            var tools = Assert.Single(Descendants(host).OfType<JournalDraftToolsView>());
            var focus = Assert.IsType<TextBlock>(tools.FindName("FocusAnswer"));
            Assert.Equal("Wait for confirmation.", focus.Text);
            Assert.InRange(focus.ActualWidth, 100, width);
        }
        Assert.Equal(!unreadable, ((TextBox)view.FindName("JournalText")).IsReadOnly);
        Assert.Equal(!unreadable, ((TextBox)inline.FindName("InlineText")).IsReadOnly);
        Render(root, theme, width, dpi, unreadable ? "unreadable-" : "recovery-");
        vm.Deactivate();
    }

    private void CheckReviewLayout(JournalViewModel vm, string theme, int width, int dpi, bool completed)
    {
        using var phase = CalendarStaTest.Phase($"Reflection {theme} {width} DIP / {dpi} DPI completed={completed}");
        Assert.False(vm.IsEditorOpen);
        if (!completed) vm.OpenEditorCommand.Execute(null);
        var (view, root) = Layout(vm, theme, width);
        Assert.Equal(completed ? "Completed" : "Draft", ((TextBlock)view.FindName("EntryState")).Text);
        Assert.Equal(vm.SelectedDate!.Value.ToString("dd MMM yyyy", CultureInfo.CurrentCulture), ((TextBlock)view.FindName("SelectedJournalDate")).Text);
        var wentWell = (TextBox)view.FindName("WentWellAnswer");
        var improvement = (TextBox)view.FindName("NeedsImprovementAnswer");
        var nextDay = (TextBox)view.FindName("NextTradingDayAnswer");
        var freeform = (TextBox)view.FindName("JournalText");
        var actions = (JournalEditorActionsView)view.FindName("JournalEditorActions");
        var save = (Button)actions.FindName("SaveJournal");
        var draft = (Button)actions.FindName("SaveDraft");
        var cancel = (Button)actions.FindName("CloseJournalEditor");
        var reopen = (Button)view.FindName("ReopenJournalReview");
        Assert.Equal(Visibility.Collapsed, ((Button)view.FindName("AddJournal")).Visibility);
        Assert.Equal(Visibility.Collapsed, ((Button)view.FindName("ContinueJournal")).Visibility);
        Assert.Contains(Descendants((Border)view.FindName("ReviewEditor")).OfType<TextBlock>(), block => block.Text == "Reflection");
        Assert.Equal(new[] { vm.WentWell, vm.NeedsImprovement, vm.NextTradingDay }, new[] { wentWell.Text, improvement.Text, nextDay.Text });
        Assert.Equal(new[] { "What went well?", "What needs improvement?", "What will I do differently next trading day?" },
            new[] { wentWell, improvement, nextDay }.Select(AutomationProperties.GetName));
        Assert.All(new[] { freeform, wentWell, improvement, nextDay }, box =>
        {
            Assert.True(box.IsEnabled && box.Focusable); // Completed text can still be read and copied.
            Assert.Equal(completed, box.IsReadOnly);
            Assert.True(box.AcceptsReturn);
            Assert.False(box.AcceptsTab);
            Assert.Equal(0, box.MaxLength);
            Assert.Equal(ScrollBarVisibility.Auto, box.VerticalScrollBarVisibility);
            Assert.True(box.ActualWidth <= width);
            Assert.Equal(((SolidColorBrush)root.Resources["PtjSurfaceElevatedBrush"]).Color, ((SolidColorBrush)box.Background).Color);
        });
        Assert.Null(view.FindName("CompleteJournalReview"));
        Assert.Null(view.FindName("EditorSaveJournal"));
        Assert.Null(view.FindName("EditorCancel"));
        Assert.Single(Descendants(view).OfType<Button>(), b => ReferenceEquals(b.Command, vm.SaveCommand));
        Assert.Single(Descendants(view).OfType<Button>(), b => ReferenceEquals(b.Command, vm.SaveDraftAndCloseCommand));
        Assert.DoesNotContain(Descendants(view).OfType<Button>(), b => ReferenceEquals(b.Command, vm.CompleteReviewCommand));
        Assert.Same(vm.SaveDraftAndCloseCommand, draft.Command);
        Assert.Same(vm.CloseEditorCommand, cancel.Command);
        var operation = (Button)view.FindName("CancelJournalOperation");
        Assert.Same(vm.CancelOperationCommand, operation.Command);
        Assert.Equal("Cancel operation", operation.Content);
        Assert.Equal("Close", AutomationProperties.GetName(cancel));
        Assert.Equal(Visibility.Collapsed, draft.Visibility);
        if (!completed)
        {
            JournalButtonAssertions.States(save, "Save");
            JournalButtonAssertions.SemanticStates(cancel, "Cancel");
            JournalButtonAssertions.CallToAction((Button)view.FindName("AddJournal"));
            JournalButtonAssertions.CallToAction((Button)view.FindName("ContinueJournal"));
        }
        Assert.Equal(completed ? "Save changes" : "Complete Journal", AutomationProperties.GetName(save));
        Assert.Equal("Ctrl+S", AutomationProperties.GetAcceleratorKey(save));
        Assert.Same(vm.ReopenReviewCommand, reopen.Command);
        Assert.Equal(completed ? Visibility.Collapsed : Visibility.Visible, actions.Visibility);
        Assert.Equal(completed ? Visibility.Visible : Visibility.Collapsed, reopen.Visibility);
        Assert.True(completed ? reopen.IsEnabled : save.IsEnabled);
        Assert.Equal(completed ? Visibility.Collapsed : Visibility.Visible, ((Border)view.FindName("ReviewEditor")).Visibility);
        Assert.Equal(completed ? Visibility.Visible : Visibility.Collapsed, ((Border)view.FindName("CompactJournal")).Visibility);
        Assert.Equal(completed, vm.ShowCompactReview);
        if (completed)
        {
            Assert.False(((Button)view.FindName("AddJournal")).IsEnabled);
            Assert.Contains(Descendants((Border)view.FindName("CompactJournal")).OfType<TextBlock>(), t => t.Text == vm.SavedReview.WentWell);
        }
        Assert.Same(vm.TradeContext, Assert.Single(Descendants(view).OfType<JournalTradeContextView>()).DataContext);
        if (!completed)
        {
            Assert.Same(vm.SaveCommand, save.Command);
            Assert.True(save.Focusable && cancel.Focusable);
            Assert.True(save.TranslatePoint(new Point(), view).Y >= nextDay.TranslatePoint(new Point(0, nextDay.ActualHeight), view).Y);
            Assert.InRange(cancel.TranslatePoint(new Point(cancel.ActualWidth, 0), view).X, 0, width);
            Assert.True(wentWell.TranslatePoint(new Point(), view).Y < improvement.TranslatePoint(new Point(), view).Y);
            Assert.True(improvement.TranslatePoint(new Point(), view).Y < nextDay.TranslatePoint(new Point(), view).Y);
            Assert.Equal(120, freeform.ActualHeight);
            Assert.All(new[] { wentWell, improvement, nextDay }, box => Assert.Equal(72, box.ActualHeight));
            improvement.Text = "  More patience.\r\n ";
            nextDay.Text = "I will wait.";
            Flush();
            Assert.Equal(improvement.Text, vm.NeedsImprovement);
            Assert.Equal(nextDay.Text, vm.NextTradingDay);
            Assert.True(vm.IsDirty);
            Assert.Equal(Visibility.Visible, draft.Visibility);
            Assert.Equal("Save draft & close", draft.Content);
            Assert.Equal("Discard changes", cancel.Content);
            Assert.Equal(cancel.Content, AutomationProperties.GetName(cancel));
            JournalButtonAssertions.States(draft, "Draft");
            Assert.False(vm.CanComplete); // Answers alone cannot complete; unsaved protection still covers them.
            DateTime? date = vm.SelectedDate;
            ((DatePicker)view.FindName("JournalDate")).SelectedDate = date!.Value.AddDays(1);
            Flush();
            Assert.Equal(date, vm.SelectedDate); // Answers alone participate in the discard guard.
            Assert.Equal(improvement.Text, vm.NeedsImprovement);
        }
        var scroller = (ScrollViewer)view.FindName("JournalScroller");
        if (!completed) scroller.ScrollToVerticalOffset(wentWell.TranslatePoint(new Point(), view).Y - 48);
        Flush();
        Render(root, theme, width, dpi, completed ? "review-completed-" : "review-draft-");
        (completed ? (FrameworkElement)reopen : actions).BringIntoView();
        Flush();
        // WPF layout can differ by subpixel floating-point error at the viewport edge.
        Assert.InRange((completed ? reopen : cancel).TranslatePoint(new Point(), root).Y, -0.1, root.ActualHeight - (completed ? reopen : cancel).ActualHeight + 0.1);
        if (!completed)
        {
            Assert.InRange(save.TranslatePoint(new Point(), root).Y, -0.1, root.ActualHeight - save.ActualHeight + 0.1);
            Render(root, theme, width, dpi, "editor-actions-");
        }
        else
        {
            vm.ReopenReviewCommand.Execute(null); Flush();
            Assert.True(vm.IsCompleted && vm.CanEdit);
            Assert.Equal(Visibility.Visible, save.Visibility);
            Assert.Equal(Visibility.Visible, actions.Visibility);
            Assert.True(save.IsEnabled && cancel.IsEnabled && !freeform.IsReadOnly);
            Assert.Equal("Save changes", save.Content);
            Assert.Equal("Close", cancel.Content);
            string original = vm.Text;
            vm.Text = "Changed"; Flush();
            Assert.Equal(Visibility.Visible, draft.Visibility);
            Assert.Equal("Return to draft", draft.Content);
            Assert.Equal("Discard changes", cancel.Content);
            vm.Text = original; Flush();
            Assert.Equal(Visibility.Collapsed, draft.Visibility);
            cancel.Command.Execute(null); Flush();
            Assert.True(vm.IsCompleted && vm.IsReadOnly);
            Assert.Equal(Visibility.Collapsed, actions.Visibility);
        }
        vm.Deactivate();
    }

    private void CheckLayout(JournalViewModel vm, string text, string theme, int width, int dpi)
    {
        using (CalendarStaTest.Phase("Journal construction and layout"))
        {
            var (view, root) = Layout(vm, theme, width);
            Assert.False(vm.IsEditorOpen);
            Assert.Equal(Visibility.Collapsed, ((Border)view.FindName("HistorySection")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((Border)view.FindName("FreeformEditor")).Visibility);
            Assert.Equal(Visibility.Visible, ((Border)view.FindName("CompactJournal")).Visibility);
            var compact = (Border)view.FindName("CompactJournal");
            Assert.Equal(((SolidColorBrush)root.Resources["PtjJournalReviewSurfaceBrush"]).Color, ((SolidColorBrush)compact.Background).Color);
            Assert.Equal(((SolidColorBrush)root.Resources["PtjJournalReviewBorderBrush"]).Color, ((SolidColorBrush)compact.BorderBrush).Color);
            var resume = (Button)view.FindName("ContinueJournal");
            Assert.Equal(Visibility.Collapsed, ((Button)view.FindName("AddJournal")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((Button)view.FindName("ReopenJournalReview")).Visibility);
            Assert.Equal(Visibility.Visible, resume.Visibility);
            Assert.True(resume.IsEnabled && resume.Focusable);
            Assert.Same(vm.OpenEditorCommand, resume.Command);
            var menu = (Button)view.FindName("JournalMenu");
            Assert.True(Desktop.Interactions.EntityActionMenu.GetOpensContextMenu(menu));
            menu.ContextMenu.PlacementTarget = menu;
            Flush();
            var delete = Assert.Single(menu.ContextMenu.Items.OfType<MenuItem>());
            Assert.Same(vm.DeleteCommand, delete.Command);
            Assert.Equal("Delete Journal · General journal", delete.Header);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)view.FindName("JournalStatus")).Visibility);
            Assert.Equal("General journal", ((TextBlock)view.FindName("JournalTarget")).Text);
            Assert.Same(vm.TodayCommand, ((Button)view.FindName("Today")).Command);
            Assert.Same(vm.PreviousDayCommand, ((Button)view.FindName("PreviousDay")).Command);
            Assert.Same(vm.NextDayCommand, ((Button)view.FindName("NextDay")).Command);
            Assert.Equal("Draft", ((TextBlock)view.FindName("EntryState")).Text);
            var dateHeading = (TextBlock)view.FindName("SelectedJournalDate");
            Assert.Equal(vm.SelectedDate!.Value.ToString("dd MMM yyyy", CultureInfo.CurrentCulture), dateHeading.Text);
            Assert.Equal(22, dateHeading.FontSize);
            Assert.Equal(16, ((TextBlock)view.FindName("EntryState")).FontSize);
            Assert.False(((Expander)view.FindName("ScopeHelp")).IsExpanded);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)view.FindName("JournalError")).Visibility);
            var notes = Descendants((StackPanel)view.FindName("SavedJournalContent")).OfType<TextBlock>().Where(t => t.Text == vm.SavedText).ToArray();
            Assert.NotEmpty(notes);
            Assert.All(notes, note =>
            {
                Assert.Null(note.ToolTip);
                Assert.Equal(16, note.FontSize);
                Assert.Equal(24, note.LineHeight);
                Assert.Equal(760, note.MaxWidth);
                Assert.True(double.IsPositiveInfinity(note.MaxHeight));
                Assert.Equal(TextTrimming.None, note.TextTrimming);
                Assert.Equal(((SolidColorBrush)root.Resources["PtjTextPrimaryBrush"]).Color, ((SolidColorBrush)note.Foreground).Color);
            });
            Assert.InRange(resume.TranslatePoint(new Point(), root).X + resume.ActualWidth, 1, width);
            Assert.DoesNotContain(Descendants(compact).OfType<TextBlock>(), t => t.Text == "What went well?");
            Render(root, theme, width, dpi, "compact-");
            resume.Command.Execute(null);
            Flush(); root.UpdateLayout();
            Assert.Equal(Visibility.Visible, ((Border)view.FindName("FreeformEditor")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((Border)view.FindName("CompactJournal")).Visibility);
            var date = (DatePicker)view.FindName("JournalDate");
            var account = (ComboBox)view.FindName("JournalAccount");
            var editor = (TextBox)view.FindName("JournalText");
            var formAccount = (ComboBox)view.FindName("EditorJournalAccount");
            Assert.Same(vm.EditorAccount, formAccount.SelectedItem);
            Assert.Equal("JournalName", formAccount.DisplayMemberPath);
            Assert.Equal("Name", account.DisplayMemberPath);
            Assert.True(formAccount.Focusable && formAccount.IsEnabled);
            Assert.InRange(formAccount.ActualWidth, 200, width);
            Assert.True(formAccount.TranslatePoint(new Point(0, formAccount.ActualHeight), view).Y < editor.TranslatePoint(new Point(), view).Y);
            var save = (Button)((JournalEditorActionsView)view.FindName("JournalEditorActions")).FindName("SaveJournal");
            var reload = (Button)view.FindName("RefreshJournal");
            Assert.Null(view.FindName("ReloadJournal"));
            Assert.DoesNotContain(Descendants(view).OfType<Button>(), b => b.Content?.ToString()?.Contains("Reload") == true);
            Assert.Single(Descendants(view).OfType<Button>(), b => b.Visibility == Visibility.Visible &&
                (ReferenceEquals(b.Command, vm.RefreshCommand) || (vm.History is { } history && ReferenceEquals(b.Command, history.RefreshCommand))));
            Assert.Same(vm.TradeContext, Assert.Single(Descendants(view).OfType<JournalTradeContextView>()).DataContext);
            Assert.Equal(text, editor.Text);
            Assert.Equal(16, editor.FontSize);
            Assert.False(vm.IsDirty); // Rendering must not normalize persisted line endings.
            Assert.False(vm.HasDateInputError);
            Assert.True(editor.AcceptsReturn);
            Assert.False(editor.AcceptsTab); // Tab remains keyboard navigation, not a trap.
            Assert.Equal(0, editor.MaxLength); // Oversize input is validated, never silently truncated.
            Assert.True(editor.Focusable && date.Focusable && account.Focusable && save.Focusable && reload.Focusable);
            Assert.Equal("Daily journal text", AutomationProperties.GetName(editor));
            Assert.Equal("Journal trading date", AutomationProperties.GetName(date));
            Assert.Equal("Journal Account scope", AutomationProperties.GetName(account));
            Assert.Same(vm.SaveCommand, save.Command);
            Assert.Same(vm.ReloadCommand, reload.Command);
            var shortcut = Assert.Single(view.InputBindings.OfType<KeyBinding>(), b => b.Key == Key.S && b.Modifiers == ModifierKeys.Control);
            Assert.Same(vm.SaveCommand, shortcut.Command);
            Assert.Equal(ScrollBarVisibility.Auto, editor.VerticalScrollBarVisibility);
            Assert.Equal(ScrollBarVisibility.Disabled, ((ScrollViewer)view.FindName("JournalScroller")).HorizontalScrollBarVisibility);
            var datePosition = date.TranslatePoint(new Point(), root);
            var accountPosition = account.TranslatePoint(new Point(), root);
            Assert.True(accountPosition.X + account.ActualWidth <= width);
            Assert.True(datePosition.X + date.ActualWidth <= width);
            if (width < 600) Assert.True(accountPosition.Y > datePosition.Y);
            else Assert.Equal(datePosition.Y, accountPosition.Y, 1);
            Assert.InRange(editor.ActualWidth, 250, width);
            Assert.Equal(((SolidColorBrush)root.Resources["PtjSurfaceElevatedBrush"]).Color,
                ((SolidColorBrush)editor.Background).Color);
            editor.Text = text + "\nExact appended line  ";
            Flush();
            Assert.Equal(editor.Text, vm.Text);
            Assert.True(vm.IsDirty);
            Assert.True(save.IsEnabled);
            Assert.Equal("Unsaved changes", ((TextBlock)view.FindName("JournalStatus")).Text);
            Render(root, theme, width, dpi);
            var scroller = (ScrollViewer)view.FindName("JournalScroller");
            scroller.ScrollToEnd();
            Flush();
            root.UpdateLayout();
            Assert.InRange(save.TranslatePoint(new Point(), root).Y, 0, root.ActualHeight - save.ActualHeight);

            // Exercise the actual DatePicker-owned calendar template without opening a
            // native popup. Live popup/focus acceptance is deliberately reported separately.
            var popup = (Popup)date.Template.FindName("PART_Popup", date);
            var calendar = Assert.IsType<System.Windows.Controls.Calendar>(popup.Child);
            calendar.Measure(new Size(300, 320));
            calendar.Arrange(new Rect(0, 0, 300, 320));
            calendar.UpdateLayout();
            Assert.Same(date.CalendarStyle, calendar.Style);
            var selectedDay = Assert.Single(Descendants(calendar).OfType<CalendarDayButton>(), b => b.IsSelected);
            Assert.Equal(Desktop.Views.Dashboard.RangeDay.Single, selectedDay.Tag);
            Assert.True(selectedDay.Focusable);
            Assert.Equal(vm.SelectedDate, calendar.SelectedDate);
            vm.Deactivate();
        }
    }

    private void CheckDateInput(JournalViewModel vm, FakeDialogService dialogs, string culture)
    {
        using var phase = CalendarStaTest.Phase("Journal date input " + culture);
        using var timing = CalendarStaTest.Timing("Journal date input " + culture);
        vm.OpenEditorCommand.Execute(null);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        var (view, _) = Layout(vm, "Light", 960);
        var date = (DatePicker)view.FindName("JournalDate");
        var account = (ComboBox)view.FindName("JournalAccount");
        var input = (DatePickerTextBox)date.Template.FindName("PART_TextBox", date);
        DateTime applied = vm.SelectedDate!.Value;
        vm.Text = "local draft";
        input.Text = "not a date";
        Flush();
        Assert.True(vm.HasDateInputError);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(((Button)view.FindName("NextDay")).IsEnabled);
        Assert.False(((Button)view.FindName("PreviousDay")).IsEnabled);
        Assert.False(((Button)view.FindName("Today")).IsEnabled);
        Assert.Equal(applied, vm.SelectedDate);
        input.Text = applied.AddDays(1).ToString("d", CultureInfo.CurrentCulture);
        Flush();
        Assert.True(vm.HasDateInputError); // Valid but not yet applied must not save under yesterday.
        input.Text = applied.ToString("d", CultureInfo.CurrentCulture);
        Flush();
        Assert.False(vm.HasDateInputError);
        date.SelectedDate = applied.AddDays(1); // Keep editing rejects the scope change.
        Flush();
        Assert.Equal(applied, vm.SelectedDate);
        Assert.Equal(applied, date.SelectedDate);
        Assert.Equal(applied, DateTime.Parse(input.Text, CultureInfo.CurrentCulture));
        Assert.False(vm.HasDateInputError);
        account.SelectedItem = vm.Accounts.Single(a => a.Id.HasValue);
        Flush();
        Assert.NotNull(vm.SelectedAccount.Id); // History filter can change without moving the form.
        Assert.Null(vm.EditorAccount.Id);
        Assert.Same(vm.SelectedAccount, account.SelectedItem);
        Assert.Equal("local draft", vm.Text);
        Assert.True(vm.SaveCommand.CanExecute(null));
        Assert.NotNull(dialogs.ConfirmationRequest);
        vm.Deactivate();
    }

    private void CheckEmptyAndValidation(JournalViewModel vm)
    {
        using var phase = CalendarStaTest.Phase("Journal empty and validation");
        using var timing = CalendarStaTest.Timing("Journal empty and validation");
        Assert.True(vm.ShowEmptyReview);
        foreach (var (theme, width, dpi) in new[] { ("Light", 960, 96), ("Dark", 960, 96), ("Light", 480, 240), ("Dark", 480, 240) })
        {
            var (emptyView, emptyRoot) = Layout(vm, theme, width);
            Assert.Equal("No entry", ((TextBlock)emptyView.FindName("EntryState")).Text);
            Assert.Equal(Visibility.Visible, ((Border)emptyView.FindName("CompactJournal")).Visibility);
            var add = (Button)emptyView.FindName("AddJournal");
            Assert.Equal(Visibility.Visible, add.Visibility);
            Assert.Equal(Visibility.Collapsed, ((Button)emptyView.FindName("ContinueJournal")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((Button)emptyView.FindName("ReopenJournalReview")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((Button)emptyView.FindName("JournalMenu")).Visibility);
            Assert.True(add.IsEnabled && add.Focusable);
            Assert.InRange(add.TranslatePoint(new Point(add.ActualWidth, 0), emptyRoot).X, 0, width);
            Render(emptyRoot, theme, width, dpi, "no-entry-");
        }
        vm.OpenEditorCommand.Execute(null);
        var (view, _) = Layout(vm, "Dark", 480);
        var editor = (TextBox)view.FindName("JournalText");
        Assert.Equal("No entry", ((TextBlock)view.FindName("EntryState")).Text);
        Assert.Same(vm.OpenEditorCommand, ((Button)view.FindName("AddJournal")).Command);
        Assert.Equal(Visibility.Collapsed, ((TextBlock)view.FindName("JournalStatus")).Visibility);
        Assert.Empty(editor.Text);
        var save = (Button)((JournalEditorActionsView)view.FindName("JournalEditorActions")).FindName("SaveJournal");
        Assert.True(save.IsEnabled); // An explicit attempt explains the minimum-content validation.
        save.Command.Execute(null);
        Flush();
        Assert.Contains("Journal text is required", ((TextBlock)view.FindName("JournalTextError")).Text);
        Assert.True(((TextBlock)view.FindName("JournalTextError")).TranslatePoint(new Point(), view).Y >= editor.TranslatePoint(new Point(0, editor.ActualHeight), view).Y);
        Assert.False(vm.IsExisting);
        Assert.True(vm.IsEditorOpen);
        using (CalendarStaTest.Phase("Journal oversized text binding and layout"))
        using (CalendarStaTest.Timing("Journal oversized text binding and layout"))
        {
            editor.Text = new string('x', DailyJournalEntry.MaximumTextLength + 1);
            Flush();
        }
        Assert.Equal(DailyJournalEntry.MaximumTextLength + 1, vm.Text.Length);
        Assert.False(save.IsEnabled);
        Assert.Contains("kept", ((TextBlock)view.FindName("JournalError")).Text);
        var copy = (Button)((JournalEditorActionsView)view.FindName("JournalEditorActions")).FindName("CopyAllFields");
        Assert.Same(vm.CopyFieldsCommand, copy.Command);
        Assert.True(copy.IsEnabled);
        Assert.Equal(Visibility.Visible, ((TextBlock)view.FindName("JournalError")).Visibility);
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting((TextBlock)view.FindName("JournalError")));
        vm.Deactivate();
    }

    private void CheckLongSavedNotes(JournalViewModel vm, string text, string theme, int width, int dpi)
    {
        var (view, root) = Layout(vm, theme, width);
        var note = Assert.Single(Descendants((StackPanel)view.FindName("SavedJournalContent")).OfType<TextBlock>(), t => t.Text == text);
        Assert.True(note.ActualHeight > 800);
        Assert.InRange(note.ActualWidth, 100, Math.Min(760, width));
        Assert.Equal(TextTrimming.None, note.TextTrimming);
        var scroller = (ScrollViewer)view.FindName("JournalScroller");
        note.BringIntoView(new Rect(0, note.ActualHeight - 24, note.ActualWidth, 24)); Flush(); root.UpdateLayout();
        Assert.InRange(note.TranslatePoint(new Point(0, note.ActualHeight), scroller).Y, -0.1, scroller.ViewportHeight + 0.1);
        Render(root, theme, width, dpi, "long-note-end-");
        vm.Deactivate();
    }

    private static async Task<JournalViewModel> CreateAsync(string? text, FakeDialogService? dialogs = null,
        bool draft = true, DailyReviewAnswers? review = null, JournalRecoveryStore? recovery = null)
    {
        var accounts = new FakeTradingAccountReader();
        accounts.EnqueueResult([new AccountListItem(Guid.NewGuid(), "Archive account", TradingAccountType.Personal, null, null, "USD", null, false)]);
        var vm = new JournalViewModel(new ReadRepository(text, draft, review, recovery is not null), accounts, dialogs ?? new(),
            new JournalTradeContextViewModel(new FakeTradingCalendarDayReader(), new FakeTradingAccountReader()), new FixedTimeProvider(),
            recovery: recovery);
        await vm.ActivateAsync();
        return vm;
    }

    private (JournalView View, Border Root) Layout(JournalViewModel vm, string theme, int width)
    {
        ResourceDictionary resources;
        using (CalendarStaTest.Phase("Journal resources " + theme))
        using (CalendarStaTest.Timing("Journal resources " + theme))
        {
            if (!_themes.TryGetValue(theme, out resources!))
            {
                resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                _themes.Add(theme, resources);
            }
            if (!ReferenceEquals(System.Windows.Application.Current.Resources, resources))
                System.Windows.Application.Current.Resources = resources;
        }
        JournalView view;
        using (CalendarStaTest.Phase("Journal view construction"))
        using (CalendarStaTest.Timing("Journal view construction"))
            view = new JournalView { DataContext = vm };
        var root = new Border { Resources = resources, Child = view };
        root.SetResourceReference(Border.BackgroundProperty, "PtjBackgroundBrush");
        using (CalendarStaTest.Phase("Journal Measure"))
        using (CalendarStaTest.Timing("Journal Measure")) root.Measure(new Size(width, 720));
        using (CalendarStaTest.Phase("Journal Arrange"))
        using (CalendarStaTest.Timing("Journal Arrange")) root.Arrange(new Rect(0, 0, width, 720));
        using (CalendarStaTest.Phase("Journal UpdateLayout"))
        using (CalendarStaTest.Timing("Journal UpdateLayout")) root.UpdateLayout();
        Flush();
        return (view, root);
    }

    private static void Flush()
    {
        using (CalendarStaTest.Phase("Journal dispatcher flush"))
        using (CalendarStaTest.Timing("Journal dispatcher flush"))
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (DependencyObject nested in Descendants(child)) yield return nested;
        }
    }

    private static void Render(Border root, string theme, int width, int dpi, string variant = "")
    {
        using (CalendarStaTest.Phase("Journal RenderTargetBitmap"))
        using (CalendarStaTest.Timing("Journal RenderTargetBitmap"))
        {
            var bitmap = new RenderTargetBitmap(width * dpi / 96, 720 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(root);
            Assert.Equal(width * dpi / 96, bitmap.PixelWidth);
            if (Environment.GetEnvironmentVariable("PTJ_JOURNAL_RENDER_DIRECTORY") is { Length: > 0 } path)
            {
                Directory.CreateDirectory(path);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(path, $"journal-{variant}{theme}-{width}-{dpi}.png"));
                encoder.Save(file);
            }
        }
    }

    private static readonly Lazy<Task> Host = new(() => IsolatedTestProcess.RunSuiteAsync(
        typeof(JournalViewTests), "journal-editor", "PTJ_JOURNAL_EDITOR_TEST_HOST",
        TimeSpan.FromMinutes(2), caseHangTimeout: TimeSpan.FromSeconds(30)));
    private static Task OnSta(Action action, [System.Runtime.CompilerServices.CallerMemberName] string scenario = "") =>
        Environment.GetEnvironmentVariable("PTJ_JOURNAL_EDITOR_TEST_HOST") == "1"
            ? CalendarStaTest.RunAsync(action, scenario) : Host.Value;

    private sealed class ReadRepository(string? text, bool draft, DailyReviewAnswers? review, bool focus)
        : IDailyJournalRepository, IPreviousJournalFocusReader
    {
        public Task<JournalFocus?> GetPreviousFocusAsync(DateOnly before, Guid? accountId, CancellationToken cancellationToken) =>
            Task.FromResult<JournalFocus?>(focus ? new(Guid.NewGuid(), before.AddDays(-1), 1, "Wait for confirmation.") : null);

        public Task<DailyJournalWriteResult> DeleteAsync(DeleteDailyJournalCommand command, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DailyJournalDetails?> GetAsync(DateOnly date, Guid? accountId = null, CancellationToken cancellationToken = default) =>
            // Persisted fixtures include legacy answers-only Completed entries; reads rehydrate rather than create.
            Task.FromResult(text is null ? null : new DailyJournalDetails(DailyJournalEntry.Rehydrate(Guid.NewGuid(), date, accountId, text, draft, 1,
                FixedTimeProvider.FixedUtcNow, FixedTimeProvider.FixedUtcNow, review ?? DailyReviewAnswers.Empty), DailyJournalAccountState.AllAccounts, null));
        public Task<DailyJournalWriteResult> CreateAsync(CreateDailyJournalCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<DailyJournalWriteResult> UpdateAsync(UpdateDailyJournalCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
