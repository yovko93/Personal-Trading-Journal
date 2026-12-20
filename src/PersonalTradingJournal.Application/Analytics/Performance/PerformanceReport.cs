using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Application.Trades;

namespace PersonalTradingJournal.Application.Analytics.Performance;

public interface IPerformanceReader
{
    Task<PerformanceReport> GetAsync(PerformanceQuery query, CancellationToken cancellationToken = default);
}

public enum PerformanceBasis { Unavailable, Net, Gross, Mixed }

public sealed record PerformanceReport(PerformanceQuery Query, PerformancePeriod Current,
    PerformancePeriod? Previous, int ExcludedOpenCount)
{
    public bool ComparableEconomics => Previous is { IsComplete: true } && Current.IsComplete
        && Current.Basis == Previous.Basis && Current.Basis != PerformanceBasis.Mixed
        && (long)Current.UnknownCostCount * Previous.Metrics.Coverage.ClosedTradeCount
            == (long)Previous.UnknownCostCount * Current.Metrics.Coverage.ClosedTradeCount;

    public BreakdownQuery SetupBreakdown(bool previous)
    {
        var period = previous ? Previous ?? throw new InvalidOperationException("Comparison is disabled.") : Current;
        var range = period.Range;
        return new(Query.Currency, range.TradingAccountId, range.InstrumentId,
            range.ClosedFromNewYork, range.ClosedThroughNewYork,
            BreakdownCalculationMode.NetPreferred, BreakdownGrouping.TradingSetup);
    }

    public RealizedChange? ExplainChange()
    {
        if (!ComparableEconomics || Previous is not { } prior) return null;
        int previousCount = prior.Metrics.Coverage.ClosedTradeCount;
        int countChange = Current.Metrics.Coverage.ClosedTradeCount - previousCount;
        decimal previousTotal = prior.Metrics.Total!.Value;
        // Hold the previous average fixed. The residual is the change in average at
        // the current count. Avoid rounding a recurring average before multiplying.
        try
        {
            decimal delta = Current.Metrics.Total!.Value - previousTotal;
            decimal countEffect = countChange != 0 && Math.Abs(previousTotal) > decimal.MaxValue / Math.Abs(countChange)
                ? previousTotal / previousCount * countChange
                : previousTotal * countChange / previousCount;
            decimal averageEffect = delta - countEffect;
            // Subtracting decimals of different magnitudes can round the last digit.
            if (countEffect + averageEffect != delta) countEffect = delta - averageEffect;
            return countEffect + averageEffect == delta ? new(delta, countEffect, averageEffect) : null;
        }
        catch (OverflowException)
        {
            // A hypothetical contribution can exceed decimal even when the totals fit.
            return null;
        }
    }
}

public sealed record RealizedChange(decimal Total, decimal FromTradeCount, decimal FromAverage);

public sealed record PerformancePeriod(DashboardAnalyticsQuery Range, TradeIdCohort Cohort,
    PnlMetrics Metrics, int UnknownCostCount, IReadOnlyList<PerformanceDay> Days,
    IReadOnlyList<CloseObservation> Observations, IReadOnlyList<DrawdownEpisode> Episodes,
    int? BestWinningStreak, int? LongestLosingStreak)
{
    public decimal? AverageR { get; init; }
    public int AverageRTradeCount { get; init; }
    public PerformanceBasis Basis => Metrics.Coverage.KnownTradeCount == 0 ? PerformanceBasis.Unavailable
        : !Metrics.IsEstimated ? PerformanceBasis.Net
        : Metrics.VerifiedTradeCount == 0 ? PerformanceBasis.Gross : PerformanceBasis.Mixed;
    public bool IsComplete => Metrics.Coverage.Status == MetricCoverageStatus.Complete;
    public decimal? Expectancy => IsComplete ? Metrics.Total / Metrics.Coverage.ClosedTradeCount : null;
    public decimal? MaxDrawdown => !IsComplete ? null : Episodes.Count == 0 ? 0m : Episodes.Max(e => e.Depth);
    public DrawdownEpisode? Ongoing => Episodes.LastOrDefault() is { Recovery: null } e ? e : null;
    public DrawdownEpisode? LongestCompleted => Episodes.Where(e => e.Recovery is not null)
        .OrderByDescending(e => e.ActiveDays).ThenByDescending(e => e.Elapsed).ThenBy(e => e.PeakTime).FirstOrDefault();
    public int ProfitableDays => Days.Count(d => d.Realized > 0m);
    public int LosingDays => Days.Count(d => d.Realized < 0m);
    public int FlatDays => Days.Count(d => d.Realized == 0m);
}

public sealed record PerformanceDay(DateOnly Date, decimal? Realized, decimal? Cumulative,
    MetricCoverage Coverage, TradeIdCohort Cohort);

/// <summary>One financial observation per distinct UTC instant. DayIndex is one-based.</summary>
public sealed record CloseObservation(DateTimeOffset Instant, int DayIndex, decimal Cumulative,
    decimal Drawdown, TradeIdCohort Cohort);

/// <summary>A null Peak denotes the virtual zero prior to the first close. Episode membership
/// runs from the first underwater close through recovery (or the final close), inclusive.</summary>
public sealed record DrawdownEpisode(CloseObservation? Peak, CloseObservation FirstUnderwater,
    CloseObservation Trough, CloseObservation? Recovery, CloseObservation Last, TradeIdCohort Cohort)
{
    public DateTimeOffset PeakTime => (Peak ?? FirstUnderwater).Instant;
    public decimal Depth => -Trough.Drawdown;
    public int ActiveDays => Last.DayIndex - (Peak ?? FirstUnderwater).DayIndex;
    public TimeSpan Elapsed => Last.Instant - PeakTime;
}
