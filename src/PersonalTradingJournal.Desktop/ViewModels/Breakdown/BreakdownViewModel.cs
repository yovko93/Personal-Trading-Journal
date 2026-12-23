using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Application.Trades;

namespace PersonalTradingJournal.Desktop.ViewModels.Breakdown;

// WPF can expose the selected item's string to Narrator even with DisplayMemberPath set.
public sealed record BreakdownReferenceOption(Guid? Id, string Name, bool Available = true)
{
    public override string ToString() => Name;
}

public sealed record BreakdownChoice<T>(T Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Session-local draft filters and one atomically published, query-owned result.</summary>
public sealed partial class BreakdownViewModel : ObservableObject, IDisposable
{
    private readonly IBreakdownAnalyticsReader _reader;
    private readonly ITradingAccountReader _accounts;
    private readonly IInstrumentReader _instruments;
    private readonly TimeProvider _time;
    private CancellationTokenSource? _cancellation;
    private long _generation, _draftVersion;
    private bool _active, _disposed, _started, _loading, _stale;
    private DateOnly _anchor, _weekAnchor, _monthAnchor;
    private DashboardPeriod _period;
    private BreakdownGrouping _grouping = BreakdownGrouping.Instrument;
    private BreakdownCalculationMode _mode = BreakdownCalculationMode.NetPreferred;
    private string _currency = "USD", _start = "", _end = "", _defaultCurrency = "USD";
    private BreakdownReferenceOption _account = new(null, "All accounts"), _instrument = new(null, "All instruments");
    private IReadOnlyList<BreakdownReferenceOption> _accountOptions = [], _instrumentOptions = [];
    private IReadOnlyList<string> _currencies = [];
    private BreakdownAnalyticsSnapshot? _result;
    private BreakdownPresentation? _presentation;
    private IReadOnlyList<BreakdownGroupPresentation> _groupRows = [];
    private BreakdownGroupKey? _selectedGroupKey;
    private BreakdownSortColumn? _sortColumn;
    private bool _sortDescending;
    private BreakdownChartMetric _chartMetric;
    private BreakdownChartPresentation? _chart;
    private BreakdownQuery? _submitted;
    private (Guid Id, string Name)? _submittedSetup, _appliedSetup;
    private bool _initializeCurrencyOnRetry, _submittedRefresh;
    private string _status = "Apply filters to load Breakdown.";
    private string? _error, _dateError, _currencyError;
    private string? _resultAccount, _resultInstrument;

    public BreakdownViewModel(IBreakdownAnalyticsReader reader, ITradingAccountReader accounts,
        IInstrumentReader instruments, TimeProvider time)
    {
        _reader = reader; _accounts = accounts; _instruments = instruments; _time = time;
        _anchor = _weekAnchor = _monthAnchor = Today;
        _accountOptions = [_account]; _instrumentOptions = [_instrument];
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => HasResult, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        RetryCommand = new AsyncRelayCommand(RetryAsync, () => CanRetry);
        ResetDraftCommand = new RelayCommand(ResetDraft, () => HasResult);
        SortMetricCommand = new RelayCommand(() => SortGroups(MetricColumn));
        NaturalOrderCommand = new RelayCommand(() => SetOrder(null, false));
        ShowTradesCommand = new RelayCommand(() => ChartMetric = BreakdownChartMetric.Trades);
        ResetCommand = new AsyncRelayCommand(ResetAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        CancelCommand = new RelayCommand(Cancel, () => IsLoading);
        PreviousPeriodCommand = new RelayCommand(() => MovePeriod(-1), () => CanMovePeriod(-1));
        NextPeriodCommand = new RelayCommand(() => MovePeriod(1), () => CanMovePeriod(1));
        ViewTradesCommand = new AsyncRelayCommand<BreakdownGroupPresentation>(ViewTradesAsync, CanViewTrades);
    }

    public IReadOnlyList<BreakdownChoice<DashboardPeriod>> Periods { get; } =
        [new(DashboardPeriod.All, "All history"), new(DashboardPeriod.Week, "Week"),
         new(DashboardPeriod.Month, "Month"), new(DashboardPeriod.Year, "Current year"), new(DashboardPeriod.Custom, "Custom dates")];
    public IReadOnlyList<BreakdownChoice<BreakdownGrouping>> Groupings { get; } =
        [new(BreakdownGrouping.TradingSetup, "Setup"), new(BreakdownGrouping.Instrument, "Instrument"),
         new(BreakdownGrouping.Direction, "Direction"), new(BreakdownGrouping.EntryWeekday, "Entry weekday"),
         new(BreakdownGrouping.EntryHour, "Entry hour"), new(BreakdownGrouping.Account, "Account"),
         new(BreakdownGrouping.HoldingDuration, "Hold time")];
    public IReadOnlyList<BreakdownChoice<BreakdownCalculationMode>> Modes { get; } =
        [new(BreakdownCalculationMode.NetPreferred, "Net preferred"), new(BreakdownCalculationMode.Gross, "Gross")];
    public IReadOnlyList<BreakdownReferenceOption> Accounts { get => _accountOptions; private set => SetProperty(ref _accountOptions, value); }
    public IReadOnlyList<BreakdownReferenceOption> Instruments { get => _instrumentOptions; private set => SetProperty(ref _instrumentOptions, value); }
    public IReadOnlyList<string> Currencies { get => _currencies; private set { SetProperty(ref _currencies, value); OnPropertyChanged(nameof(CurrencySuggestions)); } }
    public string CurrencySuggestions => $"Catalog suggestions: {string.Join(", ", Currencies)}. You may type another historical pricing currency. No currency conversion.";
    public BreakdownReferenceOption SelectedAccount { get => _account; set { if (value is not null && SetProperty(ref _account, value)) Edited(); } }
    public BreakdownReferenceOption SelectedInstrument { get => _instrument; set { if (value is not null && SetProperty(ref _instrument, value)) Edited(); } }
    public DashboardPeriod Period { get => _period; set { if (SetProperty(ref _period, value)) { if (value == DashboardPeriod.Year) _anchor = Today; Edited(); NotifyPeriod(); } } }
    public bool IsCustom => Period == DashboardPeriod.Custom;
    public string StartDateText { get => _start; set { if (SetProperty(ref _start, value)) { Edited(); OnPropertyChanged(nameof(StartDate)); } } }
    public string EndDateText { get => _end; set { if (SetProperty(ref _end, value)) { Edited(); OnPropertyChanged(nameof(EndDate)); } } }
    // Calendar selection is an adapter over the editable ISO draft, not a second filter.
    // Null selection while typing must not erase incomplete text.
    public DateTime? StartDate { get => ParseDate(_start, out var date) ? date?.ToDateTime(TimeOnly.MinValue) : null; set { if (value is { } date) StartDateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); } }
    public DateTime? EndDate { get => ParseDate(_end, out var date) ? date?.ToDateTime(TimeOnly.MinValue) : null; set { if (value is { } date) EndDateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); } }
    public bool IsNavigablePeriod => Period is DashboardPeriod.Week or DashboardPeriod.Month;
    public string PreviousPeriodLabel => Period == DashboardPeriod.Week ? "Previous week" : "Previous month";
    public string NextPeriodLabel => Period == DashboardPeriod.Week ? "Next week" : "Next month";
    public bool IsCurrentYear => Period == DashboardPeriod.Year;
    public string DraftPeriodRange => IsNavigablePeriod || IsCurrentYear
        ? string.Create(CalendarDateFormat.Current, $"{PeriodBounds().Start:dd MMM yyyy} – {PeriodBounds().End:dd MMM yyyy} · New York")
        : "";
    public IRelayCommand PreviousPeriodCommand { get; }
    public IRelayCommand NextPeriodCommand { get; }
    private (DateOnly Start, DateOnly End) PeriodBounds() => Period switch
    {
        DashboardPeriod.Week => (DashboardMetricCalculator.GetWeekStartingMonday(_weekAnchor), DashboardMetricCalculator.GetWeekStartingMonday(_weekAnchor).AddDays(6)),
        DashboardPeriod.Month => (new(_monthAnchor.Year, _monthAnchor.Month, 1), new DateOnly(_monthAnchor.Year, _monthAnchor.Month, 1).AddMonths(1).AddDays(-1)),
        _ => (new(_anchor.Year, 1, 1), new(_anchor.Year, 12, 31))
    };
    private DateOnly MovedAnchor(int direction) => Period == DashboardPeriod.Week
        ? DashboardMetricCalculator.GetWeekStartingMonday(_weekAnchor).AddDays(direction * 7)
        : new DateOnly(_monthAnchor.Year, _monthAnchor.Month, 1).AddMonths(direction);
    private bool CanMovePeriod(int direction)
    {
        if (!IsNavigablePeriod) return false;
        try { var date = MovedAnchor(direction); _ = Period == DashboardPeriod.Week ? date.AddDays(7) : date.AddMonths(1); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }
    private void MovePeriod(int direction)
    {
        if (!CanMovePeriod(direction)) return;
        if (Period == DashboardPeriod.Week) _weekAnchor = MovedAnchor(direction); else _monthAnchor = MovedAnchor(direction);
        Edited(); NotifyPeriod();
    }
    private void NotifyPeriod()
    {
        foreach (string name in new[] { nameof(IsCustom), nameof(IsCurrentYear), nameof(IsNavigablePeriod), nameof(DraftPeriodRange), nameof(PreviousPeriodLabel), nameof(NextPeriodLabel) }) OnPropertyChanged(name);
        PreviousPeriodCommand.NotifyCanExecuteChanged(); NextPeriodCommand.NotifyCanExecuteChanged();
    }
    public string Currency { get => _currency; set { if (value is not null && SetProperty(ref _currency, value)) Edited(); } }
    public BreakdownGrouping Grouping { get => _grouping; set { if (SetProperty(ref _grouping, value)) Edited(); } }
    public BreakdownCalculationMode Mode
    {
        get => _mode;
        set
        {
            if (!SetProperty(ref _mode, value)) return;
            OnPropertyChanged(nameof(ModeHint));
            Edited();
        }
    }
    public string ModeHint => Mode == BreakdownCalculationMode.Gross
        ? "Gross excludes trading costs."
        : "Uses Gross when Net is unavailable.";
    public bool IsLoading
    {
        get => _loading;
        private set
        {
            if (!SetProperty(ref _loading, value)) return;
            CancelCommand.NotifyCanExecuteChanged();
            ViewTradesCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(ShowLoadingSkeleton));
        }
    }
    public bool ShowLoadingSkeleton => IsLoading && (!HasResult || _submittedRefresh);
    public bool IsStale { get => _stale; private set => SetProperty(ref _stale, value); }
    // A rejected draft temporarily takes precedence over feedback from the last request.
    private bool _filtersRejected;
    private bool FiltersRejected
    {
        get => _filtersRejected;
        set
        {
            if (_filtersRejected == value) return;
            _filtersRejected = value;
            OnPropertyChanged(nameof(ErrorMessage));
            OnPropertyChanged(nameof(StatusMessage));
            OnPropertyChanged(nameof(ShowStatus));
        }
    }
    public string StatusMessage
    {
        get => FiltersRejected ? "Filters were not applied." : _status;
        private set { if (SetProperty(ref _status, value)) OnPropertyChanged(nameof(ShowStatus)); }
    }
    public bool ShowStatus => !string.IsNullOrEmpty(StatusMessage);
    public string? ErrorMessage
    {
        get => FiltersRejected ? "Correct the filters and apply again." : _error;
        private set => SetProperty(ref _error, value);
    }
    public string? DateValidation { get => _dateError; private set => SetProperty(ref _dateError, value); }
    public string? CurrencyValidation { get => _currencyError; private set => SetProperty(ref _currencyError, value); }
    public BreakdownAnalyticsSnapshot? Result => _result;
    public Func<BreakdownTradeContext, Task>? OpenTradesAsync { get; set; }
    private bool _openingTrades;
    public IAsyncRelayCommand<BreakdownGroupPresentation> ViewTradesCommand { get; }
    private bool CanViewTrades(BreakdownGroupPresentation? row) => _active && !_disposed && !_openingTrades &&
        !ShowLoadingSkeleton && OpenTradesAsync is not null && row is not null && OwnsRow(row) && row.Source.Metrics.TradeIds.Count > 0;
    private async Task ViewTradesAsync(BreakdownGroupPresentation? row)
    {
        if (!CanViewTrades(row) || _result is not { } result || OpenTradesAsync is not { } open) return;
        var context = new BreakdownTradeContext(Guid.NewGuid(), new(result.Query, row!.Key), row.Label,
            AppliedContext, row.Metrics.Basis, new TradeIdCohort(row.Source.Metrics.TradeIds))
        {
            PeriodLabel = Range(result.Query)
        };
        _openingTrades = true;
        ViewTradesCommand.NotifyCanExecuteChanged();
        try { await open(context); }
        catch (Exception) { if (_active && !_disposed) ErrorMessage = "The contributing Trades could not be opened. Try View trades again."; }
        finally { _openingTrades = false; ViewTradesCommand.NotifyCanExecuteChanged(); }
    }
    public Task RefreshAppliedAsync() => RefreshAsync();
    public BreakdownPresentation? Presentation => _presentation;
    public IReadOnlyList<BreakdownGroupPresentation> GroupRows => _groupRows;
    public BreakdownGroupKey? SelectedGroupKey => _selectedGroupKey;
    public BreakdownGroupPresentation? SelectedGroup
    {
        get => SelectedChartRow?.Group;
        set
        {
            // ItemsSource replacement can temporarily clear native selection. Identity is owned here.
            if (value is null || !OwnsRow(value)) return;
            if (_appliedSetup is { } setup && value.Key != BreakdownGroupKey.ForSetup(setup.Id))
            {
                if (MissingTarget && !IsLoading && !IsStale && !CanRetry) StatusMessage = "";
                if (_submittedSetup?.Id == setup.Id)
                {
                    _submittedSetup = null;
                    OnPropertyChanged(nameof(RetryScope));
                }
                _appliedSetup = null;
                OnPropertyChanged(nameof(ShowTable));
                OnPropertyChanged(nameof(ShowDetails));
            }
            _selectedGroupKey = value.Key;
            OnPropertyChanged(); OnPropertyChanged(nameof(SelectedGroupKey));
            NotifySelection();
        }
    }
    public BreakdownSortColumn? SortColumn => _sortColumn;
    public bool SortDescending => _sortDescending;
    public IReadOnlyList<BreakdownChoice<BreakdownChartMetric>> ChartMetrics { get; } =
        [new(BreakdownChartMetric.Pnl, "Selected P&L"), new(BreakdownChartMetric.Trades, "Eligible Trades"), new(BreakdownChartMetric.WinRate, "Win Rate"),
         new(BreakdownChartMetric.Average, "Average trade"), new(BreakdownChartMetric.AverageR, "Avg R")];
    public BreakdownChartMetric ChartMetric
    {
        get => _chartMetric;
        set { if (Enum.IsDefined(value) && SetProperty(ref _chartMetric, value)) { RebuildChart(); OnPropertyChanged(nameof(Chart)); OnPropertyChanged(nameof(ChartHeading)); OnPropertyChanged(nameof(OfferCount)); OnPropertyChanged(nameof(MetricSortLabel)); NotifySelection(); } }
    }
    public BreakdownChartPresentation? Chart => _chart;
    public BreakdownChartRow? SelectedChartRow
    {
        get => _selectedGroupKey is { } key ? _chartRows.GetValueOrDefault(key) : null;
        set { if (value is not null && ReferenceEquals(_chartRows.GetValueOrDefault(value.Group.Key), value)) SelectedGroup = value.Group; }
    }
    public BreakdownGroupDetails? SelectedDetails => SelectedGroup is { } group && _result is { } result
        ? new(group, $"{Groupings.First(g => g.Value == result.Query.Grouping).Name} · {result.Query.Currency} · {Modes.First(m => m.Value == result.Query.Mode).Name} · {group.Metrics.Basis}") : null;
    public string SelectionPrompt => HasComparison && SelectedGroup is null ? "Select a group in the chart or table to inspect its calculated results." : "";
    private Dictionary<BreakdownGroupKey, BreakdownChartRow> _chartRows = [];
    private bool OwnsRow(BreakdownGroupPresentation row) =>
        ReferenceEquals(_chartRows.GetValueOrDefault(row.Key)?.Group, row);
    private void RebuildChart()
    {
        _chart = _presentation is null ? null : new(_groupRows, _chartMetric, _presentation.Source.Query.Currency, _presentation.Summary.Basis);
        _chartRows = _chart?.Rows.ToDictionary(r => r.Group.Key) ?? [];
    }
    private void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedChartRow)); OnPropertyChanged(nameof(SelectedDetails)); OnPropertyChanged(nameof(DisplayedDetails)); OnPropertyChanged(nameof(SelectionPrompt));
    }
    public void SortGroups(BreakdownSortColumn column)
    {
        if (_presentation is null || !Enum.IsDefined(column)) return;
        SetOrder(column, _sortColumn == column ? !_sortDescending : false);
    }
    private void SetOrder(BreakdownSortColumn? column, bool descending)
    {
        if (_presentation is null) return;
        _sortDescending = descending;
        _sortColumn = column;
        _groupRows = _presentation.Sort(column, _sortDescending);
        RebuildChart();
        NotifyTable();
    }
    private void NotifyTable()
    {
        ViewTradesCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Chart)); NotifySelection();
        foreach (string name in new[] { nameof(GroupRows), nameof(SelectedGroup), nameof(SelectedGroupKey), nameof(SortColumn), nameof(SortDescending), nameof(MetricSortLabel), nameof(SortDescription) })
            OnPropertyChanged(name);
    }
    public bool HasResult => Result is not null;
    public bool IsEmpty => Result?.Summary.EligibleTradeCount == 0;
    public bool HasUnappliedChanges => (Result?.Query ?? _submitted) is { } baseline
        ? !TryQuery(out var query, out _, out _) || query != baseline
        : _draftVersion != 0;
    public string DraftStatus => HasUnappliedChanges ? "Unapplied filters — choose Apply filters to use these values." : "Filters match the last successful result.";
    public string LookupWarning => !_account.Available || !_instrument.Available
        ? "A selected reference is unavailable. Its exact identity is retained; choose another explicitly or apply this exact scope." : "";
    public string AppliedContext => Result is null ? "No successful result yet." :
        $"Last successful result · {Range(Result.Query)} · New York closure dates · {_resultAccount} · {_resultInstrument} · {Result.Query.Currency} · {Groupings.First(g => g.Value == Result.Query.Grouping).Name} · {Modes.First(m => m.Value == Result.Query.Mode).Name}";
    // Concise presentation of the successful scope, never of unapplied controls.
    public string CompactContext => Result is null ? "" :
        $"{Range(Result.Query)} · {_resultAccount} · {_resultInstrument} · {Result.Query.Currency} · {GroupingName(Result.Query)} · {ModeName(Result.Query)} · New York closure dates";
    public string ChartHeading => Result is null ? "" :
        $"{(ChartMetric == BreakdownChartMetric.Pnl ? Presentation!.Summary.Basis + " P&L" : ChartMetric == BreakdownChartMetric.Trades ? "Closed Trades" : ChartMetrics.First(m => m.Value == ChartMetric).Name)} by {Groupings.First(g => g.Value == Result.Query.Grouping).Name.ToLowerInvariant()}";
    public string ResultStatus => Result is null ? "" : IsEmpty ? "No matching closed Trades." :
        $"{Result.Summary.EligibleTradeCount} closed Trades · {Result.Groups.Count} groups · {Result.Query.Currency} · {SourceName(Result.Summary.FinancialSources.Source)}";
    public string CoverageStatus => Result?.Summary.FinancialSources is not { } sources ? "" :
        $"{sources.EligibleTradeCount} closed · " + (sources.Mode == BreakdownCalculationMode.Gross
            ? $"{sources.GrossUsedCount} explicit Gross"
            : $"{sources.NetUsedCount} Net · {sources.GrossFallbackCount} Gross fallback") +
        $" · {sources.UnavailableCount} unavailable";
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    public IAsyncRelayCommand ApplyCommand { get; }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand ResetCommand { get; }
    public IRelayCommand CancelCommand { get; }
    private DateOnly Today => DateOnly.FromDateTime(TradingTimePolicy.ConvertUtcToTradingTime(_time.GetUtcNow()).DateTime);

    public void OnSetupCatalogChanged()
    {
        if (_result?.Query.Grouping != BreakdownGrouping.TradingSetup && _submitted?.Grouping != BreakdownGrouping.TradingSetup) return;
        OnDataCommitted();
        if (!HasResult) return;
        StatusMessage = "The Setup catalog changed. Refresh to see the current names.";
    }

    internal Task ActivateSetupAsync(Guid id, string name)
    {
        if (_disposed) return Task.CompletedTask;
        _active = _started = true;
        UpdateYear();
        var previous = _result?.Query;
        var filter = previous?.TradeFilter;
        var query = new BreakdownQuery(previous?.Currency ?? _defaultCurrency, filter?.TradingAccountId,
            filter?.InstrumentId, filter?.ClosedFromNewYork, filter?.ClosedThroughNewYork,
            previous?.Mode ?? BreakdownCalculationMode.NetPreferred, BreakdownGrouping.TradingSetup);
        // Keep any unapplied filter text. The applied context remains visible in the report.
        Grouping = BreakdownGrouping.TradingSetup;
        return LoadTask = LoadAsync(query, initializeCurrency: previous is null, target: (id, name));
    }

    public Task ActivateAsync() => ActivateAsync(null);

    public Task ActivateAsync(BreakdownQuery? breakdownScope)
    {
        if (_disposed) return Task.CompletedTask;
        _active = true;
        UpdateYear();
        if (breakdownScope is not null)
        {
            _started = true;
            var filter = breakdownScope.TradeFilter;
            SelectReferences(breakdownScope, awaitingCatalog: true);
            StartDateText = filter.ClosedFromNewYork?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
            EndDateText = filter.ClosedThroughNewYork?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
            Period = filter.ClosedFromNewYork is null ? DashboardPeriod.All : DashboardPeriod.Custom;
            Currency = breakdownScope.Currency;
            Mode = breakdownScope.Mode;
            Grouping = breakdownScope.Grouping;
            if (_result is not null && _result.Query != breakdownScope)
            {
                _result = null;
                _appliedSetup = null;
                _presentation = null;
                _groupRows = [];
                _selectedGroupKey = null;
                RebuildChart();
                NotifyResult();
            }
            return LoadTask = LoadAsync(breakdownScope);
        }
        if (_started)
        {
            if (IsLoading) return LoadTask;
            if (_catalogDirty && HasResult && !CanRetry) return RefreshAsync();
            return Task.CompletedTask;
        }
        _started = true;
        if (!TryQuery(out var query, out _, out _)) return ApplyAsync();
        return LoadTask = LoadAsync(query!, initializeCurrency: _draftVersion == 0);
    }
    public void Deactivate()
    {
        _active = false;
        if (IsLoading) { CanRetry = true; StatusMessage = "Loading stopped on leaving Breakdown. Retry to load again."; }
        InvalidateLoad();
    }
    public void Dispose() { if (_disposed) return; Deactivate(); _disposed = true; }
    public void OnDataCommitted()
    {
        if (_disposed) return;
        if (IsLoading) CanRetry = true;
        InvalidateLoad();
        FiltersRejected = false;
        IsStale = HasResult;
        StatusMessage = HasResult ? "Trade data changed. Refresh the report or apply filters." : "Trade data changed. Apply filters.";
    }
    public Task ApplyAsync()
    {
        if (!_active || _disposed) return Task.CompletedTask;
        UpdateYear();
        bool valid = TryQuery(out var query, out var dates, out var currency);
        DateValidation = dates; CurrencyValidation = currency;
        if (!valid)
        {
            if (IsLoading) CancelLoad();
            FiltersRejected = true;
            FocusRequested?.Invoke(currency is not null ? "CurrencyFilter"
                : !Enum.IsDefined(Period) ? "PeriodFilter"
                : !Enum.IsDefined(Grouping) ? "GroupingFilter"
                : !Enum.IsDefined(Mode) ? "ModeFilter"
                : !ParseDate(StartDateText, out var first) || first is null ? "FromDate" : "ThroughDate");
            return Task.CompletedTask;
        }
        return LoadTask = LoadAsync(query!);
    }
    public Task RefreshAsync() => !_active || _disposed || Result is null ? Task.CompletedTask
        : LoadTask = LoadAsync(Result.Query, target: _appliedSetup, period: _appliedPeriod, refresh: true);
    public Task RetryAsync() => !_active || _disposed || !CanRetry || _submitted is null ? Task.CompletedTask
        : LoadTask = LoadAsync(_submitted, _initializeCurrencyOnRetry, _submittedSetup, _submittedPeriod, _submittedRefresh);
    public Task ResetAsync()
    {
        if (!_active || _disposed) return Task.CompletedTask;
        _anchor = _weekAnchor = _monthAnchor = Today;
        Period = DashboardPeriod.All; SelectedAccount = Accounts[0]; SelectedInstrument = Instruments[0];
        Currency = _defaultCurrency; Grouping = BreakdownGrouping.Instrument; Mode = BreakdownCalculationMode.NetPreferred;
        StartDateText = EndDateText = "";
        return ApplyAsync();
    }
    private void Cancel()
    {
        CancelLoad();
        FocusRequested?.Invoke("RetryButton");
    }
    private void CancelLoad()
    {
        InvalidateLoad(); CanRetry = true; ErrorMessage = null;
        StatusMessage = HasResult ? "Loading cancelled. Last successful result retained." : "Loading cancelled.";
    }
    public event Action<string>? FocusRequested;
    private void InvalidateLoad()
    {
        ++_generation;
        var previous = _cancellation; _cancellation = null;
        previous?.Cancel(); // The owning async operation disposes its own source in finally.
        IsLoading = false;
    }
    private async Task LoadAsync(BreakdownQuery query, bool initializeCurrency = false, (Guid Id, string Name)? target = null, DashboardPeriod? period = null, bool refresh = false)
    {
        InvalidateLoad();
        FiltersRejected = false;
        _submittedRefresh = refresh;
        long generation = _generation;
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        if (initializeCurrency && !CanRetry) _initialCurrencyVersion = _draftVersion;
        _submittedPeriod = period ?? (target is null ? Period : _appliedPeriod);
        CanRetry = false;
        _submitted = query;
        NotifyDraft();
        _submittedSetup = target;
        _initializeCurrencyOnRetry = initializeCurrency;
        ErrorMessage = null;
        IsLoading = true;
        StatusMessage = refresh ? "Refreshing Breakdown…" :
            HasResult ? "Loading Breakdown… Last successful result remains below." : "Loading Breakdown…";
        try
        {
            // SQLite async calls and the complete calculator may execute synchronously.
            // Create/use/dispose all backend contexts inside the worker; publish on captured UI context.
            var loaded = await Task.Run(async () =>
            {
                var accounts = await _accounts.GetAllAsync(cancellation.Token);
                var instruments = await _instruments.GetAllAsync(cancellation.Token);
                var currencies = accounts.Select(a => a.Currency).Concat(instruments.Select(i => i.Currency))
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                var effective = initializeCurrency ? new BreakdownQuery(currencies.FirstOrDefault() ?? "USD",
                    query.TradeFilter.TradingAccountId, query.TradeFilter.InstrumentId,
                    query.TradeFilter.ClosedFromNewYork, query.TradeFilter.ClosedThroughNewYork, query.Mode, query.Grouping) : query;
                return (accounts, instruments, currencies, effective);
            }, cancellation.Token);
            if (!Owns(generation)) return;
            _submitted = loaded.effective;
            _initializeCurrencyOnRetry = false;
            _defaultCurrency = loaded.currencies.FirstOrDefault() ?? "USD";
            if (initializeCurrency && _draftVersion == _initialCurrencyVersion)
                Currency = loaded.effective.Currency;
            NotifyDraft();
            Accounts = Options(loaded.accounts.Select(a => new BreakdownReferenceOption(a.Id, a.Name + (a.IsActive ? "" : " · inactive"))), _account, "All accounts");
            Instruments = Options(loaded.instruments.Select(i => new BreakdownReferenceOption(i.Id, i.Symbol + (i.IsActive ? "" : " · inactive"))), _instrument, "All instruments");
            SelectedAccount = Accounts.First(a => a.Id == _account.Id);
            SelectedInstrument = Instruments.First(i => i.Id == _instrument.Id);
            Currencies = loaded.currencies.Concat(new[] { Currency }).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            // Record the exact submitted scope before invoking the reader, including on cancellation.
            // Catalogs populate the controls only; result metadata still comes from the coherent reader snapshot.
            var presentation = await Task.Run(async () =>
            {
                var snapshot = await _reader.GetAsync(loaded.effective, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                return new BreakdownPresentation(snapshot);
            }, cancellation.Token);
            if (!Owns(generation)) return;
            var result = presentation.Source;
            var rows = presentation.Sort(_sortColumn, _sortDescending);
            var chart = new BreakdownChartPresentation(rows, _chartMetric, result.Query.Currency, presentation.Summary.Basis);
            var chartRows = chart.Rows.ToDictionary(row => row.Group.Key);
            _resultAccount = OptionName(Accounts, result.Query.TradeFilter.TradingAccountId);
            _resultInstrument = OptionName(Instruments, result.Query.TradeFilter.InstrumentId);
            _appliedPeriod = _submittedPeriod;
            _catalogDirty = false;
            _result = result;
            _presentation = presentation;
            _groupRows = rows;
            // Refresh resolves the applied Setup again, even if it temporarily has no rows.
            _appliedSetup = _submittedSetup;
            if (_appliedSetup is { } setup) _selectedGroupKey = BreakdownGroupKey.ForSetup(setup.Id);
            _submittedSetup = null;
            if (_selectedGroupKey is { } key && !chartRows.ContainsKey(key)) _selectedGroupKey = null;
            _chart = chart;
            _chartRows = chartRows;
            IsStale = false;
            StatusMessage = _appliedSetup is { } requested && _selectedGroupKey is null
                ? $"No closed trades for {requested.Name} in the applied account, instrument, period and currency."
                : IsEmpty ? "No matching closed Trades." : "";
            NotifyResult();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { if (Owns(generation)) { CanRetry = true; StatusMessage = "Loading cancelled."; } }
        catch (Exception)
        {
            if (Owns(generation))
            {
                CanRetry = true;
                ErrorMessage = "Breakdown could not be loaded. Retry or change filters and apply.";
                StatusMessage = HasResult ? "Last successful result retained." : "";
            }
        }
        finally
        {
            if (Owns(generation)) { _cancellation = null; IsLoading = false; }
        }
    }
    private bool Owns(long generation) => !_disposed && _active && generation == _generation;
    private void Edited()
    {
        _draftVersion++;
        TryQuery(out _, out var dates, out var currency);
        DateValidation = dates; CurrencyValidation = currency;
        NotifyDraft();
    }
    private void NotifyResult()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        ResetDraftCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Presentation));
        NotifyTable();
        foreach (var property in new[] { nameof(Result), nameof(HasResult), nameof(IsEmpty), nameof(AppliedContext),
                     nameof(CompactContext), nameof(DraftChanges), nameof(HasData), nameof(HasComparison), nameof(HasChart), nameof(ShowTable), nameof(ShowDetails), nameof(OfferCount), nameof(ChartHeading), nameof(ResultStatus), nameof(CoverageStatus), nameof(HasUnappliedChanges), nameof(DraftStatus), nameof(LookupWarning) })
            OnPropertyChanged(property);
    }
    private bool TryQuery(out BreakdownQuery? query, out string? dateError, out string? currencyError)
    {
        query = null; dateError = currencyError = null;
        if (!Enum.IsDefined(Period)) { dateError = "Select a supported period."; return false; }
        DateOnly? start = null, end = null;
        if (Period == DashboardPeriod.Custom)
        {
            if (!ParseDate(StartDateText, out start) || !ParseDate(EndDateText, out end) || start is null || end is null)
                dateError = "Choose both From and To dates, or enter each as yyyy-MM-dd.";
        }
        else if (Period != DashboardPeriod.All)
        {
            try { (start, end) = PeriodBounds(); }
            catch (ArgumentOutOfRangeException) { dateError = "Choose a supported period ending before 9999-12-31."; }
        }
        if (start > end || end == DateOnly.MaxValue) dateError = "The end must be on or after the start and before 9999-12-31.";
        if (string.IsNullOrWhiteSpace(Currency) || Currency.Trim().Length > 8) currencyError = "Enter a historical pricing currency (1–8 characters).";
        if (dateError is not null || currencyError is not null) return false;
        try { query = new(Currency, _account.Id, _instrument.Id, start, end, Mode, Grouping); return true; }
        catch (ArgumentException) { dateError = "Select a supported period, grouping and calculation mode with valid dates."; return false; }
    }
    private static bool ParseDate(string text, out DateOnly? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
        value = date; return true;
    }
    private static IReadOnlyList<BreakdownReferenceOption> Options(IEnumerable<BreakdownReferenceOption> values, BreakdownReferenceOption selected, string all)
    {
        var options = values.GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Count() > 1 || group.Key.Equals(all, StringComparison.OrdinalIgnoreCase)
                ? group.Select(v => v with { Name = $"{v.Name} · {v.Id:D}" }) : group.AsEnumerable())
            .OrderBy(v => v.Name, StringComparer.CurrentCulture).ThenBy(v => v.Id).ToList();
        options.Insert(0, new(null, all));
        if (!options.Any(v => v.Id == selected.Id)) options.Add(selected.Available
            ? new(selected.Id, $"{selected.Name} · unavailable", false) : selected);
        return options;
    }
    private static string Range(BreakdownQuery query)
    {
        var filter = query.TradeFilter;
        if (filter.ClosedFromNewYork is null && filter.ClosedThroughNewYork is null) return "All history";
        var format = CalendarDateFormat.Current;
        var start = filter.ClosedFromNewYork?.ToString("dd MMM yyyy", format) ?? "All earlier dates";
        var end = filter.ClosedThroughNewYork?.ToString("dd MMM yyyy", format) ?? "All later dates";
        return $"{start} – {end}";
    }
    private static string SourceName(BreakdownFinancialSource source) => source switch
    { BreakdownFinancialSource.NetGross => "Net/Gross", BreakdownFinancialSource.GrossFallback => "Gross fallback", BreakdownFinancialSource.Gross => "Explicit Gross", BreakdownFinancialSource.Net => "Net", _ => "No evaluable financial values" };
}
