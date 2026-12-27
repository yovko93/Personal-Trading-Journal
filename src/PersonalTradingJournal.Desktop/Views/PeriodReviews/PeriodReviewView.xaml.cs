using System.Windows;
using System.Windows.Controls;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

namespace PersonalTradingJournal.Desktop.Views.PeriodReviews;

public partial class PeriodReviewView : UserControl
{
    private PeriodReviewViewModel? _workspace;
    private bool _onOverview, _onHistory;

    public PeriodReviewView()
    {
        InitializeComponent();
        Loaded += (_, _) => Track(DataContext as PeriodReviewViewModel);
        DataContextChanged += (_, e) => { if (IsLoaded) Track(e.NewValue as PeriodReviewViewModel); };
        Unloaded += (_, _) => Track(null);
        PeriodScroll.ScrollChanged += (_, e) =>
        {
            if (e.OriginalSource == PeriodScroll && _workspace is { IsLoading: false, HasCurrent: true } vm &&
                _onOverview && e.ExtentHeightChange == 0 && e.VerticalChange != 0)
                vm.ScrollOffset = e.VerticalOffset;
        };
    }

    private void Track(PeriodReviewViewModel? workspace)
    {
        if (_workspace is not null)
        {
            _workspace.PropertyChanged -= OnPageChanged;
            if (_workspace.Manual is { } manual) manual.PropertyChanged -= OnPageChanged;
        }
        _workspace = workspace;
        if (workspace is null) return;
        workspace.PropertyChanged += OnPageChanged;
        if (workspace.Manual is { } next) next.PropertyChanged += OnPageChanged;
        _onOverview = _onHistory = false;
        OnPageChanged(null, new(null));
    }

    private void OnPageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (_workspace is not { } vm) return;
        var overview = vm.ShowOverview && vm.Manual?.IsOpen != true;
        bool history = vm.ShowHistory && vm.Manual?.IsOpen != true;
        bool changed = overview != _onOverview || history != _onHistory;
        if (!changed && !string.IsNullOrEmpty(args.PropertyName)) return;
        if (changed || overview && !vm.IsLoading || history && vm.IsLoading)
        {
            _onOverview = overview;
            _onHistory = history;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                if (_workspace == vm && overview == _onOverview && history == _onHistory)
                    PeriodScroll.ScrollToVerticalOffset(overview ? vm.ScrollOffset : 0);
            }));
        }
    }

    private void OnToolbarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Width < 875;
        Grid.SetRow(AccountTools, compact ? 1 : 0);
        Grid.SetColumn(AccountTools, compact ? 0 : 1);
        AccountTools.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    private void OnHistoryMenu(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.IsOpen = true;
        }
    }

    private void OnDateError(object? sender, DatePickerDateValidationErrorEventArgs e)
    { e.ThrowException = false; if (DataContext is PeriodReviewViewModel vm) vm.SelectedDate = null; }
    private void OnCitationClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { CommandParameter: PeriodCitation citation } || DataContext is not PeriodReviewViewModel vm) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (DataContext != vm || vm.Citation != citation) return;
            CitationDetail.UpdateLayout(); CitationDetail.BringIntoView(); CitationDetail.Focus();
        }));
    }
}

/// <summary>Two balanced columns only when readable; narrow/high-DPI content stacks without a nested scroll area.</summary>
public sealed class ReviewCardsPanel : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 780 : available.Width;
        int columns = width >= 840 ? 2 : 1; double height = 0;
        for (int i = 0; i < InternalChildren.Count; i += columns)
        {
            int count = Math.Min(columns, InternalChildren.Count - i);
            double row = 0;
            for (int j = i; j < Math.Min(i + columns, InternalChildren.Count); j++)
            { InternalChildren[j].Measure(new(width / count, double.PositiveInfinity)); row = Math.Max(row, InternalChildren[j].DesiredSize.Height); }
            height += row;
        }
        return new(width, height);
    }
    protected override Size ArrangeOverride(Size final)
    {
        int columns = final.Width >= 840 ? 2 : 1; double top = 0;
        for (int i = 0; i < InternalChildren.Count; i += columns)
        {
            double row = 0;
            for (int j = i; j < Math.Min(i + columns, InternalChildren.Count); j++) row = Math.Max(row, InternalChildren[j].DesiredSize.Height);
            double width = final.Width / Math.Min(columns, InternalChildren.Count - i);
            for (int j = i; j < Math.Min(i + columns, InternalChildren.Count); j++) InternalChildren[j].Arrange(new((j - i) * width, top, width, row));
            top += row;
        }
        return final;
    }
}
