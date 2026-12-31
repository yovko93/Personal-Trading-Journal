using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.ViewModels.Breakdown;

public sealed partial class BreakdownViewModel
{
    private bool _canRetry, _catalogDirty;
    private long _initialCurrencyVersion;
    private DashboardPeriod _submittedPeriod, _appliedPeriod;
    public IAsyncRelayCommand RetryCommand { get; }
    public IRelayCommand ResetDraftCommand { get; }
    public IRelayCommand SortMetricCommand { get; }
    public IRelayCommand NaturalOrderCommand { get; }
    public IRelayCommand ShowTradesCommand { get; }
    public bool HasData => HasResult && !IsEmpty;
    public bool HasComparison => GroupRows.Count > 1;
    public bool HasChart => HasComparison || (HasData && Result?.Query.Grouping == BreakdownGrouping.Instrument);
    private bool MissingTarget => _appliedSetup.HasValue && _selectedGroupKey is null;
    public bool ShowTable => HasComparison || (HasData && MissingTarget);
    public bool ShowDetails => HasData && (!MissingTarget || HasComparison);
    public bool OfferCount => HasChart && ChartMetric == BreakdownChartMetric.Pnl &&
        Result?.Summary.Selected.Total is null;
    public BreakdownGroupDetails? DisplayedDetails => SelectedDetails ??
        (GroupRows.Count == 1 && !MissingTarget ? new(GroupRows[0], CompactContext) : null);

    private BreakdownSortColumn MetricColumn => ChartMetric switch
    {
        BreakdownChartMetric.Trades => BreakdownSortColumn.Trades,
        BreakdownChartMetric.WinRate => BreakdownSortColumn.WinRate,
        BreakdownChartMetric.Average => BreakdownSortColumn.Average,
        BreakdownChartMetric.AverageR => BreakdownSortColumn.AverageR,
        _ => BreakdownSortColumn.Pnl
    };

    public string MetricSortLabel => SortColumn != MetricColumn ? "Sort by metric"
        : SortDescending ? "Sorted ↓" : "Sorted ↑";
    public string SortDescription => SortColumn is null ? "Natural order"
        : $"{SortColumn} {(SortDescending ? "descending" : "ascending")}";

    public bool CanRetry
    {
        get => _canRetry;
        private set
        {
            if (!SetProperty(ref _canRetry, value)) return;
            RetryCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(RetryScope));
        }
    }

    private string GroupingName(BreakdownQuery query) => Groupings.First(g => g.Value == query.Grouping).Name;
    private string ModeName(BreakdownQuery query) => Modes.First(m => m.Value == query.Mode).Name;
    private static string OptionName(IReadOnlyList<BreakdownReferenceOption> options, Guid? id) =>
        options.FirstOrDefault(option => option.Id == id)?.Name ?? $"Unavailable · {id:D}";

    public string RetryScope => !CanRetry || _submitted is not { } query ? "" :
        $"{Range(query)} · Trading dates · {OptionName(Accounts, query.TradeFilter.TradingAccountId)} · " +
        $"{OptionName(Instruments, query.TradeFilter.InstrumentId)} · " +
        $"{(_initializeCurrencyOnRetry ? "Initial currency" : query.Currency)} · {GroupingName(query)} · {ModeName(query)}" +
        (_submittedSetup is { } target ? $" · {target.Name} · {target.Id:D}" : "");

    public string DraftChanges
    {
        get
        {
            if (Result is not { Query: var applied }) return "Choose Apply to use the edited filters.";
            var changes = new List<string>();
            var filter = applied.TradeFilter;
            if (Grouping != applied.Grouping)
                changes.Add($"{GroupingName(applied)} → {Groupings.FirstOrDefault(g => g.Value == Grouping)?.Name}");
            if (SelectedAccount.Id != filter.TradingAccountId) changes.Add($"{_resultAccount} → {SelectedAccount.Name}");
            if (SelectedInstrument.Id != filter.InstrumentId) changes.Add($"{_resultInstrument} → {SelectedInstrument.Name}");
            if (!Currency.Trim().Equals(applied.Currency, StringComparison.OrdinalIgnoreCase))
                changes.Add($"{applied.Currency} → {(string.IsNullOrWhiteSpace(Currency) ? "missing currency" : Currency.Trim())}");
            if (Mode != applied.Mode) changes.Add($"{ModeName(applied)} → {Modes.FirstOrDefault(m => m.Value == Mode)?.Name}");
            if (IsCustom)
            {
                if (!ParseDate(StartDateText, out var from) || !ParseDate(EndDateText, out var to) ||
                    from != filter.ClosedFromNewYork || to != filter.ClosedThroughNewYork || from is null || to is null)
                    changes.Add($"{Range(applied)} → {StartDateText} – {EndDateText}");
            }
            else if (Period == DashboardPeriod.All)
            {
                if (filter.ClosedFromNewYork.HasValue || filter.ClosedThroughNewYork.HasValue)
                    changes.Add($"{Range(applied)} → All history");
            }
            else if (IsNavigablePeriod || IsCurrentYear)
            {
                var (start, end) = PeriodBounds();
                if (start != filter.ClosedFromNewYork || end != filter.ClosedThroughNewYork)
                    changes.Add($"{Range(applied)} → {DraftPeriodRange}");
            }
            return string.Join(" · ", changes);
        }
    }

    private void NotifyDraft()
    {
        OnPropertyChanged(nameof(HasUnappliedChanges));
        OnPropertyChanged(nameof(DraftChanges));
        OnPropertyChanged(nameof(DraftStatus));
        OnPropertyChanged(nameof(LookupWarning));
    }

    private void UpdateYear()
    {
        if (!IsCurrentYear) return;
        _anchor = Today;
        NotifyPeriod();
        NotifyDraft();
    }

    internal void OnReferenceCatalogChanged()
    {
        if (_disposed) return;
        _catalogDirty = true;
        OnDataCommitted();
        StatusMessage = "Account or instrument catalog changed. Refresh to see current names.";
    }

    private void ResetDraft()
    {
        if (Result is not { Query: var query }) return;
        var filter = query.TradeFilter;
        SelectReferences(query, awaitingCatalog: false);
        Mode = query.Mode;
        Currency = query.Currency;
        Grouping = query.Grouping;
        StartDateText = filter.ClosedFromNewYork?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        EndDateText = filter.ClosedThroughNewYork?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        if (filter.ClosedFromNewYork is { } start)
        {
            if (_appliedPeriod == DashboardPeriod.Week) _weekAnchor = start;
            if (_appliedPeriod == DashboardPeriod.Month) _monthAnchor = start;
            Period = _appliedPeriod == DashboardPeriod.Year && start.Year != Today.Year
                ? DashboardPeriod.Custom : _appliedPeriod;
        }
        else Period = DashboardPeriod.All;
        FiltersRejected = false;
        if (!CanRetry && !IsLoading) ErrorMessage = null;
        Edited();
        NotifyPeriod();
    }

    private void SelectReferences(BreakdownQuery query, bool awaitingCatalog)
    {
        // WPF ignores SelectedItem if the option is not yet in ItemsSource.
        var filter = query.TradeFilter;
        Accounts = Include(Accounts, filter.TradingAccountId, "Account");
        Instruments = Include(Instruments, filter.InstrumentId, "Instrument");
        SelectedAccount = Accounts.First(option => option.Id == filter.TradingAccountId);
        SelectedInstrument = Instruments.First(option => option.Id == filter.InstrumentId);

        IReadOnlyList<BreakdownReferenceOption> Include(IReadOnlyList<BreakdownReferenceOption> options, Guid? id, string label)
        {
            if (options.Any(option => option.Id == id)) return options;
            return [.. options, new(id, awaitingCatalog ? $"{label} {id:D}" : $"Unavailable · {id:D}", awaitingCatalog)];
        }
    }
}
