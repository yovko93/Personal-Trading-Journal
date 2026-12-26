using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PersonalTradingJournal.Desktop.ViewModels.Journals;

namespace PersonalTradingJournal.Desktop.Views.Journals;

public partial class JournalView : UserControl
{
    private DispatcherOperation? _dateValidation;
    private UIElement? _returnFocus;
    private double _pageOffset, _tableOffset;

    public JournalView()
    {
        InitializeComponent();
        DataContextChanged += OnJournalChanged;
        JournalDate.Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        JournalDate.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(OnDateTextChanged));
    }

    private void OnJournalChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is JournalViewModel previousJournal)
            WeakEventManager<JournalViewModel, EventArgs>.RemoveHandler(
                previousJournal, nameof(previousJournal.EntryRequested), OnEditorRequested);
        if (e.NewValue is JournalViewModel journal)
            WeakEventManager<JournalViewModel, EventArgs>.AddHandler(
                journal, nameof(journal.EntryRequested), OnEditorRequested);
        if (e.OldValue is JournalViewModel { History: { } previous })
            WeakEventManager<JournalHistoryViewModel, EventArgs>.RemoveHandler(
                previous, nameof(previous.EditorRequested), OnEditorRequested);
        if (e.NewValue is JournalViewModel { History: { } current })
            WeakEventManager<JournalHistoryViewModel, EventArgs>.AddHandler(
                current, nameof(current.EditorRequested), OnEditorRequested);
    }

    // History can be several screens below both the loaded entry and a stale-link error.
    private async void OnEditorRequested(object? sender, EventArgs e)
    {
        if (DataContext is not JournalViewModel journal) return;
        JournalScroller.ScrollToHome();
        Task loading = journal.LoadTask;
        await loading;
        await Dispatcher.InvokeAsync(() =>
        {
            if (!ReferenceEquals(DataContext, journal) || !ReferenceEquals(loading, journal.LoadTask)
                || !journal.CanEdit || !JournalText.IsVisible) return;
            JournalText.Focus();
            JournalText.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    // Keep the editor, its selection and the expanded table mounted. Moving keyboard
    // focus back to View can itself scroll both viewers, so restore offsets afterwards.
    private void OnDetailsVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            _returnFocus = JournalScroller.IsKeyboardFocusWithin ? Keyboard.FocusedElement as UIElement : null;
            _pageOffset = JournalScroller.VerticalOffset;
            _tableOffset = DayTrades.ContextScroller.HorizontalOffset;
            TradeDetails.DetailScroller.ScrollToHome();
            JournalScroller.IsEnabled = false;
            // The overlay can become visible before its button can take keyboard focus.
            Dispatcher.InvokeAsync(() =>
            {
                if (TradeDetails.BackToJournal is { IsVisible: true, IsEnabled: true } back &&
                    !TradeDetails.IsKeyboardFocusWithin)
                    back.Focus();
            }, DispatcherPriority.Loaded);
            return;
        }

        JournalScroller.IsEnabled = true;
        var target = _returnFocus;
        _returnFocus = null;
        if (!IsVisible || DataContext is not JournalViewModel journal) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (!IsVisible || DataContext != journal || journal.TradeContext.IsDetailOpen ||
                target is not { IsVisible: true, IsEnabled: true } || !JournalScroller.IsAncestorOf(target)) return;
            target.Focus();
            JournalScroller.ScrollToVerticalOffset(_pageOffset);
            DayTrades.ContextScroller.ScrollToHorizontalOffset(_tableOffset);
        }, DispatcherPriority.Loaded);
    }

    private void OnPageKeyDown(object sender, KeyEventArgs e)
    {
        if (DayReviewBody.IsKeyboardFocusWithin && e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            // A response pasted into Day review must not complete the Journal above it.
            e.Handled = true;
            return;
        }
        if (DataContext is JournalViewModel { TradeContext.IsDetailOpen: true } journal)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                journal.TradeContext.CloseTradeCommand.Execute(null);
            }
            else if (e.Key is Key.S or Key.F && Keyboard.Modifiers == ModifierKeys.Control) e.Handled = true;
            return;
        }
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control || !ReviewHistory.IsVisible) return;
        e.Handled = true;
        ReviewHistory.FocusSearch();
    }

    // DatePicker commits its SelectedDate on Enter/focus loss. Until then, a typed
    // different/invalid date must not allow saving against the old bound date.
    private void OnDateTextChanged(object sender, TextChangedEventArgs e)
    {
        ValidateDateText();
        ScheduleDateValidation();
    }

    private void OnDateChanged(object? sender, SelectionChangedEventArgs e) => ScheduleDateValidation();
    private void OnLoaded(object sender, RoutedEventArgs e) => ScheduleDateValidation();
    private void OnUnloaded(object sender, RoutedEventArgs e) { _dateValidation?.Abort(); _dateValidation = null; }

    private void OnDayReviewVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (DayReviewBody.IsVisible)
                DayReviewSection.BringIntoView(new Rect(0, 0, DayReviewSection.ActualWidth,
                    Math.Min(DayReviewSection.ActualHeight, 280)));
        }, DispatcherPriority.Loaded);
    }

    private void OnEditorVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
        {
            // Collapsing a long form otherwise leaves the saved entry above the viewport.
            if (IsVisible && DataContext is JournalViewModel { IsEditorOpen: false })
                JournalScroller.ScrollToHome();
            return;
        }
        // The retained page may have been scrolled deep into history. After the newly
        // opened form is laid out, reveal its actions and text rather than that old offset.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!FreeformEditor.IsVisible || DataContext is not JournalViewModel { IsEditorOpen: true }) return;
            if (DataContext is JournalViewModel vm && (vm.HasRecoveryCopy || vm.CanRetryRecovery))
            {
                RecoveryHost.BringIntoView();
                return;
            }
            FreeformEditor.BringIntoView(new Rect(0, 0, FreeformEditor.ActualWidth, Math.Min(FreeformEditor.ActualHeight, 280)));
        }));
    }

    // This page owns vertical scrolling. Let a bounded editor scroll its text first,
    // but do not let a disabled or exhausted inner TextBox viewer swallow the wheel.
    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0 || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
        for (DependencyObject? node = e.OriginalSource as DependencyObject; node is not null && node != JournalScroller;
             node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is ScrollViewer inner && inner.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled &&
                (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight)) return;
        }
        if (!(e.Delta > 0 ? JournalScroller.VerticalOffset > 0 : JournalScroller.VerticalOffset < JournalScroller.ScrollableHeight)) return;
        e.Handled = true;
        JournalScroller.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = JournalScroller,
        });
    }

    private void OnDateValidationError(object? sender, DatePickerDateValidationErrorEventArgs e)
    {
        e.ThrowException = false;
        if (DataContext is JournalViewModel vm) vm.HasDateInputError = true;
    }

    private void ScheduleDateValidation()
    {
        _dateValidation?.Abort();
        _dateValidation = Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(() =>
        {
            _dateValidation = null;
            ValidateDateText();
        }));
    }

    private void ValidateDateText()
    {
        if (DataContext is not JournalViewModel vm || JournalDate.Template.FindName("PART_TextBox", JournalDate) is not TextBox input)
            return;
        vm.HasDateInputError = !DateTime.TryParse(input.Text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime date)
            || vm.SelectedDate is null || date.Date != vm.SelectedDate.Value.Date;
    }
}
