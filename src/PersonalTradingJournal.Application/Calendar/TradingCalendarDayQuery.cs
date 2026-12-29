using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Common.Time;

namespace PersonalTradingJournal.Application.Calendar;

/// <summary>One trading date, with a half-open UTC interval.</summary>
public sealed record TradingCalendarDayQuery
{
    public TradingCalendarDayQuery(DateOnly date, Guid? tradingAccountId = null)
    {
        var bounds = DashboardAnalyticsQuery.ForCalendarTradingDays(tradingAccountId, date, date);
        Date = date;
        TradingAccountId = bounds.TradingAccountId;
        ClosedFromUtc = bounds.ClosedFromUtc!.Value;
        ClosedBeforeUtc = bounds.ClosedBeforeUtc!.Value;
    }

    public static TradingCalendarDayQuery ForTradingDate(DateOnly date, Guid? tradingAccountId = null) =>
        new(date, tradingAccountId);

    // Explicit Journal comparison only. Normal reports always use the trading session.
    public static TradingCalendarDayQuery ForNewYorkCalendarDate(DateOnly date, Guid? tradingAccountId = null) =>
        new(date, tradingAccountId)
        {
            ClosedFromUtc = MidnightUtc(date),
            ClosedBeforeUtc = MidnightUtc(date.AddDays(1))
        };

    private static DateTimeOffset MidnightUtc(DateOnly date) =>
        TradingTimePolicy.ConvertTradingLocalToUtc(date.ToDateTime(TimeOnly.MinValue)).UtcTimestamp!.Value;

    public DateOnly Date { get; }
    public Guid? TradingAccountId { get; }
    public DateTimeOffset ClosedFromUtc { get; private init; }
    public DateTimeOffset ClosedBeforeUtc { get; private init; }
}
