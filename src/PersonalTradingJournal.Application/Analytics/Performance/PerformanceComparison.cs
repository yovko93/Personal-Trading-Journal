namespace PersonalTradingJournal.Application.Analytics.Performance;

public enum PerformanceMetric { Realized, Closed, WinRate, Expectancy, ProfitFactor, Drawdown, Recovery }
public enum ChangeDirection { Neutral, Favorable, Unfavorable }

/// <summary>Signed financial amounts, percentage points, counts and ratios retain their natural units.
/// Drawdown is displayed below zero, whereas recovery is a positive duration.</summary>
public sealed record PerformanceComparison(PerformanceMetric Metric, decimal? Current, decimal? Previous,
    decimal? Change, ChangeDirection Direction)
{
    public static PerformanceComparison For(PerformanceReport report, PerformanceMetric metric)
    {
        decimal? Value(PerformancePeriod? p) => p is null ? null : metric switch
        {
            PerformanceMetric.Realized => p.Metrics.Total,
            PerformanceMetric.Closed => p.Metrics.Coverage.ClosedTradeCount,
            PerformanceMetric.WinRate => p.Metrics.WinRatePercent,
            PerformanceMetric.Expectancy => p.Expectancy,
            PerformanceMetric.ProfitFactor => p.Metrics.ProfitFactor.Value,
            PerformanceMetric.Drawdown => -p.MaxDrawdown,
            PerformanceMetric.Recovery => p.LongestCompleted?.ActiveDays,
            _ => throw new ArgumentOutOfRangeException(nameof(metric))
        };
        decimal? current = Value(report.Current), previous = Value(report.Previous);
        // Two individually valid periods can have a difference outside decimal range.
        decimal? delta;
        try { delta = current - previous; }
        catch (OverflowException) { delta = null; }
        decimal? improvement = metric == PerformanceMetric.Recovery ? -delta : delta;
        var direction = metric == PerformanceMetric.Closed || !report.ComparableEconomics
            ? ChangeDirection.Neutral : improvement switch
            {
                > 0 => ChangeDirection.Favorable,
                < 0 => ChangeDirection.Unfavorable,
                _ => ChangeDirection.Neutral
            };
        return new(metric, current, previous, delta, direction);
    }
}
