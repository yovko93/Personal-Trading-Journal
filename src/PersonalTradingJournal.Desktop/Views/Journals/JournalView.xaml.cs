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

    public JournalView()
    {
        InitializeComponent();
        DataContextChanged += OnJournalChanged;
        JournalDate.Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        JournalDate.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(OnDateTextChanged));
    }

    private void OnJournalChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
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

    private void OnFind(object sender, KeyEventArgs e)
    {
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
