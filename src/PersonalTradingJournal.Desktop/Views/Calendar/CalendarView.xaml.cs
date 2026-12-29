using System.Globalization;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Input;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;

namespace PersonalTradingJournal.Desktop.Views.Calendar;

public partial class CalendarView : UserControl
{
    private CalendarDayDialogWindow? _dayDialog;
    private bool _changingMonthWithArrow;
    private CalendarDayCell? _pressedDay;
    internal CalendarDayDialogWindow? DayDialog => _dayDialog;
    public CalendarView()
    {
        InitializeComponent();
        WorldClocks.ClocksUpdated += () => (DataContext as CalendarViewModel)?.RefreshTodayMarker();
        Unloaded += (_, _) =>
        {
            _pressedDay = null;
            MonthPickerPopup.IsOpen = false;
            _dayDialog?.Close();
        };
    }

    private void OnOpenMonthPicker(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CalendarViewModel vm) return;
        var month = vm.SelectedMonth;
        PickerMonth.ItemsSource = Enumerable.Range(1, 12)
            .Select(CalendarDateFormat.Current.GetMonthName).ToArray();
        PickerMonth.SelectedIndex = month.Month - 1;
        PickerYear.Text = month.Year.ToString(CultureInfo.InvariantCulture);
        PickerError.Visibility = Visibility.Collapsed;
        MonthPickerPopup.IsOpen = true;
    }

    private void OnMonthPickerOpened(object sender, EventArgs e) => PickerMonth.Focus();

    private void OnCancelMonthPicker(object sender, RoutedEventArgs e) => CloseMonthPicker();

    private void CloseMonthPicker()
    {
        MonthPickerPopup.IsOpen = false;
        MonthPickerButton.Focus();
    }

    private void OnMonthPickerKeyDown(object sender, KeyEventArgs e)
    {
        if (PickerMonth.IsDropDownOpen) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseMonthPicker();
        }
        else if (e.Key == Key.Enter && e.OriginalSource is TextBox)
        {
            e.Handled = true;
            OnApplyMonthPicker(sender, e);
        }
    }

    private void OnApplyMonthPicker(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CalendarViewModel vm) return;
        int month = PickerMonth.SelectedIndex + 1;
        var first = CalendarViewModel.MinimumMonth;
        var last = CalendarViewModel.MaximumMonth;
        DateOnly? choice = int.TryParse(PickerYear.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int year)
            && year >= first.Year && year <= last.Year && month is >= 1 and <= 12
            ? new DateOnly(year, month, 1) : null;
        if (choice is not { } selected || selected < first || selected > last)
        {
            PickerError.Text = string.Create(CalendarDateFormat.Current, $"Choose a month from {first:MMMM yyyy} to {last:MMMM yyyy}.");
            PickerError.Visibility = Visibility.Visible;
            PickerYear.Focus();
            PickerYear.SelectAll();
            return;
        }
        CloseMonthPicker();
        vm.NavigateToMonth(selected);
    }

    private void OnDayInvoked(object sender, RoutedEventArgs e)
    {
        if (sender is Border cell) { cell.Focus(); SelectDay(cell); e.Handled = true; }
    }

    private void OnDayMouseDown(object sender, MouseButtonEventArgs e)
    {
        // A ScrollViewer that receives this press takes focus and scrolls the page before release.
        _pressedDay = ((CalendarDayHost)sender).DataContext as CalendarDayCell;
        e.Handled = true;
    }

    private void OnDayMouseLeave(object sender, MouseEventArgs e)
    {
        if (ReferenceEquals(((CalendarDayHost)sender).DataContext, _pressedDay)) _pressedDay = null;
    }

    private void OnDayClick(object sender, MouseButtonEventArgs e)
    {
        var pressed = _pressedDay;
        _pressedDay = null;
        e.Handled = true;
        if (pressed is null || sender is not CalendarDayHost cell || !ReferenceEquals(cell.DataContext, pressed)) return;

        // A partially visible date is already reachable by mouse. Keep its position when it
        // receives focus and when the owned dialog returns focus to it.
        cell.RequestBringIntoView += KeepPointerTargetInPlace;
        try
        {
            cell.Focus();
            SelectDay(cell);
        }
        finally { cell.RequestBringIntoView -= KeepPointerTargetInPlace; }

        static void KeepPointerTargetInPlace(object sender, RequestBringIntoViewEventArgs args)
        {
            if (ReferenceEquals(args.TargetObject, sender)) args.Handled = true;
        }
    }

    private async void OnDayKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not CalendarDayHost { DataContext: CalendarDayCell day } cell ||
            DataContext is not CalendarViewModel vm || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            if (!e.IsRepeat && !_changingMonthWithArrow) SelectDay(cell);
            return;
        }

        int step = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -7, Key.Down => 7, _ => 0 };
        if (step == 0) return;
        e.Handled = true;
        if (_changingMonthWithArrow) return;

        bool crossedMonth = false;
        try
        {
            for (int n = day.Date.DayNumber + step; n >= 0 && n <= DateOnly.MaxValue.DayNumber; n += step)
            {
                var date = DateOnly.FromDayNumber(n);
                var month = new DateOnly(date.Year, date.Month, 1);
                if (month != vm.SelectedMonth)
                {
                    if (crossedMonth || month < CalendarViewModel.MinimumMonth || month > CalendarViewModel.MaximumMonth) break;
                    crossedMonth = _changingMonthWithArrow = true;
                    vm.NavigateToMonth(month);
                    Task load = vm.LoadTask;
                    await load;
                    if (!IsLoaded || !ReferenceEquals(DataContext, vm) || vm.SelectedMonth != month ||
                        !ReferenceEquals(load, vm.LoadTask) || Window.GetWindow(this) is { IsActive: false }) return;
                    // Replacing the dates can clear keyboard focus. A user who moved it
                    // to another control while loading keeps that focus.
                    if (!CanRestoreFocus()) return;
                    CalendarScroller.UpdateLayout();
                }

                if (FindDateCell(CalendarScroller, date) is { DataContext: CalendarDayCell { IsVisibleInJournalFilter: true } } target)
                {
                    target.Focus();
                    target.BringIntoView();
                    return;
                }
            }

            // The original cell is gone if the new month has no matching date along this path.
            if (crossedMonth && CanRestoreFocus()) MonthPickerButton.Focus();
        }
        finally
        {
            if (crossedMonth) _changingMonthWithArrow = false;
        }

        bool CanRestoreFocus() => Keyboard.FocusedElement is not { } focused || focused == cell || focused == Window.GetWindow(this);
    }

    private void SelectDay(Border cell)
    {
        if (DataContext is CalendarViewModel vm && cell.DataContext is CalendarDayCell day && vm.SelectDayCommand.CanExecute(day))
        {
            vm.SelectDayCommand.Execute(day);
            // Detached components have no native owner. The real page opens an owned,
            // modal WPF window immediately, so loading/errors are visible inside it.
            if (_dayDialog is not null || Window.GetWindow(this) is not { IsVisible: true } owner) return;
            var dialog = new CalendarDayDialogWindow
            {
                Owner = owner,
                DataContext = vm,
            };
            dialog.FitToOwner();
            dialog.Resources.MergedDictionaries.Add(Resources);
            dialog.Closed += (_, _) => { _dayDialog = null; ModalShade.Visibility = Visibility.Collapsed; };
            _dayDialog = dialog;
            ModalShade.Visibility = Visibility.Visible;
            System.ComponentModel.PropertyChangedEventHandler selectionChanged = (_, args) =>
            {
                if (args.PropertyName == nameof(vm.HasSelectedDate) && !vm.HasSelectedDate) dialog.Close();
            };
            vm.PropertyChanged += selectionChanged;
            try { _ = dialog.ShowDialog(); }
            finally
            {
                vm.PropertyChanged -= selectionChanged;
                _dayDialog = null;
                ModalShade.Visibility = Visibility.Collapsed;
                if (vm.IsDayLoading) vm.CancelDayCommand.Execute(null);
                if (IsVisible && vm.SelectedDate is { } date) _ = RestoreDayFocusAsync(owner, vm, date);
            }
        }
    }

    private async Task RestoreDayFocusAsync(Window owner, CalendarViewModel vm, DateOnly date)
    {
        // A save can finish before its updated grid markers arrive. Keep focus on a stable control
        // during that read and respect any new focus or navigation chosen in the meantime.
        if (vm.OnlyDaysWithoutCompletedJournal && vm.IsJournalLoading)
        {
            SetFocus(JournalFilter);
            await vm.JournalLoadTask;
            if (!IsVisible || !ReferenceEquals(DataContext, vm) || vm.SelectedDate != date || _dayDialog is not null ||
                !vm.OnlyDaysWithoutCompletedJournal || vm.IsJournalLoading ||
                !ReferenceEquals(FocusManager.GetFocusedElement(owner), JournalFilter)) return;
        }

        var eligible = vm.Weeks.SelectMany(week => week.Days).Where(day => day.IsVisibleInJournalFilter);
        var target = eligible.FirstOrDefault(day => day.Date >= date) ?? eligible.LastOrDefault();
        var cell = target is null ? null : FindDateCell(CalendarScroller, target.Date);
        SetFocus(cell is { IsEnabled: true } ? cell : JournalFilter);

        void SetFocus(UIElement element)
        {
            if (owner.IsActive) element.Focus();
            else FocusManager.SetFocusedElement(owner, element);
        }
    }

    private static CalendarDayHost? FindDateCell(DependencyObject parent, DateOnly date)
    {
        if (parent is CalendarDayHost cell)
            return cell.DataContext is CalendarDayCell day && day.Date == date ? cell : null;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            if (FindDateCell(System.Windows.Media.VisualTreeHelper.GetChild(parent, i), date) is { } match) return match;
        return null;
    }
}
