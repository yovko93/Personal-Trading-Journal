using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.ViewModels.Breakdown;

namespace PersonalTradingJournal.Desktop.ViewModels.Performance;

public enum PerformancePagePresentation { Idle, Loading, Ready }

public sealed class PerformanceViewModel : ObservableObject, IDisposable
{
    private readonly IPerformanceReader _reader;
    private readonly ITradingAccountReader _accounts;
    private readonly IInstrumentReader _instruments;
    private readonly TimeProvider _clock;
    private (CancellationTokenSource Source, PerformanceQuery Query)? _load;
    private PerformancePagePresentation _pagePresentation;
    private bool _active, _disposed, _stale, _updating;
    private string _status = "", _error = "", _validation = "";
    private string _currency = "", _start = "", _end = "";
    private bool _compare;
    private PerformancePreset _preset;
    private DateOnly _week, _month;
    private DateOnly? _restoredAsOf;
    private BreakdownReferenceOption _account = new(null, "All accounts"), _instrument = new(null, "All instruments");
    private PerformanceTarget? _episode;
    // No selection yet uses the first point. A lost selection keeps its period
    // and a null target until the user explicitly chooses another observation.
    internal sealed record ChartSelection(bool Previous, PerformanceTarget? Target);
    internal ChartSelection? CurveSelection { get; private set; }
    internal ChartSelection? DrawdownSelection { get; private set; }

    internal void RememberPoint(PerformancePlot plot, bool previous, PerformanceTarget? point)
    {
        if (ReferenceEquals(plot, Applied?.Curve)) CurveSelection = new(previous, point);
        if (ReferenceEquals(plot, Applied?.Drawdown)) DrawdownSelection = new(previous, point);
    }
    private DateOnly Today => DashboardMetricCalculator.GetNewYorkCloseDate(_clock.GetUtcNow());

    public PerformanceViewModel(IPerformanceReader reader, ITradingAccountReader accounts,
        IInstrumentReader instruments, TimeProvider clock)
    {
        _reader = reader;
        _accounts = accounts;
        _instruments = instruments;
        _clock = clock;
        Accounts = [_account];
        Instruments = [_instrument];
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        ClearFiltersCommand = new AsyncRelayCommand(ClearFiltersAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        CancelCommand = new RelayCommand(() =>
        {
            Stop();
            Status = "Load cancelled." + Retained;
        }, () => IsLoading);
        EarlierCommand = new RelayCommand(() => Move(-1), () => CanMove(-1));
        LaterCommand = new RelayCommand(() => Move(1), () => CanMove(1));
        ResetDraftCommand = new RelayCommand(ResetDraft, () => ReportReady && HasUnappliedChanges);
        SelectEpisodeCommand = new RelayCommand<PerformanceTarget>(target => SelectedEpisode = target,
            target => ReportReady && target?.Episode is not null);
        ViewTradesCommand = new AsyncRelayCommand<PerformanceTarget>(OpenAsync, CanOpen);
        OpenSetupBreakdownCommand = new AsyncRelayCommand<PerformanceTarget>(OpenSetupAsync, CanOpenSetup);
        SetDefaultFilters();
    }

    public IAsyncRelayCommand ApplyCommand { get; }
    public IAsyncRelayCommand ClearFiltersCommand { get; }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public IRelayCommand EarlierCommand { get; }
    public IRelayCommand LaterCommand { get; }
    public IRelayCommand ResetDraftCommand { get; }
    public IRelayCommand<PerformanceTarget> SelectEpisodeCommand { get; }
    public IAsyncRelayCommand<PerformanceTarget> ViewTradesCommand { get; }
    public IAsyncRelayCommand<PerformanceTarget> OpenSetupBreakdownCommand { get; }
    public Func<BreakdownQuery, Task>? OpenBreakdownAsync { get; set; }
    public Func<PerformanceTradeContext, Task>? OpenTradesAsync { get; set; }
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    public PerformancePresentation? Applied { get; private set; }
    public bool HasReport => Applied is not null;
    public bool IsLoading => _load is not null;
    public PerformancePagePresentation PagePresentation
    {
        get => _pagePresentation;
        private set => SetProperty(ref _pagePresentation, value);
    }
    public bool ReportReady => HasReport && !IsLoading;
    public bool NeedsRetry => HasReport && _stale && !IsLoading;
    public string StaleNotice => NeedsRetry
        ? "Journal data changed. This report is out of date. Opening Trades and Breakdown is disabled until the applied period reloads."
        : "";
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Error { get => _error; private set => SetProperty(ref _error, value); }
    public string Validation { get => _validation; private set => SetProperty(ref _validation, value); }
    private string Retained => HasReport ? " Showing the last successful report." : "";
    public IReadOnlyList<BreakdownReferenceOption> Accounts { get; private set; }
    public IReadOnlyList<BreakdownReferenceOption> Instruments { get; private set; }
    public string CurrencyHelp => "Choose a currency or enter another historical code. No FX conversion.";
    public IReadOnlyList<string> Currencies { get; private set; } = ["USD"];
    public BreakdownReferenceOption Account
    {
        get => _account;
        set { if (!_updating && value is not null && SetProperty(ref _account, value)) DraftChanged(); }
    }
    public BreakdownReferenceOption Instrument
    {
        get => _instrument;
        set { if (!_updating && value is not null && SetProperty(ref _instrument, value)) DraftChanged(); }
    }
    public string Currency { get => _currency; set { if (SetProperty(ref _currency, value)) DraftChanged(); } }
    public bool Compare { get => _compare; set { if (SetProperty(ref _compare, value)) DraftChanged(); } }
    public IReadOnlyList<BreakdownChoice<PerformancePreset>> Presets { get; } =
    [
        new(PerformancePreset.MonthToDate, "This month to date"),
        new(PerformancePreset.WeekToDate, "This week to date"),
        new(PerformancePreset.Month, "Calendar month"),
        new(PerformancePreset.Week, "Calendar week"),
        new(PerformancePreset.Last30Days, "Last 30 days"),
        new(PerformancePreset.Custom, "Custom dates")
    ];

    public PerformancePreset Preset
    {
        get => _preset;
        set { if (SetProperty(ref _preset, value)) DraftChanged(); }
    }
    public bool IsCustom => Preset == PerformancePreset.Custom;
    public bool CanNavigate => Preset is PerformancePreset.Month or PerformancePreset.Week;
    public string DraftDates
    {
        get
        {
            if (!TryDraft(out var query, out _) || query == Applied?.Report.Query) return "";
            return $"Draft · {PerformancePresentation.Range(query!.Current)}" +
                (query.Previous is { } p ? $"    Previous · {PerformancePresentation.Range(p)}" : "    Comparison off");
        }
    }

    private void SetDefaultFilters()
    {
        var today = Today;
        _restoredAsOf = null;
        _week = DashboardMetricCalculator.GetWeekStartingMonday(today);
        _month = new(today.Year, today.Month, 1);
        Account = Accounts.Single(a => a.Id is null);
        Instrument = Instruments.Single(i => i.Id is null);
        Preset = PerformancePreset.MonthToDate;
        StartText = Iso(_month);
        EndText = Iso(today);
        Compare = true;
        Currency = "USD";
    }

    private Task ClearFiltersAsync()
    {
        if (_disposed || !_active) return Task.CompletedTask;
        SetDefaultFilters();
        return ApplyAsync();
    }

    private void ResetDraft()
    {
        if (!ReportReady || Applied is null) return;
        var q = Applied.Report.Query;
        Account = Accounts.Single(a => a.Id == q.Current.TradingAccountId);
        Instrument = Instruments.Single(i => i.Id == q.Current.InstrumentId);
        Currency = q.Currency;
        Compare = q.Previous is not null;
        Preset = q.Preset;
        if (Preset == PerformancePreset.Week) _week = q.Anchor;
        if (Preset == PerformancePreset.Month) _month = q.Anchor;
        StartText = Iso(q.Current.ClosedFromNewYork!.Value);
        EndText = Iso(q.Current.ClosedThroughNewYork!.Value);
        // A report may have been left open across the 18:00 New York rollover.
        _restoredAsOf = !IsCustom && !CanNavigate && q.Anchor != Today ? q.Anchor : null;
        DraftChanged(keepResetDate: true);
    }
    public string StartText
    {
        get => _start;
        set { if (SetProperty(ref _start, value)) { OnPropertyChanged(nameof(StartDate)); DraftChanged(); } }
    }
    public string EndText
    {
        get => _end;
        set { if (SetProperty(ref _end, value)) { OnPropertyChanged(nameof(EndDate)); DraftChanged(); } }
    }
    public DateTime? StartDate
    {
        get => Parse(StartText)?.ToDateTime(TimeOnly.MinValue);
        set { if (value is { } date) StartText = Iso(DateOnly.FromDateTime(date)); }
    }
    public DateTime? EndDate
    {
        get => Parse(EndText)?.ToDateTime(TimeOnly.MinValue);
        set { if (value is { } date) EndText = Iso(DateOnly.FromDateTime(date)); }
    }
    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly? Parse(string text) => DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private DateOnly Shift(int n) => Preset == PerformancePreset.Month ? _month.AddMonths(n) : _week.AddDays(n * 7);
    private bool CanMove(int n)
    {
        if (!CanNavigate) return false;
        try { _ = new PerformanceQuery("USD", Preset, Shift(n), compare: Compare); return true; }
        catch (ArgumentException) { return false; }
    }
    private void Move(int n)
    {
        if (!CanMove(n)) return;
        if (Preset == PerformancePreset.Month) _month = Shift(n);
        else _week = Shift(n);
        DraftChanged();
    }

    public bool HasUnappliedChanges => !TryDraft(out var query, out _) || query != Applied?.Report.Query;
    private void DraftChanged(bool keepResetDate = false)
    {
        // A reset is an exact copy of the applied report. Once edited, the preview
        // must resolve relative presets against the same trading date as Apply.
        if (!keepResetDate) _restoredAsOf = null;
        TryDraft(out _, out var error);
        Validation = error;
        OnPropertyChanged(nameof(IsCustom));
        OnPropertyChanged(nameof(CanNavigate));
        OnPropertyChanged(nameof(DraftDates));
        OnPropertyChanged(nameof(HasUnappliedChanges));
        ResetDraftCommand.NotifyCanExecuteChanged();
        EarlierCommand.NotifyCanExecuteChanged();
        LaterCommand.NotifyCanExecuteChanged();
    }

    private bool TryDraft(out PerformanceQuery? query, out string error)
    {
        query = null;
        error = "";
        var from = Parse(StartText);
        var through = Parse(EndText);
        if (IsCustom && (from is null || through is null))
            error = "Enter both trading dates as yyyy-MM-dd.";
        else if (IsCustom && from > through) error = "From must be on or before To.";
        else if (string.IsNullOrWhiteSpace(Currency) || Currency.Trim().Length > 8)
            error = "Enter one historical pricing currency (1–8 characters).";
        if (error.Length != 0) return false;
        DateOnly anchor = Preset switch
        {
            PerformancePreset.Week => _week,
            PerformancePreset.Month => _month,
            PerformancePreset.Custom => from!.Value,
            _ => _restoredAsOf ?? Today
        };
        try
        {
            query = new(Currency, Preset, anchor, through, Compare, Account.Id, Instrument.Id);
            return true;
        }
        catch (ArgumentException)
        {
            error = "Choose dates with valid trading day boundaries for both periods.";
            return false;
        }
    }

    public Task ActivateAsync()
    {
        if (_disposed) return Task.CompletedTask;
        _active = true;
        DraftChanged(keepResetDate: true);
        return RefreshAsync(presentPage: !HasReport);
    }

    public void OnDataCommitted()
    {
        if (_disposed) return;
        _stale = true;
        if (!_active) return;
        if (_load is { } pending)
            LoadTask = LoadAsync(pending.Query, PagePresentation == PerformancePagePresentation.Loading);
        else _ = RefreshAsync(presentPage: !HasReport);
    }

    public void Deactivate()
    {
        _active = false;
        Stop();
        Status = "";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Deactivate();
        OpenTradesAsync = null;
        OpenBreakdownAsync = null;
    }

    public Task ApplyAsync()
    {
        if (_disposed || !_active) return Task.CompletedTask;
        if (_restoredAsOf.HasValue) DraftChanged();
        if (TryDraft(out var query, out var error)) return LoadTask = LoadAsync(query!, presentPage: !HasReport);
        Stop();
        Validation = error;
        Status = Retained.Trim();
        return Task.CompletedTask;
    }

    public Task RefreshAsync() => RefreshAsync(presentPage: true);

    private Task RefreshAsync(bool presentPage) => !_active || _disposed ? Task.CompletedTask
        : Applied is { } applied ? LoadTask = LoadAsync(applied.Report.Query, presentPage) : ApplyAsync();

    private void Stop(bool replacing = false)
    {
        var old = _load?.Source;
        _load = null;
        old?.Cancel();
        if (!replacing)
        {
            PagePresentation = PerformancePagePresentation.Idle;
            NotifyBusy();
        }
    }

    private void NotifyBusy()
    {
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(ReportReady));
        OnPropertyChanged(nameof(NeedsRetry));
        OnPropertyChanged(nameof(StaleNotice));
        ResetDraftCommand.NotifyCanExecuteChanged();
        SelectEpisodeCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        ViewTradesCommand.NotifyCanExecuteChanged();
        OpenSetupBreakdownCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadAsync(PerformanceQuery query, bool presentPage)
    {
        Stop(replacing: true);
        using var owner = new CancellationTokenSource();
        _load = (owner, query);
        var token = owner.Token;
        Error = "";
        PagePresentation = presentPage ? PerformancePagePresentation.Loading : PerformancePagePresentation.Idle;
        Status = "Loading Performance…" + (presentPage ? "" : Retained);
        NotifyBusy();
        try
        {
            var result = await Task.Run(async () =>
            {
                var accounts = await _accounts.GetAllAsync(token);
                token.ThrowIfCancellationRequested();
                var instruments = await _instruments.GetAllAsync(token);
                token.ThrowIfCancellationRequested();
                var report = await _reader.GetAsync(query, token);
                token.ThrowIfCancellationRequested();
                if (report.Query != query) throw new InvalidOperationException("Unexpected report scope.");
                string account = query.Current.TradingAccountId is { } a
                    ? accounts.FirstOrDefault(x => x.Id == a)?.Name ?? $"Unavailable account ({a})" : "All accounts";
                string instrument = query.Current.InstrumentId is { } i
                    ? instruments.FirstOrDefault(x => x.Id == i)?.Symbol ?? $"Unavailable instrument ({i})" : "All instruments";
                return (View: new PerformancePresentation(report, account, instrument, token), accounts, instruments);
            }, token);
            if (_load?.Source != owner || !_active) return;
            PublishOptions(result.accounts, result.instruments, query);
            bool sameScope = Applied?.Report.Query == query;
            if (!sameScope)
            {
                CurveSelection = DrawdownSelection = null;
                ReturnFocus = null;
            }
            var prior = sameScope ? _episode : null;
            // Clear the old selection while its items still exist. Otherwise WPF can
            // retain SelectedItem but leave the closed ComboBox blank after Back.
            if (_episode is not null)
            {
                _episode = null;
                OnPropertyChanged(nameof(SelectedEpisode));
            }
            Applied = result.View;
            int episodeIndex = sameScope ? prior?.FindIndex(Applied.Episodes, static e => e) ?? -1 : 0;
            _episode = episodeIndex >= 0 && episodeIndex < Applied.Episodes.Count ? Applied.Episodes[episodeIndex] : null;
            _stale = false;
            OnPropertyChanged(nameof(Applied));
            OnPropertyChanged(nameof(HasReport));
            OnPropertyChanged(nameof(SelectedEpisode));
            OnPropertyChanged(nameof(HasUnappliedChanges));
            OnPropertyChanged(nameof(DraftDates));
            Status = Applied.HasCurrent && prior is not null && _episode is null ? "The selected episode changed. Review the refreshed results."
                : "";
            if (presentPage && _load?.Source == owner) PagePresentation = PerformancePagePresentation.Ready;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (_load?.Source != owner || !_active) return;
            Status = "";
            Error = "Could not load Performance. Check the journal and try again." + Retained;
        }
        finally
        {
            if (_load?.Source == owner)
            {
                _load = null;
                if (PagePresentation == PerformancePagePresentation.Loading)
                    PagePresentation = PerformancePagePresentation.Idle;
                NotifyBusy();
            }
        }
    }

    private void PublishOptions(IReadOnlyList<AccountListItem> accounts, IReadOnlyList<InstrumentListItem> instruments,
        PerformanceQuery query)
    {
        _updating = true;
        try
        {
            Accounts = Options(accounts.Select(a => new BreakdownReferenceOption(a.Id, a.Name + (a.IsActive ? "" : " · inactive"))),
                Account, "All accounts", query.Current.TradingAccountId);
            Instruments = Options(instruments.Select(i => new BreakdownReferenceOption(i.Id, i.Symbol + (i.IsActive ? "" : " · inactive"))),
                Instrument, "All instruments", query.Current.InstrumentId);
            _account = Accounts.Single(x => x.Id == Account.Id);
            _instrument = Instruments.Single(x => x.Id == Instrument.Id);
            Currencies = accounts.Select(a => a.Currency).Concat(instruments.Select(i => i.Currency))
                .Append(query.Currency).Distinct().Order().ToArray();
            OnPropertyChanged(nameof(Currencies));
            foreach (var name in new[] { nameof(Accounts), nameof(Instruments), nameof(Account), nameof(Instrument) })
                OnPropertyChanged(name);
        }
        finally { _updating = false; }
    }

    private static List<BreakdownReferenceOption> Options(IEnumerable<BreakdownReferenceOption> items,
        BreakdownReferenceOption selected, string all, Guid? appliedId)
    {
        var values = items.OrderBy(i => i.Name).ThenBy(i => i.Id).ToList();
        values.Insert(0, new(null, all));
        if (values.All(x => x.Id != selected.Id))
            values.Add(selected.Available ? new(selected.Id, selected.Name + " · unavailable", false) : selected);
        if (appliedId.HasValue && values.All(x => x.Id != appliedId))
            values.Add(new(appliedId, $"Unavailable ({appliedId})", false));
        return values;
    }

    public PerformanceTarget? SelectedEpisode
    {
        get => _episode;
        set
        {
            if (value is { Index: >= 0 } && Applied is { } view && value.Index < view.Episodes.Count &&
                ReferenceEquals(view.Episodes[value.Index], value) &&
                SetProperty(ref _episode, value)) ViewTradesCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanOpen(PerformanceTarget? target) =>
        _active && !_stale && !IsLoading && Applied is { } view && target is { Cohort.TradeIds.Count: > 0 } &&
        (ReferenceEquals(target, view.Current) || ReferenceEquals(target, view.Previous) || ReferenceEquals(target, _episode)
         || IsAppliedPoint(view, target));

    // Ordinals are a lookup hint only. Reject targets from a replaced snapshot even at the same index.
    private static bool IsAppliedPoint(PerformancePresentation view, PerformanceTarget target)
    {
        var points = target.Close.HasValue ? view.Drawdown.Current
            : target.Previous ? view.Curve.Previous : view.Curve.Current;
        return target.Index >= 0 && target.Index < points.Count && ReferenceEquals(points[target.Index].Target, target);
    }

    internal string? ReturnFocus { get; private set; }

    private bool CanOpenSetup(PerformanceTarget? target) =>
        OpenBreakdownAsync is not null && CanOpen(target) && Applied is { } view &&
        (ReferenceEquals(target, view.Current) || ReferenceEquals(target, view.Previous));

    private async Task OpenSetupAsync(PerformanceTarget? target)
    {
        if (!CanOpenSetup(target) || OpenBreakdownAsync is not { } open) return;
        var view = Applied!;
        try
        {
            await open(view.Report.SetupBreakdown(target!.Previous));
        }
        catch (Exception)
        {
            if (_active && ReferenceEquals(Applied, view)) Error = "Could not open Breakdown. Try again.";
        }
    }

    private Task OpenAsync(PerformanceTarget? target)
    {
        if (!CanOpen(target) || OpenTradesAsync is null) return Task.CompletedTask;
        var view = Applied!;
        ReturnFocus = ReferenceEquals(target, view.Current) ? "current"
            : ReferenceEquals(target, view.Previous) ? "previous"
            : ReferenceEquals(target, _episode) ? "episode"
            : target!.Close.HasValue ? "drawdown" : "curve";
        if (ReturnFocus == "drawdown") RememberPoint(view.Drawdown, false, target);
        if (ReturnFocus == "curve") RememberPoint(view.Curve, target!.Previous, target);
        var period = target!.Previous ? view.Report.Previous! : view.Report.Current;
        return OpenTradesAsync(new(Guid.NewGuid(), target.Cohort, target.Previous ? view.PreviousScope : view.Scope,
            PerformancePresentation.CoverageFor(period), target.Label));
    }
}
