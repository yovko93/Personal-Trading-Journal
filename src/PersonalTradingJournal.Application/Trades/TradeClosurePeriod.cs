using PersonalTradingJournal.Application.Analytics;

namespace PersonalTradingJournal.Application.Trades;

public enum TradePeriodFilter { AllDates, Day, Week, Month }
public enum TradeOutcomeFilter { All, Profit, Loss, Breakeven }

public sealed record TradeClosurePeriod
{
    private TradeClosurePeriod(DateOnly first, DateOnly last)
    {
        First = first;
        Last = last;
        var bounds = DashboardAnalyticsQuery.ForCalendarTradingDays(null, first, last);
        FromUtc = bounds.ClosedFromUtc!.Value;
        BeforeUtc = bounds.ClosedBeforeUtc!.Value;
    }

    public DateOnly First { get; }
    public DateOnly Last { get; }
    public DateTimeOffset FromUtc { get; }
    public DateTimeOffset BeforeUtc { get; }

    public static TradeClosurePeriod? For(TradePeriodFilter period, DateOnly anchor)
    {
        switch (period)
        {
            case TradePeriodFilter.AllDates: return null;
            case TradePeriodFilter.Day: return new(anchor, anchor);
            case TradePeriodFilter.Week:
                var monday = anchor.AddDays(-(((int)anchor.DayOfWeek + 6) % 7));
                return new(monday, monday.AddDays(6));
            case TradePeriodFilter.Month:
                return new(new(anchor.Year, anchor.Month, 1),
                    new(anchor.Year, anchor.Month, DateTime.DaysInMonth(anchor.Year, anchor.Month)));
            default: throw new ArgumentOutOfRangeException(nameof(period));
        }
    }
}
