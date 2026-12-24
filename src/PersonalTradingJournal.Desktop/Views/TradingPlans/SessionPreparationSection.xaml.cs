using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.Interactions;
using PersonalTradingJournal.Desktop.Validation;
using PersonalTradingJournal.Desktop.ViewModels.TradingPlans;

namespace PersonalTradingJournal.Desktop.Views.TradingPlans;

public partial class SessionPreparationSection : UserControl
{
    public static readonly DependencyProperty IsSectionExpandedProperty = DependencyProperty.Register(nameof(IsSectionExpanded), typeof(bool), typeof(SessionPreparationSection), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public bool IsSectionExpanded { get => (bool)GetValue(IsSectionExpandedProperty); set => SetValue(IsSectionExpandedProperty, value); }
    public void ExpandSection() => SetCurrentValue(IsSectionExpandedProperty, true);
    private readonly PageFocus _focus;
    public SessionPreparationSection() { InitializeComponent(); _focus = new(this); }
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = ActualWidth < 430;
        SectionExpander.StackHeaderActions = narrow;
        int index = 0;
        foreach (UIElement cell in Prices.Children)
        {
            Grid.SetRow(cell, narrow ? index : index / 2);
            Grid.SetColumn(cell, narrow ? 0 : index % 2);
            Grid.SetColumnSpan(cell, narrow ? 2 : 1);
            index++;
        }
    }
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _focus.Invalidate();
        InstrumentPicker.IsChecked = false;
        SavedMarketContext.IsExpanded = false;
        Extras.IsExpanded = e.NewValue is SessionPreparationViewModel { IsHosted: false } or SessionPreparationViewModel { IsReadOnly: true };
        if (e.OldValue is SessionPreparationViewModel old) PropertyChangedEventManager.RemoveHandler(old, OnStateChanged, "");
        if (e.NewValue is SessionPreparationViewModel current) PropertyChangedEventManager.AddHandler(current, OnStateChanged, "");
    }
    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SessionPreparationViewModel.IsStandAside) or nameof(SessionPreparationViewModel.SelectedInstrument)
            or nameof(SessionPreparationViewModel.IsDraftLocked))
            SavedMarketContext.IsExpanded = false;
        if (e.PropertyName == nameof(SessionPreparationViewModel.ShowInstrumentActions) && sender is SessionPreparationViewModel { ShowInstrumentActions: false })
            InstrumentPicker.IsChecked = false;
        if (e.PropertyName != nameof(SessionPreparationViewModel.ValidationAttempt) || sender is not SessionPreparationViewModel vm) return;
        if (vm.RiskFields.Contains(vm.FirstInvalidField!)) return;
        if (vm.FirstInvalidField == vm.StandAside || vm.Scenarios.Any(s => s.Fields.Contains(vm.FirstInvalidField!))) return;
        // Errors in a nonselected context must be made visible, not silently saved from an older value.
        var field = vm.FirstInvalidField;
        if (field is null) return;
        if (field == vm.News || vm.Contexts.Any(c => c.Levels.Contains(field))) Extras.IsExpanded = true;
        var invalid = vm.Contexts.FirstOrDefault(c => c.Fields.Contains(field!));
        if (invalid is not null) vm.SelectedInstrument = invalid;
        if (vm.IsStandAside && field == invalid?.Thesis) SavedMarketContext.IsExpanded = true;
        // Wait for the selected context's bindings/layout and respect any newer user input.
        ExpandSection();
        _focus.Request(() => Descendants(this).OfType<TextBox>().FirstOrDefault(t => t.IsVisible && ReferenceEquals(t.DataContext, field)));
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
