namespace PersonalTradingJournal.Application.Analytics.Performance;

public enum PerformancePreset { MonthToDate, WeekToDate, Month, Week, Last30Days, Custom }

/// <summary>Anchor is the as-of date, a date inside a whole period, or the first custom date.
/// Once applied, this query is independent of wall-clock changes, including on drill-down return.</summary>
public sealed record PerformanceQuery
{
    public PerformanceQuery(string currency, PerformancePreset preset, DateOnly anchor,
        DateOnly? through = null, bool compare = true, Guid? accountId = null, Guid? instrumentId = null)
    {
        Preset = preset;
        Anchor = anchor;
        DateOnly monday = DashboardMetricCalculator.GetWeekStartingMonday(anchor);
        DateOnly month = new(anchor.Year, anchor.Month, 1);
        (DateOnly from, DateOnly to) = preset switch
        {
            PerformancePreset.Week => (monday, monday.AddDays(6)),
            PerformancePreset.WeekToDate => (monday, anchor),
            PerformancePreset.Month => (month, month.AddMonths(1).AddDays(-1)),
            PerformancePreset.MonthToDate => (month, anchor),
            PerformancePreset.Last30Days => (anchor.AddDays(-29), anchor),
            PerformancePreset.Custom when through is { } end => (anchor, end),
            _ => throw new ArgumentException("Select a period and both custom dates.")
        };

        // The same historical currency validation and civil-midnight closure bounds as Breakdown.
        Currency = DashboardAnalyticsQuery.NormalizeHistoricalCurrency(currency);
        Current = new(accountId, instrumentId, from, to);
        if (!compare) return;

        int days = to.DayNumber - from.DayNumber + 1;
        var (start, last) = preset switch
        {
            PerformancePreset.Month => (month.AddMonths(-1), month.AddDays(-1)),
            PerformancePreset.MonthToDate => (month.AddMonths(-1), anchor.AddMonths(-1)),
            PerformancePreset.WeekToDate => (monday.AddDays(-7), anchor.AddDays(-7)),
            _ => (from.AddDays(-days), from.AddDays(-1))
        };
        Previous = new(accountId, instrumentId, start, last);
    }

    public string Currency { get; }
    public PerformancePreset Preset { get; }
    public DateOnly Anchor { get; }
    public DashboardAnalyticsQuery Current { get; }
    public DashboardAnalyticsQuery? Previous { get; }
}
