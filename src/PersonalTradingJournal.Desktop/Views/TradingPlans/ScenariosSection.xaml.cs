using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.Interactions;
using PersonalTradingJournal.Desktop.ViewModels.TradingPlans;

namespace PersonalTradingJournal.Desktop.Views.TradingPlans;

public partial class ScenariosSection : UserControl
{
    public static readonly DependencyProperty IsSectionExpandedProperty = DependencyProperty.Register(nameof(IsSectionExpanded), typeof(bool), typeof(ScenariosSection), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public bool IsSectionExpanded { get => (bool)GetValue(IsSectionExpandedProperty); set => SetValue(IsSectionExpandedProperty, value); }
    public void ExpandSection() => SetCurrentValue(IsSectionExpandedProperty, true);
    private readonly PageFocus _focus;
    public ScenariosSection() { InitializeComponent(); _focus = new(this); }
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _focus.Invalidate();
        ScenarioDetails.IsExpanded = e.NewValue is SessionPreparationViewModel { IsHosted: false } or SessionPreparationViewModel { IsReadOnly: true };
        Conditions.IsExpanded = e.NewValue is SessionPreparationViewModel vm && (vm.IsStandAside || !vm.IsHosted || vm.IsReadOnly);
        if (e.OldValue is SessionPreparationViewModel old) PropertyChangedEventManager.RemoveHandler(old, OnStateChanged, "");
        if (e.NewValue is SessionPreparationViewModel current) PropertyChangedEventManager.AddHandler(current, OnStateChanged, "");
    }
    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionPreparationViewModel.IsStandAside) && sender is SessionPreparationViewModel changed)
        {
            Conditions.IsExpanded = changed.IsStandAside;
            if (changed.IsStandAside) ExpandSection();
        }
        if (e.PropertyName != nameof(SessionPreparationViewModel.ValidationAttempt) || sender is not SessionPreparationViewModel vm || vm.FirstInvalidField is not { } field) return;
        var scenario = vm.Scenarios.FirstOrDefault(s => s.Fields.Contains(field));
        if (field != vm.StandAside && scenario is null) return;
        ExpandSection();
        if (field == vm.StandAside) Conditions.IsExpanded = true;
        else
        {
            vm.SelectedScenario = scenario;
            ScenarioDetails.IsExpanded = true;
        }
        _focus.Request(() => Descendants(this).OfType<TextBox>().FirstOrDefault(t => ReferenceEquals(t.DataContext, field)));
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var next in Descendants(child)) yield return next;
        }
    }
}
