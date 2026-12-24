using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.Validation;
using PersonalTradingJournal.Desktop.ViewModels.Rules;
using PersonalTradingJournal.Desktop.Diagnostics;
using System.Collections.Specialized;

namespace PersonalTradingJournal.Desktop.Views.Rules;

public partial class RulesView : UserControl
{
    private RulesDragDiagnostics? DragDiagnostics => (DataContext as RulesViewModel)?.DragDiagnostics;
    public RulesView()
    {
        InitializeComponent();
        Loaded += (_, _) => RevealPlanRule();
        if (RulesDragDiagnostics.Enabled)
        {
            LayoutUpdated += (_, _) => DragDiagnostics?.Count(RuleDragCounter.ViewLayouts);
            ((INotifyCollectionChanged)RuleRows.Items).CollectionChanged += (_, e) =>
            {
                DragDiagnostics?.Count(RuleDragCounter.CollectionChanges);
                if (e.Action == NotifyCollectionChangedAction.Reset) DragDiagnostics?.Count(RuleDragCounter.CollectionResets);
                if (e.Action == NotifyCollectionChangedAction.Move) DragDiagnostics?.Count(RuleDragCounter.CollectionMoves);
            };
        }
    }
    private void OnRowLoaded(object sender, RoutedEventArgs e) => DragDiagnostics?.Count(RuleDragCounter.RowsLoaded);
    private void OnEditorLoaded(object sender, RoutedEventArgs e)
    {
        // Moving a clean edit to Create can keep IsEditing=true. The new host still needs focus.
        if (ReferenceEquals(sender, e.OriginalSource) && DataContext is RulesViewModel vm)
            OnStateChanged(vm, new PropertyChangedEventArgs(vm.HasErrors ? nameof(RulesViewModel.ValidationAttempt) : nameof(RulesViewModel.IsEditing)));
    }
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is RulesViewModel old) PropertyChangedEventManager.RemoveHandler(old, OnStateChanged, "");
        if (e.NewValue is RulesViewModel current) PropertyChangedEventManager.AddHandler(current, OnStateChanged, "");
    }
    private double _unfilteredOffset;
    private bool _filtered;
    private void RevealPlanRule()
    {
        if (IsLoaded && DataContext is RulesViewModel { FocusRuleId: Guid id })
        {
            UpdateLayout();
            FocusRow(id);
        }
    }
    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RulesViewModel.FocusRuleId))
            Dispatcher.BeginInvoke(RevealPlanRule);
        if (e.PropertyName == nameof(RulesViewModel.SearchText) && sender is RulesViewModel model)
        {
            bool filtering = !string.IsNullOrWhiteSpace(model.SearchText);
            if (!_filtered && filtering) _unfilteredOffset = RulesScroller.VerticalOffset;
            RulesScroller.ScrollToVerticalOffset(filtering ? 0 : _unfilteredOffset);
            _filtered = filtering;
        }
        if (e.PropertyName == nameof(RulesViewModel.Rules)) DragDiagnostics?.Count(RuleDragCounter.ItemsSourceChanges);
        if (e.PropertyName is not (nameof(RulesViewModel.ValidationAttempt) or nameof(RulesViewModel.IsEditing) or nameof(RulesViewModel.IsTitleEditorOpen))) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsLoaded || !ReferenceEquals(DataContext, sender) || sender is not RulesViewModel vm) return;
            if (e.PropertyName == nameof(RulesViewModel.IsTitleEditorOpen))
            {
                UpdateLayout();
                if (vm.IsTitleEditorOpen) { TitleNameField.BringIntoView(); TitleNameField.Focus(); }
                else ModifyTitle.Focus();
                return;
            }
            if (e.PropertyName == nameof(RulesViewModel.ValidationAttempt))
            {
                var first = Descendants(this).OfType<TextBox>().FirstOrDefault(FormValidation.GetIsInvalid);
                first?.BringIntoView(); first?.Focus();
            }
            else if (vm.IsEditing)
            {
                UpdateLayout();
                var first = Descendants(this).OfType<TextBox>().FirstOrDefault(box => box.IsVisible && box.DataContext is RuleField);
                // Reveal the row header and first field together, not the entire tall form.
                if (vm.EditingRuleId is Guid id)
                {
                    var row = Descendants(RuleRows).OfType<Grid>().FirstOrDefault(g => g.Name == "RuleRowLayout" && g.DataContext is RuleRow r && r.Id == id);
                    if (row is not null && first is not null)
                        row.BringIntoView(new Rect(0, 0, row.ActualWidth, first.TranslatePoint(new Point(0, first.ActualHeight), row).Y));
                }
                first?.BringIntoView(); first?.Focus();
            }
            else
            {
                var edit = Descendants(RuleRows).OfType<Button>().FirstOrDefault(b => Equals(b.Content, "Edit") && b.DataContext is RuleRow r && r.Id == vm.SelectedRule?.Id);
                if (edit is not null) edit.Focus(); else CreateRule.Focus();
            }
        });
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0) return;
        // Let text scroll locally, then hand the wheel to the page.
        for (DependencyObject? source = e.OriginalSource as DependencyObject; source is not null && source != RulesScroller;
             source = source is Visual ? VisualTreeHelper.GetParent(source) : null)
        {
            if (source is TextBox box && (e.Delta > 0 ? box.VerticalOffset > 0 : box.VerticalOffset + box.ViewportHeight < box.ExtentHeight)) return;
            if (source is ScrollViewer { Name: "RuleTextScroller" } text &&
                (e.Delta > 0 ? text.VerticalOffset > 0 : text.VerticalOffset < text.ScrollableHeight))
            {
                text.ScrollToVerticalOffset(text.VerticalOffset - e.Delta);
                e.Handled = true;
                return;
            }
        }
        RulesScroller.ScrollToVerticalOffset(RulesScroller.VerticalOffset - e.Delta);
        e.Handled = true;
    }
}

public sealed class CompactRuleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is double width && width < 460;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Only the captured editing identity hosts the shared form, never a row index.</summary>
public sealed class RuleInlineEditorConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [Guid row, Guid editing, RulesViewModel vm] && row == editing ? vm : null;
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
