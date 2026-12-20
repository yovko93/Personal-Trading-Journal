using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Tests.Analytics;

public sealed class PerformanceTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 1, 16, 0, 0, TimeSpan.Zero);
    private static readonly PerformanceQuery Month = new("USD", PerformancePreset.Month, new(2026, 9, 1));

    private static TradeAnalyticsFact Close(decimal? gross, int day, decimal? costs = 0m, string currency = "USD")
    {
        var time = Start.AddDays(day);
        return new(Guid.NewGuid(), TradeStatus.Closed, time.AddMinutes(-4), time,
            currency, null, gross, costs, gross - costs);
    }

    private static PerformancePeriod Path(params decimal[] values) =>
        PerformanceCalculator.Calculate(Month, values.Select((v, i) => Close(v, i))).Current;

    [Theory]
    [InlineData(10, 20, 15, 18, 100, -30)]
    [InlineData(15, 18, 10, 20, -90, 20)]
    [InlineData(3, -5, 2, -8, 5, -6)]
    [InlineData(2, 0, 2, 0, 0, 0)]
    public void RealizedChangeUsesPreviousAverageAndCurrentCount(int before, int priorAverage,
        int now, int average, int countEffect, int averageEffect)
    {
        var report = PerformanceCalculator.Calculate(Month, Enumerable.Range(0, before).Select(_ => Close(priorAverage, -1))
            .Concat(Enumerable.Range(0, now).Select(_ => Close(average, 0))));
        var change = Assert.IsType<RealizedChange>(report.ExplainChange());
        Assert.Equal(countEffect, change.FromTradeCount);
        Assert.Equal(averageEffect, change.FromAverage);
        Assert.Equal(change.Total, change.FromTradeCount + change.FromAverage);
        Assert.Equal(PerformanceComparison.For(report, PerformanceMetric.Realized).Change, change.Total);
    }

    [Fact]
    public void RecurringGrossAverageReconcilesBeforeDisplayRounding()
    {
        var report = PerformanceCalculator.Calculate(Month, [Close(1, -1, null), Close(0, -1, null),
            Close(0, -1, null), Close(1.001m, 0, null), Close(0, 0, null)]);
        var change = Assert.IsType<RealizedChange>(report.ExplainChange());
        Assert.Equal(-1m / 3, change.FromTradeCount);
        Assert.Equal(.001m, change.FromAverage + change.FromTradeCount);
    }

    [Fact]
    public void ExplanationRequiresComparableNonemptyPeriods()
    {
        var prior = Close(1, -1);
        var current = Close(2, 0);
        Assert.Null(PerformanceCalculator.Calculate(Month, [current]).ExplainChange());
        Assert.Null(PerformanceCalculator.Calculate(Month, [prior]).ExplainChange());
        Assert.Null(PerformanceCalculator.Calculate(Month, [prior, Close(null, 0, null)]).ExplainChange());
        Assert.Null(PerformanceCalculator.Calculate(Month, [prior, Close(1, 0, null)]).ExplainChange());
        Assert.Null(PerformanceCalculator.Calculate(Month, [prior, current, Close(1, 0, null), Close(2, -1, null)]).ExplainChange());
        Assert.Null(PerformanceCalculator.Calculate(Month, [Close(1, -1, null), Close(2, 0) with { NetPnL = null }]).ExplainChange());
        var single = new PerformanceQuery("USD", PerformancePreset.Month, Month.Anchor, compare: false);
        Assert.Null(PerformanceCalculator.Calculate(single, [prior, current]).ExplainChange());
    }

    [Fact]
    public void AverageRUsesTheSameEligibleTradesAsDashboardForEachPeriod()
    {
        TradeAnalyticsFact[] trades = [Close(12, 0, 2) with { InitialRisk = 5 },
            Close(-10, 1) with { InitialRisk = 10 }, Close(0, 1) with { InitialRisk = 2 },
            Close(5, 1, null) with { InitialRisk = 2 }, Close(7, 1) with { InitialRisk = 0 }, Close(9, 1)];
        var report = PerformanceCalculator.Calculate(Month, [.. trades, Close(-2, -1) with { InitialRisk = 4 }]);
        var dashboard = Assert.Single(DashboardMetricCalculator.Calculate(trades).Currencies);
        Assert.Equal(3, report.Current.AverageRTradeCount);
        Assert.Equal(1m / 3, report.Current.AverageR);
        Assert.Equal(dashboard.AverageR, report.Current.AverageR);
        Assert.Equal(dashboard.AverageRTradeCount, report.Current.AverageRTradeCount);
        Assert.Equal(-.5m, report.Previous!.AverageR);
        Assert.Equal(1, report.Previous.AverageRTradeCount);
    }

    [Theory]
    [InlineData(PerformancePreset.Month, "2026-09-10", "2026-08-01", "2026-08-31")]
    [InlineData(PerformancePreset.MonthToDate, "2026-12-11", "2026-11-01", "2026-11-11")]
    [InlineData(PerformancePreset.MonthToDate, "2024-03-30", "2024-02-01", "2024-02-29")]
    [InlineData(PerformancePreset.WeekToDate, "2026-01-01", "2025-12-22", "2025-12-25")]
    [InlineData(PerformancePreset.Week, "2026-01-01", "2025-12-22", "2025-12-28")]
    [InlineData(PerformancePreset.Last30Days, "2026-01-30", "2025-12-02", "2025-12-31")]
    [InlineData(PerformancePreset.Custom, "2026-12-01", "2026-11-20", "2026-11-30")]
    public void AppliedPresetDefinesComparison(PerformancePreset preset, string anchor, string from, string through)
    {
        var query = new PerformanceQuery(" usd ", preset, DateOnly.Parse(anchor), new(2026, 12, 11));
        Assert.Equal("USD", query.Currency);
        Assert.Equal(DateOnly.Parse(from), query.Previous!.ClosedFromNewYork);
        Assert.Equal(DateOnly.Parse(through), query.Previous.ClosedThroughNewYork);
        Assert.True(query.Previous.ClosedBeforeUtc <= query.Current.ClosedFromUtc);
    }

    [Theory]
    [InlineData(3, 8, 23)]
    [InlineData(11, 1, 25)]
    public void BothNewYorkMidnightsAreResolvedIndependently(int month, int day, int hours)
    {
        DateOnly date = new(2026, month, day);
        var q = new PerformanceQuery("USD", PerformancePreset.Custom, date, date);
        var a = q.Current.ClosedFromUtc!.Value;
        var b = q.Current.ClosedBeforeUtc!.Value;
        Assert.Equal(TimeSpan.FromHours(hours), b - a);
        var facts = new[] { a.AddTicks(-1), a, b.AddTicks(-1), b }
            .Select(t => Close(1, 0) with { OpenedAtUtc = t.AddMinutes(-10), ClosedAtUtc = t }).ToArray();
        var report = PerformanceCalculator.Calculate(q, facts);
        Assert.Equal(new[] { facts[1].TradeId, facts[2].TradeId }, report.Current.Cohort.TradeIds);
        Assert.Equal(facts[0].TradeId, Assert.Single(report.Previous!.Cohort.TradeIds));
        Assert.Equal(date, Assert.Single(report.Current.Days).Date);
    }

    [Fact]
    public void NetZeroAndGrossFallbackUseSharedDenominatorAndUnroundedEconomics()
    {
        var facts = new[] { Close(10, 0, 10), Close(10.128m, 1, null), Close(-3.401m, 2),
            Close(100, 2, currency: "EUR"), Close(100, -1) };
        var report = PerformanceCalculator.Calculate(Month, facts);
        var result = report.Current;
        Assert.Equal(PerformanceBasis.Mixed, result.Basis);
        Assert.Equal(1, result.UnknownCostCount);
        Assert.Equal(2, result.Metrics.VerifiedTradeCount);
        Assert.False(report.ComparableEconomics);
        Assert.Equal(6.727m, result.Metrics.Total);
        Assert.Equal(6.727m / 3, result.Expectancy);
        Assert.Equal(100m / 3, result.Metrics.WinRatePercent);
        Assert.Equal(10.128m / 3.401m, result.Metrics.ProfitFactor.Value);
        Assert.Equal(3.401m, result.Metrics.AverageLoss.Value);
        Assert.Equal(result.Metrics.Total, result.Days[^1].Cumulative);
        Assert.Equal(1, result.FlatDays);
        Assert.Equal(1, result.LosingDays);
        Assert.Equal(1, result.ProfitableDays);
    }

    [Fact]
    public void EmptyAndOnlyOpenHaveNoInventedMetrics()
    {
        var open = Close(null, 0, null) with { Status = TradeStatus.Open, ClosedAtUtc = null };
        var report = PerformanceCalculator.Calculate(Month, [open]);
        Assert.Equal(1, report.ExcludedOpenCount);
        foreach (var period in new[] { report.Current, report.Previous! })
        {
            Assert.Null(period.Expectancy);
            Assert.Null(period.MaxDrawdown);
            Assert.Empty(period.Observations);
            Assert.Null(period.BestWinningStreak);
            Assert.Equal(ProfitFactorStatus.NoTrades, period.Metrics.ProfitFactor.Status);
        }
        Assert.Null(PerformanceCalculator.Calculate(new("USD", PerformancePreset.Week, new(2026, 9, 1),
            compare: false), []).Previous);
    }

    [Fact]
    public void LossesStartAtZeroAndOngoingIsNeverCompleted()
    {
        var period = Path(-100, -50);
        Assert.Equal(150, period.MaxDrawdown);
        Assert.Equal(0m, period.Metrics.ProfitFactor.Value);
        Assert.Null(period.LongestCompleted);
        Assert.Null(period.Ongoing!.Peak);
        Assert.Equal(1, period.Ongoing.ActiveDays);
        Assert.Equal(TimeSpan.FromDays(1), period.Ongoing.Elapsed);
        Assert.Equal(2, period.LongestLosingStreak);
    }

    [Fact]
    public void ExactRecoveryAndRepeatedPeakAnchorsUseActiveDays()
    {
        var period = Path(100, -60, 20, 40, 0, -20, -40, 65, -80);
        Assert.Equal(new decimal[] { 100, 40, 60, 100 }, period.Observations.Take(4).Select(x => x.Cumulative));
        Assert.Equal(new decimal[] { 0, -60, -40, 0 }, period.Observations.Take(4).Select(x => x.Drawdown));
        Assert.Equal(80, period.MaxDrawdown);
        Assert.Equal(3, period.Episodes.Count);
        Assert.Same(period.Episodes[0], period.LongestCompleted);
        Assert.Equal(60, period.LongestCompleted!.Depth);
        Assert.Equal(3, period.LongestCompleted.ActiveDays);
        Assert.Equal(Start.AddDays(4), period.Episodes[1].PeakTime);
        Assert.Equal(Start.AddDays(6), period.Episodes[1].Trough.Instant);
        Assert.Null(period.Ongoing!.Recovery);
    }

    [Fact]
    public void EqualInstantsAreAtomicAndNoStreakOrderIsInferred()
    {
        var rows = new[] { Close(-120, 0), Close(130, 0), Close(4, 1) };
        foreach (var order in new[] { rows, rows.Reverse() })
        {
            var result = PerformanceCalculator.Calculate(Month, order).Current;
            Assert.Equal(2, result.Observations.Count);
            Assert.Equal(2, result.Observations[0].Cohort.TradeIds.Count);
            Assert.Null(result.BestWinningStreak);
            Assert.Equal(1, result.LongestLosingStreak);
            Assert.Equal(0, result.MaxDrawdown);
            Assert.Equal(14, result.Metrics.Total);
        }
    }

    [Theory]
    [InlineData("WL|L", 1, null)]
    [InlineData("W|WL|L", null, null)]
    [InlineData("WW|WL|WW", 3, 1)]
    [InlineData("WL|WL|0|WWWW", 4, null)]
    [InlineData("WWW0", null, 0)]
    [InlineData("WWWW|0|WL|W|0|LLL", 4, 3)]
    public void ReportsEachLongestStreakWhenEveryTiedOrderAgrees(string groups, int? wins, int? losses)
    {
        var rows = groups.Split('|').SelectMany((group, day) =>
            group.Select(outcome => Close(outcome switch { 'W' => 1m, 'L' => -1m, _ => 0m }, day)));
        var result = PerformanceCalculator.Calculate(Month, rows).Current;

        Assert.Equal(wins, result.BestWinningStreak);
        Assert.Equal(losses, result.LongestLosingStreak);
    }

    [Fact]
    public void IntradayTroughAndExactMembershipSurviveDailySampling()
    {
        var trough = Close(-100, 0);
        var same = Close(-5, 0);
        var last = Close(105, 0) with { ClosedAtUtc = Start.AddHours(1) };
        var result = PerformanceCalculator.Calculate(Month, [last, trough, same]).Current;
        Assert.Equal(0, Assert.Single(result.Days).Cumulative);
        Assert.Equal(105, result.MaxDrawdown);
        Assert.Equal(0, result.LongestCompleted!.ActiveDays);
        Assert.Equal(TimeSpan.FromHours(1), result.LongestCompleted.Elapsed);
        Assert.Equal(3, result.LongestCompleted.Cohort.TradeIds.Count);
        Assert.Equal(2, result.LongestLosingStreak);
    }

    [Fact]
    public void UnknownMovementDoesNotConnectTheCurveOrStreak()
    {
        var p = PerformanceCalculator.Calculate(Month, [Close(5, 0), Close(null, 1, null), Close(20, 2)]).Current;
        Assert.Null(p.Metrics.Total);
        Assert.Equal(25, p.Metrics.KnownSubtotal);
        Assert.Null(p.BestWinningStreak);
        Assert.Null(p.MaxDrawdown);
        Assert.Null(p.Days[^1].Cumulative);
        Assert.Empty(p.Observations);
        Assert.Equal(1, p.Metrics.Coverage.UnknownTradeCount);
        Assert.Equal(2, p.ProfitableDays);
    }

    [Fact]
    public void ChangeUsesUnroundedUnitsAndSmallerDrawdownOrShorterRecoveryIsFavorable()
    {
        var report = PerformanceCalculator.Calculate(Month, [
            Close(100, -8), Close(-80, -7), Close(10, -6), Close(70, -5),
            Close(100, 0), Close(-30, 1), Close(30.008m, 2)]);
        var dd = PerformanceComparison.For(report, PerformanceMetric.Drawdown);
        Assert.Equal(50m, dd.Change);
        Assert.Equal(ChangeDirection.Favorable, dd.Direction);
        var recovery = PerformanceComparison.For(report, PerformanceMetric.Recovery);
        Assert.Equal(-1m, recovery.Change);
        Assert.Equal(ChangeDirection.Favorable, recovery.Direction);
        Assert.Equal(0.008m, PerformanceComparison.For(report, PerformanceMetric.Realized).Change);
        Assert.Equal(ChangeDirection.Neutral, PerformanceComparison.For(report, PerformanceMetric.Closed).Direction);
        Assert.Equal(200m / 3m - 75m, PerformanceComparison.For(report, PerformanceMetric.WinRate).Change);
        var unbounded = PerformanceCalculator.Calculate(Month, [Close(5, 0), Close(1, -1)]);
        Assert.Null(PerformanceComparison.For(unbounded, PerformanceMetric.ProfitFactor).Change);
        Assert.Null(PerformanceComparison.For(unbounded, PerformanceMetric.Recovery).Change);
    }

    [Fact]
    public void PartialExitAndSeparateReversalSideAreCountedByFinalDomainTrade()
    {
        var account = Guid.NewGuid();
        var instrument = Guid.NewGuid();
        var longId = Guid.NewGuid();
        var shortId = Guid.NewGuid();
        var longSide = Trade.Rehydrate(longId, account, instrument, new(2, "USD"), null, [
            new(longId, 1, Start.AddDays(-1), ExecutionSide.Buy, 2, 100, 0, 0, null, null, null),
            new(longId, 2, Start.AddHours(-2), ExecutionSide.Sell, 1, 101, 0, 0, null, null, null),
            new(longId, 3, Start, ExecutionSide.Sell, 1, 104, 0, 0, null, null, null)], Start, Start);
        var shortSide = Trade.Rehydrate(shortId, account, instrument, new(2, "USD"), null, [
            new(shortId, 1, Start, ExecutionSide.Sell, 1, 104, 0, 0, null, null, null),
            new(shortId, 2, Start.AddMinutes(2), ExecutionSide.Buy, 1, 105, 0, 0, null, null, null)], Start, Start);
        var report = PerformanceCalculator.Calculate(Month, [TradeAnalyticsFact.FromTrade(shortSide),
            TradeAnalyticsFact.FromTrade(longSide)]);
        Assert.Equal(8m, report.Current.Metrics.Total);
        Assert.Equal(4m, report.Current.Expectancy);
        Assert.Equal(new[] { longId, shortId }, report.Current.Cohort.TradeIds);
        Assert.Empty(report.Previous!.Cohort.TradeIds);
    }

    [Fact]
    public void EqualDayRecoveriesRankByElapsedTimeAndIgnoreEmptyDates()
    {
        var first = Close(-5, 0);
        var plus = Close(5, 1);
        var again = Close(-10, 1) with { ClosedAtUtc = Start.AddDays(1).AddHours(1) };
        var later = Close(10, 6);
        var result = PerformanceCalculator.Calculate(Month, [first, plus, again, later]).Current;
        Assert.Equal(1, result.Episodes[0].ActiveDays);
        Assert.Equal(1, result.Episodes[1].ActiveDays);
        Assert.Equal(TimeSpan.FromDays(5), result.LongestCompleted!.Elapsed);
    }

    [Fact]
    public void FlatAndProfitablePathsDoNotInventRecoveries()
    {
        Assert.Equal(ProfitFactorStatus.AllBreakEven, Path(0).Metrics.ProfitFactor.Status);
        Assert.Equal(ProfitFactorStatus.NoLosses, Path(1).Metrics.ProfitFactor.Status);
        Assert.Equal(1, Path(-1).MaxDrawdown);
        var period = Path(1, 2, 0, 3);
        Assert.Empty(period.Episodes);
        Assert.Equal(2, period.BestWinningStreak);
        Assert.Null(period.LongestCompleted);
        Assert.Equal(0m, period.MaxDrawdown);
    }
}
