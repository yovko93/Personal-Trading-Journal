using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PersonalTradingJournal.Desktop.Interactions;
using PersonalTradingJournal.Desktop.ViewModels.Performance;

namespace PersonalTradingJournal.Desktop.Views.Performance;

public partial class PerformanceView : UserControl
{
    private readonly PageFocus _focus;
    public PerformanceView()
    {
        InitializeComponent();
        LoadingSkeleton.ReportView = this;
        _focus = new(this);
        FocusManager.SetIsFocusScope(this, true);
        foreach (var picker in new[] { FromDate, ToDate })
        {
            picker.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.F4 && !((e.Key == Key.System ? e.SystemKey : e.Key) == Key.Down &&
                    Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))) return;
                picker.IsDropDownOpen = !picker.IsDropDownOpen;
                e.Handled = true;
            };
            picker.CalendarClosed += (_, _) =>
                _focus.Request(() => picker.Template.FindName("DraftDateText", picker) as FrameworkElement);
        }
        Loaded += (_, _) =>
        {
            if (DataContext is not PerformanceViewModel { ReturnFocus: not null } vm)
            {
                _focus.Request(() => AccountPicker);
                return;
            }
            _focus.Request(() => vm.NeedsRetry ? RetryButton : vm.ReturnFocus switch
            {
                "previous" when PreviousButton.IsVisible && PreviousButton.IsEnabled => PreviousButton,
                "current" when CurrentButton.IsVisible && CurrentButton.IsEnabled => CurrentButton,
                "episode" when vm.Applied?.HasEpisodes == true => EpisodePicker,
                "episode" or "drawdown" when DrawdownChart.Plot?.Count > 0 => DrawdownChart,
                "curve" when CumulativeChart.Plot?.Count > 0 => CumulativeChart,
                _ => RefreshButton
            }, waitUntilEnabled: PeriodActions);
        };
        DataContextChanged += (_, _) => ResetInteractions();
        Unloaded += (_, _) => ResetInteractions();
    }

    private void ResetInteractions()
    {
        _focus.Invalidate();
        CurrencyOptions.ContextMenu.IsOpen = false;
    }

    internal static int CardColumns(double width) => width < 480 ? 1 : width < 940 ? 2 : 4;
    internal static bool StackCharts(double width) => width < 950;

    private void OnCardWidth(object sender, SizeChangedEventArgs e) =>
        Cards.Tag = CardColumns(e.NewSize.Width);

    private void OnTableWidth(object sender, SizeChangedEventArgs e) =>
        ComparisonRows.Tag = e.NewSize.Width < 620 ? "Compact" : "Wide";

    private void OnCurrencySelected(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PerformanceViewModel vm || e.OriginalSource is not MenuItem { Header: string currency })
            return;

        vm.Currency = currency;
        CurrencyOptions.ContextMenu.IsOpen = false;
    }

    private void OnRowWidth(object sender, SizeChangedEventArgs e)
    {
        var grid = (Grid)sender;
        var right = (Border)grid.Children[1];
        bool narrow = StackCharts(e.NewSize.Width);
        grid.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(right, narrow ? 1 : 0);
        Grid.SetColumn(right, narrow ? 0 : 1);
        right.Margin = narrow ? new(0, 12, 0, 0) : new(12, 0, 0, 0);
    }
}
