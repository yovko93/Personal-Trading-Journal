using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

namespace PersonalTradingJournal.Desktop.Views.PeriodReviews;

public partial class PeriodPlanTableView : UserControl
{
    public PeriodPlanTableView() => InitializeComponent();

    public static readonly DependencyProperty TableProperty = DependencyProperty.Register(
        nameof(Table), typeof(PeriodPlanTable), typeof(PeriodPlanTableView));
    public PeriodPlanTable? Table { get => (PeriodPlanTable?)GetValue(TableProperty); set => SetValue(TableProperty, value); }

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(PeriodPlanTableView));
    public ICommand? OpenCommand { get => (ICommand?)GetValue(OpenCommandProperty); set => SetValue(OpenCommandProperty, value); }
}
