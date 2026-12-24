using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.Interactions;
using PersonalTradingJournal.Desktop.ViewModels.TradingPlans;

namespace PersonalTradingJournal.Desktop.Views.TradingPlans;

public partial class TradingPlanWorkspaceView : UserControl
{
    private readonly PageFocus _focus;
    private PrincipleRow? _removingPrinciple;
    public TradingPlanWorkspaceView() { InitializeComponent(); _focus = new(this); }
    private void OnBriefSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 820;
        Grid.SetColumn(SideColumn, narrow ? 0 : 1);
        Grid.SetRow(SideColumn, narrow ? 1 : 0);
        Grid.SetColumnSpan(MainColumn, narrow ? 2 : 1);
        Grid.SetColumnSpan(SideColumn, narrow ? 2 : 1);
        MainColumn.Margin = narrow ? new Thickness(0) : new Thickness(0, 0, 14, 0);
    }
    private void OnTopBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 700;
        Grid.SetRow(TopActions, narrow ? 1 : 0); Grid.SetColumn(TopActions, narrow ? 0 : 1);
        Grid.SetColumnSpan(TopActions, narrow ? 2 : 1);
        TopActions.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _focus.Invalidate(); _removingPrinciple = null;
        if (e.OldValue is TradingPlanWorkspaceViewModel old)
        { PropertyChangedEventManager.RemoveHandler(old, OnState, ""); PropertyChangedEventManager.RemoveHandler(old.Principles, OnPrincipleState, ""); }
        if (e.NewValue is TradingPlanWorkspaceViewModel current)
        { PropertyChangedEventManager.AddHandler(current, OnState, ""); PropertyChangedEventManager.AddHandler(current.Principles, OnPrincipleState, ""); }
    }
    private void OnPrincipleState(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DailyTradingPrinciplesViewModel.IsBusy) && sender is DailyTradingPrinciplesViewModel { IsBusy: false })
            _removingPrinciple = null; // A failed/cancelled removal must not influence a later reload's focus.
        if (sender is DailyTradingPrinciplesViewModel state)
        {
            if (e.PropertyName == nameof(state.IsAdding) && state.IsAdding)
                _focus.Request(() => PrincipleInput);
            if (e.PropertyName == nameof(state.ValidationAttempt) || e.PropertyName == nameof(state.EditingId))
            {
                if (state.IsEditing)
                    _focus.Request(() => Descendants(PrincipleRows).OfType<TextBox>().FirstOrDefault(t => t.Name == "PrincipleEditInput" && t.IsVisible));
                else if (state.IsAdding) _focus.Request(() => PrincipleInput);
                else if (state.Rows.Any(r => r.Value.Id == state.ReturnFocusId))
                    _focus.Request(() => FindEdit(state.ReturnFocusId));
            }
        }
        if (e.PropertyName == nameof(DailyTradingPrinciplesViewModel.Rows) && _removingPrinciple is { } removed &&
            sender is DailyTradingPrinciplesViewModel vm && vm.Rows.All(r => r.Value.Id != removed.Value.Id))
        {
            _removingPrinciple = null;
            _focus.Request(() =>
            {
                var next = vm.Rows.ElementAtOrDefault(Math.Min(removed.Number - 1, vm.Rows.Count - 1));
                return next is null ? BeginAdd : FindEdit(next.Value.Id);
            });
        }
    }
    private Button? FindEdit(Guid? id) => Descendants(PrincipleRows).OfType<Button>()
        .FirstOrDefault(b => b.Name == "EditPrinciple" && b.DataContext is PrincipleRow row && row.Value.Id == id);
    private void OnPrincipleEntrySizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 320;
        Grid.SetRow(PrincipleAdd, narrow ? 1 : 0); Grid.SetColumn(PrincipleAdd, narrow ? 0 : 1);
        Grid.SetColumnSpan(PrincipleInput, narrow ? 2 : 1);
        PrincipleAdd.HorizontalAlignment = narrow ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
    }
    private void OnPrincipleRemoveClick(object sender, RoutedEventArgs e)
    { _removingPrinciple = sender is Button b && (b.IsKeyboardFocusWithin || ReferenceEquals(FocusManager.GetFocusedElement(this), b)) ? b.DataContext as PrincipleRow : null; }
    private void OnState(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TradingPlanWorkspaceViewModel.DateValidationAttempt))
            _focus.Request(() => PlanDate.Template.FindName("RawDate", PlanDate) as FrameworkElement);
        if (e.PropertyName == nameof(TradingPlanWorkspaceViewModel.ReadinessFocusRequest) && DataContext is TradingPlanWorkspaceViewModel { Editor: { } editor })
        {
            if (editor.IsDraftLocked) { _focus.Request(() => EditDraft); return; }
            if (editor.CurrencyError.Length != 0) { _focus.Request(() => PlannedCurrency); return; }
            if (editor.HasValidationErrors) return; // The owning component routes raw errors.
            string? field = editor.ReadinessBlockers.FirstOrDefault()?.Field;
            if (field == "Session") { Preparation.ExpandSection(); _focus.Request(() => (ComboBox)Preparation.FindName("SessionSelector")); return; }
            if (field is "Draft" or "Save") { _focus.Request(() => SaveDraft); return; }
            if (field == "Conflict") { _focus.Request(() => More); return; }
            if (field is "Instruments" || field?.StartsWith("Instruments[", StringComparison.Ordinal) == true) Preparation.ExpandSection();
            if (field == "StandAside") ((Expander)Scenarios.FindName("Conditions")).IsExpanded = true;
            if (field is "Scenarios" or "StandAside" || field?.StartsWith("Scenarios[", StringComparison.Ordinal) == true) Scenarios.ExpandSection();
            if (field == "References") Risk.ExpandSection();
            if (field == "Focus") Preparation.ExpandSection();
            if (field == "Scenarios" && editor.IsStandAside)
            {
                _focus.Request(() => (Button)Scenarios.FindName("ResolveConflict"));
                return;
            }
            object? target = field switch { "Focus" => editor.Focus, "StandAside" => editor.StandAside, _ => null };
            if (field?.StartsWith("Instruments[", StringComparison.Ordinal) == true)
            {
                int index = int.Parse(field.Split('[', ']')[1], System.Globalization.CultureInfo.InvariantCulture);
                editor.SelectedInstrument = editor.Contexts[index];
                if (field.EndsWith("MarketThesis", StringComparison.Ordinal)) target = editor.SelectedInstrument.Thesis;
                else { _focus.Request(() => Descendants(Preparation).OfType<ComboBox>().FirstOrDefault(c => c.Name == "BiasSelector")); return; }
            }
            if (field?.StartsWith("Scenarios[", StringComparison.Ordinal) == true)
            {
                int index = int.Parse(field.Split('[', ']')[1], System.Globalization.CultureInfo.InvariantCulture);
                var scenario = editor.Scenarios[index];
                target = field.Split('.')[1] switch { "Name" => scenario.Name, "Condition" => scenario.Condition,
                    "Response" => scenario.Response, "Invalidation" => scenario.Invalidation, _ => null };
                editor.SelectedScenario = scenario;
                if (target is not null) Scenarios.ScenarioDetails.IsExpanded = true;
                if (target is null) { _focus.Request(() => Descendants(Scenarios).OfType<Button>().FirstOrDefault(c => c.Name == "Direction" && ReferenceEquals(c.DataContext, scenario))); return; }
            }
            if (target is not null) _focus.Request(() => Descendants(this).OfType<TextBox>().FirstOrDefault(t => ReferenceEquals(t.DataContext, target)));
            else if (field == "Currency") _focus.Request(() => PlannedCurrency);
            else if (field == "Instruments")
            {
                _focus.Request(() => (ComboBox)Preparation.FindName("FirstSelector"));
            }
            else if (field == "Scenarios") _focus.Request(() => (Button)Scenarios.FindName("QuickLong"));
            else if (field == "References") _focus.Request(() => editor.RequiresReferenceRefresh ? (Button)Risk.FindName("RefreshLinks") : More);
        }
    }
    private void OnDateKey(object sender, KeyEventArgs e)
    {
        if (DataContext is not TradingPlanWorkspaceViewModel vm) return;
        if (e.Key == Key.Enter && vm.OpenDateCommand.CanExecute(null)) { vm.OpenDateCommand.Execute(null); e.Handled = true; }
        if (e.Key == Key.F4) { PlanDate.IsDropDownOpen = !PlanDate.IsDropDownOpen; e.Handled = true; }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var item in Descendants(child)) yield return item;
        }
    }
}
