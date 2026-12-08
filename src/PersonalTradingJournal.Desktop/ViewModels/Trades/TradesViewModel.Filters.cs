using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Trades;

namespace PersonalTradingJournal.Desktop.ViewModels.Trades;

public sealed record TradeFilterOption(Guid? Id, string Label);

public sealed partial class TradesViewModel
{
    private static readonly TradeFilterOption AllAccounts = new(null, "All accounts");
    private static readonly TradeFilterOption AllInstruments = new(null, "All instruments");
    private TradeFilterOption _filterAccount = AllAccounts;
    private TradeFilterOption _filterInstrument = AllInstruments;
    private TradePeriodFilter _filterPeriod;
    private TradeOutcomeFilter _filterOutcome;
    private DateTime? _anchorDate;
    private long _filterVersion;
    private bool _updatingFilterOptions;

    public IReadOnlyList<TradeFilterOption> FilterAccounts { get; private set; } = [AllAccounts];
    public IReadOnlyList<TradeFilterOption> FilterInstruments { get; private set; } = [AllInstruments];
    public IReadOnlyList<TradeOutcomeFilter> Outcomes { get; } = Enum.GetValues<TradeOutcomeFilter>();
    public RelayCommand ClearFiltersCommand { get; }
    internal Task FilterLoad { get; private set; } = Task.CompletedTask;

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
        FilterAccount.Id.HasValue || FilterInstrument.Id.HasValue;
    public bool ShowListFilters => !HasBreakdownScope;

    private TradeClosurePeriod? ClosurePeriod => AnchorDate is { } anchor
        ? TradeClosurePeriod.For(FilterPeriod, DateOnly.FromDateTime(anchor)) : null;
    public string ClosureSummary => !HasClosurePeriod ? string.Empty : ClosurePeriod is { } range
        ? $"Trades closed {range.First:MMM d, yyyy}" +
          (range.First == range.Last ? "" : $" – {range.Last:MMM d, yyyy}") +
          " · Trading dates start at 18:00 New York on the preceding day."
        : "Select an anchor date to show closed Trades.";

    private static DateTime CurrentTradingDate(DateTimeOffset now)
    {
        var local = DateOnly.FromDateTime(TradingTimePolicy.ConvertUtcToTradingTime(now).Date);
        return (now >= TradingCalendarDayQuery.ForTradingDate(local).ClosedBeforeUtc ? local.AddDays(1) : local)
            .ToDateTime(TimeOnly.MinValue);
    }

    private void ClearFilters()
    {
        SetProperty(ref _filterAccount, AllAccounts, nameof(FilterAccount));
        SetProperty(ref _filterInstrument, AllInstruments, nameof(FilterInstrument));
        SetProperty(ref _filterPeriod, TradePeriodFilter.AllDates, nameof(FilterPeriod));
        SetProperty(ref _filterOutcome, TradeOutcomeFilter.All, nameof(FilterOutcome));
        SetProperty(ref _anchorDate, CurrentTradingDate(_setupFeedbackClock.GetUtcNow()), nameof(AnchorDate));
        FiltersChanged();
    }

    private void FiltersChanged(bool reload = true)
    {
        _filterVersion++;
        CurrentPage = 1;
        TotalCount = 0;
        RecentTrades = [];
        _hasTradeListLoadedSuccessfully = false;
        OnPropertyChanged(nameof(HasListFilters));
        OnPropertyChanged(nameof(HasClosurePeriod));
        OnPropertyChanged(nameof(ClosureSummary));
        OnPropertyChanged(nameof(EmptyTradeListMessage));
        if (reload && _browseActive && !HasBreakdownScope)
            FilterLoad = LoadTradeListAsync(true, CancellationToken.None);
    }

    private void RefreshFilterOptions(ManualTradeReferenceData data)
    {
        var oldAccount = FilterAccount.Id;
        var oldInstrument = FilterInstrument.Id;
        _updatingFilterOptions = true;
        try
        {
            FilterAccounts = [AllAccounts, .. data.Accounts.Select(a =>
                new TradeFilterOption(a.Id, a.IsActive ? a.Name : $"{a.Name} · inactive"))];
            FilterInstruments = [AllInstruments, .. data.Instruments.Select(i =>
                new TradeFilterOption(i.Id, i.IsActive ? i.Symbol : $"{i.Symbol} · inactive"))];
            _filterAccount = FilterAccounts.FirstOrDefault(x => x.Id == oldAccount) ?? AllAccounts;
            _filterInstrument = FilterInstruments.FirstOrDefault(x => x.Id == oldInstrument) ?? AllInstruments;
            OnPropertyChanged(nameof(FilterAccounts));
            OnPropertyChanged(nameof(FilterInstruments));
            OnPropertyChanged(nameof(FilterAccount));
            OnPropertyChanged(nameof(FilterInstrument));
        }
        finally { _updatingFilterOptions = false; }

        if (!HasBreakdownScope && (oldAccount != FilterAccount.Id || oldInstrument != FilterInstrument.Id))
            FiltersChanged(reload: false);
    }
}
