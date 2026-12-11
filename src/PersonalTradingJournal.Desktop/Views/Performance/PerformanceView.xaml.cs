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
        Loaded += (_, _) => _focus.Request(() => (DataContext as PerformanceViewModel)?.ReturnFocus switch
        {
            "previous" => PreviousButton,
            "current" => CurrentButton,
            "episode" => EpisodePicker,
            "drawdown" => DrawdownChart,
            "curve" => CumulativeChart,
            _ => AccountPicker
        }, waitForEnabled: (DataContext as PerformanceViewModel)?.ReturnFocus is "current" or "previous");
        DataContextChanged += (_, _) => _focus.Invalidate();
        Unloaded += (_, _) => _focus.Invalidate();
    }

    private void OnCardWidth(object sender, SizeChangedEventArgs e) =>
        Cards.Tag = e.NewSize.Width < 480 ? 1 : e.NewSize.Width < 940 ? 2 : 4;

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
