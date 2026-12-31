using PersonalTradingJournal.Application.Common.Time;

namespace PersonalTradingJournal.Application.Analytics;

/// <summary>
/// A null Account excludes inactive accounts. An exact Account includes its full history.
/// Trading dates are inclusive. UTC bounds run from the prior New York evening to the exclusive session end.
/// Invalid filters throw parameter-specific argument exceptions before any database access.
/// </summary>
public sealed record DashboardAnalyticsQuery
{
    public DashboardAnalyticsQuery(
        Guid? tradingAccountId = null,
        Guid? instrumentId = null,
        DateOnly? closedFromNewYork = null,
        DateOnly? closedThroughNewYork = null)
    {
        if (tradingAccountId == Guid.Empty)
            throw new ArgumentException("Select a valid Account ID or omit the Account filter.", nameof(tradingAccountId));
        if (instrumentId == Guid.Empty)
            throw new ArgumentException("Select a valid Instrument ID or omit the Instrument filter.", nameof(instrumentId));
        if (closedFromNewYork > closedThroughNewYork)
            throw new ArgumentException("The last trading date must not precede the first.", nameof(closedThroughNewYork));
        if (closedThroughNewYork == DateOnly.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(closedThroughNewYork),
                "The last closure date must be before 9999-12-31 so its exclusive UTC boundary is representable.");

        TradingAccountId = tradingAccountId;
        InstrumentId = instrumentId;
        ClosedFromNewYork = closedFromNewYork;
        ClosedThroughNewYork = closedThroughNewYork;
        ClosedFromUtc = closedFromNewYork is { } first ? TradingTimePolicy.TradingDayStartUtc(first) : null;
        ClosedBeforeUtc = closedThroughNewYork is { } last ? TradingTimePolicy.TradingDayStartUtc(last.AddDays(1)) : null;
    }

    /// <summary>The Calendar date grid consumes aggregate metrics only.</summary>
    internal static DashboardAnalyticsQuery ForCalendarTradingDays(Guid? tradingAccountId, DateOnly first, DateOnly last) =>
        new(tradingAccountId, null, first, last) { IncludeRankedTradeDetails = false };

    public bool IncludeRankedTradeDetails { get; private init; } = true;

    public Guid? TradingAccountId { get; }
    public Guid? InstrumentId { get; }
    public DateOnly? ClosedFromNewYork { get; }
    public DateOnly? ClosedThroughNewYork { get; }
    public DateTimeOffset? ClosedFromUtc { get; }
    public DateTimeOffset? ClosedBeforeUtc { get; }

    internal static string NormalizeHistoricalCurrency(string currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
            throw new ArgumentException("Select one historical pricing currency.", nameof(currency));

        // Same normalization and maximum length as TradePricingSnapshot, not an ISO-only list.
        string normalized = currency.Trim().ToUpperInvariant();
        if (normalized.Length > 8)
            throw new ArgumentOutOfRangeException(nameof(currency), "The currency cannot exceed 8 characters.");

        return normalized;
    }

    public DateOnly GetCloseDate(DateTimeOffset closedAtUtc) => TradingTimePolicy.TradingDate(closedAtUtc);
}
