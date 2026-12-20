using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        DataContextChanged += (_, _) => _focus.Invalidate();
        Unloaded += (_, _) => _focus.Invalidate();
    }

    private void OnCardWidth(object sender, SizeChangedEventArgs e) =>
        Cards.Tag = e.NewSize.Width < 480 ? 1 : e.NewSize.Width < 940 ? 2 : 4;

    private void OnTableWidth(object sender, SizeChangedEventArgs e) =>
        ComparisonRows.Tag = e.NewSize.Width < 620 ? "Compact" : "Wide";

    private void ShowCurrencies(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PerformanceViewModel vm) return;
        var menu = new ContextMenu { PlacementTarget = CurrencyPicker, Placement = PlacementMode.Bottom };
        menu.SetResourceReference(StyleProperty, "PtjEntityActionMenuStyle");
        foreach (var currency in vm.Currencies)
        {
            var item = new MenuItem { Header = currency };
            item.Click += (_, _) => vm.Currency = currency;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void OnRowWidth(object sender, SizeChangedEventArgs e)
    {
        var grid = (Grid)sender;
        var right = (Border)grid.Children[1];
        bool narrow = e.NewSize.Width < 950;
        grid.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(right, narrow ? 1 : 0);
        Grid.SetColumn(right, narrow ? 0 : 1);
        right.Margin = narrow ? new(0, 12, 0, 0) : new(12, 0, 0, 0);
    }
}
