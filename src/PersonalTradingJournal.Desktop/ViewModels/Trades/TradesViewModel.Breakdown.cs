using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Navigation;

namespace PersonalTradingJournal.Desktop.ViewModels.Trades;

internal sealed record MistakeTradeScope(Guid Id, string DisplayName);

public sealed partial class TradesViewModel
{
    internal MistakeTradeScope? MistakeScope { get; private set; }
    internal Func<Task>? ReturnToMistakesAsync { get; set; }
    internal Application.Setups.TradingSetupDetails? SetupScope { get; private set; }
    internal Func<Task>? ReturnToSetupsAsync { get; set; }
    private IAnalyticsTradeContext? _analyticsScope;
    private TradeListQuery? _ordinaryQuery;
    private long _browseEpoch;
    private bool _browseActive = true;
    private bool _browseDisposed;
    private CancellationTokenSource _browseCancellation = new();
    public BreakdownTradeContext? BreakdownScope => _analyticsScope as BreakdownTradeContext;
    public bool HasBreakdownScope => BreakdownScope is not null;
    public bool HasAnalyticsScope => _analyticsScope is not null || SetupScope is not null || MistakeScope is not null;
    private string SourceName => MistakeScope is not null ? "Mistakes" : SetupScope is not null ? "Trading Setups" : _analyticsScope is PerformanceTradeContext ? "Performance" : _analyticsScope is ReviewTradeContext ? "Review" : "Breakdown";
    public string ReturnLabel => $"Back to {SourceName}";
    private static string Contributors(int count) =>
        count == 1 ? "1 original contributor" : $"{count} original contributors";
    public string ReturnHelp
    {
        get
        {
            if (MistakeScope is not null) return $"Return to {MistakeScope.DisplayName} in Mistakes.";
            if (SetupScope is not null) return $"Return to {SetupScope.Name} in Trading Setups.";
            const string action = "Return to the analysis and refresh its applied filters. Your unapplied edits are kept.";
            // Focus goes to Back before the list read finishes. Announce the original
            // scope here without reading a transient count of zero available Trades.
            if (_analyticsScope is BreakdownTradeContext breakdown)
                return $"{breakdown.GroupingLabel}: {breakdown.GroupLabel}. {Contributors(breakdown.OriginalCount)}. {breakdown.AppliedContext}. {action}";
            if (_analyticsScope is ReviewTradeContext review)
                return $"{review.Selection}. {Contributors(review.Cohort.TradeIds.Count)}. {review.AppliedContext}. Return to Review.";
            if (_analyticsScope is not PerformanceTradeContext scope) return action;
            return $"{scope.Selection}. {Contributors(scope.Cohort.TradeIds.Count)}. {scope.AppliedContext}. {action}";
        }
    }
    public string ExitLabel => $"Exit {SourceName} scope";
    public string EmptyTradeListMessage => MistakeScope is not null ? "No trades currently use this Mistake."
        : SetupScope is not null ? "No trades currently use this Setup." : HasAnalyticsScope
        ? $"No original contributors are currently available. Refresh this list or return to {SourceName} to refresh the analysis."
        : HasClosurePeriod && AnchorDate is null ? "Select an anchor date or choose All dates to see Trades."
        : HasListFilters ? "No Trades match these filters. Change a selection or clear filters."
        : "No trades recorded yet.";
    private bool _breakdownPageLoaded;
    public string AnalyticsScopeSummary
    {
        get
        {
            if (MistakeScope is { } mistake)
                return $"Mistake · {mistake.DisplayName}\n{TotalCount} trades · All accounts, dates and currencies · Open and closed. Your Trades filters are paused.";
            if (SetupScope is { } setup)
                return $"Trading Setup · {setup.Name}\n{TotalCount} trades · All accounts, dates and currencies · Open and closed. Your Trades filters are paused.";
            if (_analyticsScope is not { } scope) return "";
            if (scope is BreakdownTradeContext breakdown)
            {
                string count = _breakdownPageLoaded && TotalCount != breakdown.OriginalCount
                    ? $"{TotalCount} of {breakdown.OriginalCount} available"
                    : breakdown.OriginalCount == 1 ? "1 trade" : $"{breakdown.OriginalCount} trades";
                string period = breakdown.PeriodLabel.Length > 0 ? $" · {breakdown.PeriodLabel}" : "";
                return $"{count}{period} · {breakdown.Selection.Query.Currency} · {breakdown.FinancialSource} · List filters paused";
            }
            if (scope is ReviewTradeContext review)
                return $"Review · {review.Selection}\n{review.AppliedContext}\n{TotalCount} of {review.Cohort.TradeIds.Count} available · Current records · List filters paused";
            if (scope is not PerformanceTradeContext performance) throw new InvalidOperationException("Unknown analysis scope.");
            string title = performance.Selection;
            string contributors = Contributors(scope.Cohort.TradeIds.Count);
            return $"{SourceName} · {title}\n{scope.AppliedContext}\n{TotalCount} currently available of {contributors} · {scope.FinancialSource}. Current records, not historical values. New matching Trades are excluded. Your Trades list filters are paused until you exit {SourceName} scope.";
        }
    }
    public Func<Task>? ReturnToReviewAsync { get; set; }
    public Func<Task>? ReturnToPerformanceAsync { get; set; }
    public Func<Task>? ReturnToBreakdownAsync { get; set; }
    public IAsyncRelayCommand BackToBreakdownCommand { get; private set; } = null!;
    public IAsyncRelayCommand ExitBreakdownScopeCommand { get; private set; } = null!;
    private void InitializeBreakdownCommands()
    {
        BackToBreakdownCommand = new AsyncRelayCommand(async () =>
        {
            var back = MistakeScope is not null ? ReturnToMistakesAsync : SetupScope is not null ? ReturnToSetupsAsync : HasBreakdownScope ? ReturnToBreakdownAsync
                : _analyticsScope is ReviewTradeContext ? ReturnToReviewAsync : ReturnToPerformanceAsync;
            if (HasAnalyticsScope && TryLeaveBreakdownScope() && back is not null) await back();
        });
        ExitBreakdownScopeCommand = new AsyncRelayCommand(ExitBreakdownScopeAsync);
    }
    public bool TryLeaveBreakdownScope()
    {
        if (HasTradeDetailDraft)
        {
            const string message = "Save or cancel the open form before leaving Trades.";
            if (IsSetupEditorOpen) TradingSetupSaveErrorMessage = message;
            else if (IsMistakeEditorOpen) AssignMistakeErrorMessage = message;
            else if (IsInitialRiskEditorOpen) InitialRiskError = message;
            else TradeDescriptionError = message;
            return false;
        }

        if (!HasAnalyticsScope) return true;
        if (IsTradeFormVisible || IsCloseTradeVisible || IsAddScreenshotVisible || IsSaving || IsUpdatingTrade || IsDeletingTrade || IsTradingSetupSaving || IsAddingScreenshot || IsDeletingScreenshot || IsClosingTrade || IsTradeDetailLoading || IsTradeScreenshotsLoading || IsTradeMistakesLoading || IsAssigningMistake || IsRemovingMistake || IsScreenshotPreviewLoading)
        {
            TradeListErrorMessage = $"Finish or cancel the current Trade operation before leaving the {SourceName} list. Your entered work is retained.";
            return false;
        }
        return true;
    }
    private void InvalidateBrowse(bool invalidateData = true)
    {
        _browseEpoch++;
        var previous = _browseCancellation; _browseCancellation = new(); previous.Cancel(); previous.Dispose();
        _pendingSort = null;
        if (invalidateData) _hasTradeListLoadedSuccessfully = false;
        IsTradeListLoading = false;
    }
    public void ActivateBrowse() { if (!_browseDisposed) _browseActive = true; }
    public void DeactivateBrowse()
    {
        if (_browseDisposed) return;
        _browseActive = false; InvalidateBrowse(IsTradeListLoading || HasAnalyticsScope);
        // Performance is an excursion. Release its membership without issuing a read
        // while the list is inactive. Breakdown retains its established Back behavior.
        if (MistakeScope is not null || SetupScope is not null || _analyticsScope is PerformanceTradeContext or ReviewTradeContext) RestoreOrdinaryQuery();
        ClearTradingSetupSuccess();
        ShowTradeDetailCommand.Cancel(); ShowTradeEditCommand.Cancel(); ShowSelectedTradeEditCommand.Cancel();
        IsTradeDetailLoading = false;
    }
    public void DisposeBrowse()
    {
        if (_browseDisposed) return;
        DeactivateBrowse(); _browseDisposed = true; _browseCancellation.Dispose();
    }
    public bool SetBreakdownScope(BreakdownTradeContext scope) => SetAnalyticsScope(scope);
    public bool SetAnalyticsScope(IAnalyticsTradeContext scope)
    {
        if (_browseDisposed || !TryLeaveBreakdownScope()) return false;
        if (_analyticsScope?.NavigationId == scope.NavigationId) return false;
        return BeginScope(scope, null);
    }

    internal bool SetSetupScope(Application.Setups.TradingSetupDetails setup) =>
        !_browseDisposed && TryLeaveBreakdownScope() && BeginScope(null, setup);

    internal bool SetMistakeScope(MistakeTradeScope mistake) =>
        !_browseDisposed && TryLeaveBreakdownScope() && BeginScope(null, null, mistake);

    private bool BeginScope(IAnalyticsTradeContext? scope, Application.Setups.TradingSetupDetails? setup,
        MistakeTradeScope? mistake = null)
    {
        _ordinaryQuery ??= CreateTradeListQuery();
        InvalidateBrowse(); ResetTransientState();
        MistakeScope = mistake;
        SetupScope = setup;
        _analyticsScope = scope; CurrentPage = 1;
        _breakdownPageLoaded = false;
        CurrentSortColumn = TradeListSortColumn.OpenedAtUtc; CurrentSortDirection = TradeListSortDirection.Descending;
        RecentTrades = []; TotalCount = 0; TradeListErrorMessage = null;
        NotifyBreakdownScope(); return true;
    }
    public async Task ExitBreakdownScopeAsync()
    {
        if (_browseDisposed || !HasAnalyticsScope || !TryLeaveBreakdownScope()) return;
        InvalidateBrowse(); ResetTransientState();
        RestoreOrdinaryQuery();
        await LoadTradeListAsync(true, CancellationToken.None);
    }
    private void RestoreOrdinaryQuery()
    {
        MistakeScope = null;
        SetupScope = null;
        _analyticsScope = null;
        var query = _ordinaryQuery; _ordinaryQuery = null;
        CurrentPage = query is not null && query.Setup == SelectedSetupFilter &&
            query.TradingAccountId == FilterAccount.Id && query.InstrumentId == FilterInstrument.Id &&
            query.Mistake == FilterMistake.Filter && query.Direction == FilterDirection && query.Status == FilterStatus
            ? query.PageNumber : 1;
        CurrentSortColumn = query?.SortColumn ?? TradeListSortColumn.OpenedAtUtc;
        CurrentSortDirection = query?.SortDirection ?? TradeListSortDirection.Descending;
        RecentTrades = []; TotalCount = 0; NotifyBreakdownScope();
    }
    private void NotifyBreakdownScope()
    {
        OnPropertyChanged(nameof(HasBreakdownScope)); OnPropertyChanged(nameof(BreakdownScope)); OnPropertyChanged(nameof(AnalyticsScopeSummary));
        OnPropertyChanged(nameof(HasAnalyticsScope));
        OnPropertyChanged(nameof(ReturnLabel)); OnPropertyChanged(nameof(ReturnHelp)); OnPropertyChanged(nameof(ExitLabel));
        OnPropertyChanged(nameof(ShowListFilters));
        OnPropertyChanged(nameof(HasListFilters));
        OnPropertyChanged(nameof(EmptyTradeListMessage));
    }
}
