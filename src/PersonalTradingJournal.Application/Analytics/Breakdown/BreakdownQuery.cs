using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Analytics.Breakdown;

/// <summary>Breakdown policy only. Gross fallback is not stored or described as actual/estimated Net.</summary>
public enum BreakdownCalculationMode { Gross = 1, NetPreferred = 2 }

/// <summary>
/// Filters one complete population of fully closed Trades with a non-null closure instant.
/// Period membership uses trading dates at closure; entry-time grouping never changes it.
/// Missing P&amp;L/costs do not remove a Trade from the population or its coverage denominator.
/// </summary>
public sealed record BreakdownQuery
{
    public BreakdownQuery(
        string currency,
        Guid? tradingAccountId = null,
        Guid? instrumentId = null,
        DateOnly? closedFromNewYork = null,
        DateOnly? closedThroughNewYork = null,
        BreakdownCalculationMode mode = BreakdownCalculationMode.NetPreferred,
        BreakdownGrouping grouping = BreakdownGrouping.Instrument)
    {
        // Reuse the established identifier/range validation and DST-aware UTC bounds.
        TradeFilter = new(tradingAccountId, instrumentId, closedFromNewYork, closedThroughNewYork);
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode), "Select Gross or Net preferred for Breakdown.");
        if (!Enum.IsDefined(grouping))
            throw new ArgumentOutOfRangeException(nameof(grouping), "Select a supported Breakdown grouping; Strategy is deferred.");
        Currency = DashboardAnalyticsQuery.NormalizeHistoricalCurrency(currency);
        Mode = mode;
        Grouping = grouping;
    }

    /// <summary>Uses the Dashboard account scope. Absent date bounds include all history on that side.</summary>
    public DashboardAnalyticsQuery TradeFilter { get; }
    /// <summary>Exact historical pricing currency; no Account-currency substitution or FX.</summary>
    public string Currency { get; }
    /// <summary>Net preferred uses each Trade's known actual Net, otherwise its Gross; never estimated costs.</summary>
    public BreakdownCalculationMode Mode { get; }
    public BreakdownGrouping Grouping { get; }
    public TradeStatus IncludedStatus => TradeStatus.Closed;
}
