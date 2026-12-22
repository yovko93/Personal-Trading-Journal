using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.ViewModels.Trades;

public sealed record TradeFilterOption(Guid? Id, string Label);

public sealed record MistakeFilterOption(TradeMistakeFilter? Filter, string Label);

public sealed partial class TradesViewModel
{
    private static readonly MistakeFilterOption AllMistakes = new(null, "All trades");
    private static readonly MistakeFilterOption WithMistakes = new(new(true), "With mistakes");
    private static readonly MistakeFilterOption NoMistakes = new(new(false), "No mistakes");
    private MistakeFilterOption _filterMistake = AllMistakes;
    private TradeDirection? _filterDirection;
    private TradeStatus? _filterStatus;
    private static readonly TradeFilterOption AllAccounts = new(null, "All accounts");
    private static readonly TradeFilterOption AllInstruments = new(null, "All instruments");
    private static readonly TradeFilterOption AllSetups = new(null, "All setups");
    private static readonly TradeFilterOption NoSetup = new(null, "No setup assigned");
    private TradeFilterOption _filterSetup = AllSetups;
    private TradeFilterOption _filterAccount = AllAccounts;
    private TradeFilterOption _filterInstrument = AllInstruments;
    private TradePeriodFilter _filterPeriod;
    private TradeOutcomeFilter _filterOutcome;
    private DateTime? _anchorDate;
    private long _filterVersion;
    private bool _updatingFilterOptions;

    public IReadOnlyList<TradeFilterOption> FilterAccounts { get; private set; } = [AllAccounts];
    public IReadOnlyList<TradeFilterOption> FilterInstruments { get; private set; } = [AllInstruments];
    public IReadOnlyList<TradeFilterOption> FilterSetups { get; private set; } = [AllSetups, NoSetup];
    public IReadOnlyList<TradeOutcomeFilter> Outcomes { get; } = Enum.GetValues<TradeOutcomeFilter>();
    public RelayCommand ClearFiltersCommand { get; }
    internal Task FilterLoad { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<MistakeFilterOption> FilterMistakes { get; private set; } = [AllMistakes, WithMistakes, NoMistakes];

    public MistakeFilterOption FilterMistake
    {
        get => _filterMistake;
        set { if (!_updatingFilterOptions && value != null && SetProperty(ref _filterMistake, value)) FiltersChanged(); }
    }

    public TradeDirection? FilterDirection
    {
        get => _filterDirection;
        set { if (SetProperty(ref _filterDirection, value)) FiltersChanged(); }
    }

    public bool CanFilterClosedTrades => FilterStatus != TradeStatus.Open;

    public TradeStatus? FilterStatus
    {
        get => _filterStatus;
        set
        {
            if (!SetProperty(ref _filterStatus, value)) return;
            if (value == TradeStatus.Open)
            {
                SetProperty(ref _filterPeriod, TradePeriodFilter.AllDates, nameof(FilterPeriod));
                SetProperty(ref _filterOutcome, TradeOutcomeFilter.All, nameof(FilterOutcome));
            }
            OnPropertyChanged(nameof(CanFilterClosedTrades));
            FiltersChanged();
        }
    }

    private void RefreshMistakeFilters()
    {
        var old = FilterMistake.Filter;
        _updatingFilterOptions = true;
        try
        {
            FilterMistakes = [AllMistakes, WithMistakes, NoMistakes, .. _allTradingMistakes.Select(m =>
                new MistakeFilterOption(new(true, m.Id), m.DisplayName))];
            _filterMistake = FilterMistakes.FirstOrDefault(m => m.Filter == old) ?? AllMistakes;
            OnPropertyChanged(nameof(FilterMistakes));
            OnPropertyChanged(nameof(FilterMistake));
        }
        finally { _updatingFilterOptions = false; }
        if (!HasAnalyticsScope && old != FilterMistake.Filter) FiltersChanged(reload: false);
    }

    public TradeFilterOption FilterAccount
    {
        get => _filterAccount;
        set { if (!_updatingFilterOptions && value != null && SetProperty(ref _filterAccount, value)) FiltersChanged(); }
    }

    public TradeFilterOption FilterInstrument
    {
        get => _filterInstrument;
        set { if (!_updatingFilterOptions && value != null && SetProperty(ref _filterInstrument, value)) FiltersChanged(); }
    }

    public TradeFilterOption FilterSetup
    {
        get => _filterSetup;
        set { if (!_updatingFilterOptions && value != null && SetProperty(ref _filterSetup, value)) FiltersChanged(); }
    }

    private TradeSetupFilter? SelectedSetupFilter => FilterSetup == AllSetups ? null : new(FilterSetup.Id);

    public TradePeriodFilter FilterPeriod
    {
        get => _filterPeriod;
        set { if (SetProperty(ref _filterPeriod, value)) FiltersChanged(); }
    }

    public TradeOutcomeFilter FilterOutcome
    {
        get => _filterOutcome;
        set { if (SetProperty(ref _filterOutcome, value)) FiltersChanged(); }
    }

    public DateTime? AnchorDate
    {
        get => _anchorDate;
        set { if (SetProperty(ref _anchorDate, value?.Date) && HasClosurePeriod) FiltersChanged(); }
    }

    public bool HasClosurePeriod => FilterPeriod != TradePeriodFilter.AllDates;
    public bool HasListFilters => HasClosurePeriod || FilterOutcome != TradeOutcomeFilter.All ||
        FilterDirection.HasValue || FilterStatus.HasValue || FilterMistake.Filter != null ||
        FilterAccount.Id.HasValue || FilterInstrument.Id.HasValue || FilterSetup != AllSetups;
    public bool ShowListFilters => !HasAnalyticsScope;

    private TradeClosurePeriod? ClosurePeriod => AnchorDate is { } anchor
        ? TradeClosurePeriod.For(FilterPeriod, DateOnly.FromDateTime(anchor)) : null;
    public string ClosureSummary => !HasClosurePeriod ? string.Empty : ClosurePeriod is { } range
        ? $"Trades closed {range.First:MMM d, yyyy}" +
          (range.First == range.Last ? "" : $" – {range.Last:MMM d, yyyy}") +
          " · Trading dates start at 18:00 New York on the preceding day."
        : string.Empty;

    private static DateTime CurrentTradingDate(DateTimeOffset now)
    {
        var local = DateOnly.FromDateTime(TradingTimePolicy.ConvertUtcToTradingTime(now).Date);
        return (now >= TradingCalendarDayQuery.ForTradingDate(local).ClosedBeforeUtc ? local.AddDays(1) : local)
            .ToDateTime(TimeOnly.MinValue);
    }

    private void ClearFilters()
    {
        SetProperty(ref _filterDirection, null, nameof(FilterDirection));
        SetProperty(ref _filterStatus, null, nameof(FilterStatus));
        OnPropertyChanged(nameof(CanFilterClosedTrades));
        SetProperty(ref _filterMistake, AllMistakes, nameof(FilterMistake));
        SetProperty(ref _filterSetup, AllSetups, nameof(FilterSetup));
        SetProperty(ref _filterAccount, AllAccounts, nameof(FilterAccount));
        SetProperty(ref _filterInstrument, AllInstruments, nameof(FilterInstrument));
        SetProperty(ref _filterPeriod, TradePeriodFilter.AllDates, nameof(FilterPeriod));
        SetProperty(ref _filterOutcome, TradeOutcomeFilter.All, nameof(FilterOutcome));
        SetProperty(ref _anchorDate, CurrentTradingDate(_setupFeedbackClock.GetUtcNow()), nameof(AnchorDate));
        FiltersChanged();
    }

    private void InvalidateFilteredPage()
    {
        _filterVersion++;
        _hasTradeListLoadedSuccessfully = false;
        TotalCount = 0;
        RecentTrades = [];
    }

    private void FiltersChanged(bool reload = true)
    {
        CurrentPage = 1;
        InvalidateFilteredPage();
        OnPropertyChanged(nameof(HasListFilters));
        OnPropertyChanged(nameof(HasClosurePeriod));
        OnPropertyChanged(nameof(ClosureSummary));
        OnPropertyChanged(nameof(EmptyTradeListMessage));
        if (reload && _browseActive && !HasAnalyticsScope)
            FilterLoad = LoadTradeListAsync(true, CancellationToken.None);
    }

    private void RefreshFilterOptions(ManualTradeReferenceData data, IReadOnlyList<TradingSetupListItem> setups)
    {
        var oldSetup = FilterSetup;
        var oldAccount = FilterAccount.Id;
        var oldInstrument = FilterInstrument.Id;
        _updatingFilterOptions = true;
        try
        {
            FilterAccounts = [AllAccounts, .. data.Accounts.Select(a =>
                new TradeFilterOption(a.Id, a.IsActive ? a.Name : $"{a.Name} · inactive"))];
            FilterInstruments = [AllInstruments, .. data.Instruments.Select(i =>
                new TradeFilterOption(i.Id, i.IsActive ? i.Symbol : $"{i.Symbol} · inactive"))];
            FilterSetups = [AllSetups, NoSetup, .. setups.Select(s => new TradeFilterOption(s.Id, s.DisplayName))];
            _filterSetup = oldSetup.Id is { } setupId
                ? FilterSetups.FirstOrDefault(x => x.Id == setupId) ?? AllSetups
                : oldSetup;
            OnPropertyChanged(nameof(FilterSetups));
            OnPropertyChanged(nameof(FilterSetup));
            _filterAccount = FilterAccounts.FirstOrDefault(x => x.Id == oldAccount) ?? AllAccounts;
            _filterInstrument = FilterInstruments.FirstOrDefault(x => x.Id == oldInstrument) ?? AllInstruments;
            OnPropertyChanged(nameof(FilterAccounts));
            OnPropertyChanged(nameof(FilterInstruments));
            OnPropertyChanged(nameof(FilterAccount));
            OnPropertyChanged(nameof(FilterInstrument));
        }
        finally { _updatingFilterOptions = false; }

        if (!HasAnalyticsScope && (oldAccount != FilterAccount.Id || oldInstrument != FilterInstrument.Id || oldSetup.Id != FilterSetup.Id))
            FiltersChanged(reload: false);
    }
}
