using System.Globalization;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.ViewModels.Breakdown;
using PersonalTradingJournal.Desktop.ViewModels.Performance;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Performance;

public sealed class PerformancePresentationTests
{
    private static readonly DateOnly Date = new(2026, 11, 1);
    private static readonly PerformanceQuery Query = new("USD", PerformancePreset.Custom, Date, Date);
    private static readonly DateTimeOffset Start = Query.Current.ClosedFromUtc!.Value;

    private static TradeAnalyticsFact Close(DateTimeOffset at, decimal? amount) =>
        new(Guid.NewGuid(), TradeStatus.Closed, at, at, "USD", null, amount, 0, amount);

    private static PerformancePresentation Present(params TradeAnalyticsFact[] facts) =>
        new(PerformanceCalculator.Calculate(Query, facts), "All", "All", default);

    [Fact]
    public void NarratorItemNamesUseVisibleFilterLabelsAndOnlyTheAppliedColumns()
    {
        var account = new BreakdownReferenceOption(Guid.NewGuid(), "Practice · inactive");
        var instrument = new BreakdownReferenceOption(null, "All instruments");
        var preset = new BreakdownChoice<PerformancePreset>(PerformancePreset.MonthToDate, "This month to date");
        Assert.Equal(account.Name, account.ToString());
        Assert.Equal(instrument.Name, instrument.ToString());
        Assert.Equal(preset.Name, preset.ToString());

        var view = Present(Close(Start, -12), Close(Start.AddDays(-1), 15));
        var row = view.Cards[0];
        Assert.Equal($"Realized P&L. Current {row.Current}. Previous {row.Previous}. Change {row.Change}", row.ToString());
        Assert.Equal($"Realized P&L. Current {row.Current}", (row with { Comparing = false }).ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellationInterruptsTheScanForEitherEpisodeBoundary(bool beforeDecline)
    {
        var report = PerformanceCalculator.Calculate(Query, Enumerable.Range(0, 100)
            .Select(i => Close(Start.AddSeconds(i), beforeDecline && i < 99 ? 1 : -1)));
        using var owner = new CancellationTokenSource();
        var observations = new CancellingPath(report.Current.Observations, owner);
        report = report with { Current = report.Current with { Observations = observations } };
        var cancelled = Assert.Throws<OperationCanceledException>(() =>
            new PerformancePresentation(report, "All", "All", owner.Token));
        Assert.Equal(owner.Token, cancelled.CancellationToken);
        Assert.InRange(observations.LastIndex, 10, 11);
    }

    private sealed class CancellingPath(IReadOnlyList<CloseObservation> path, CancellationTokenSource owner)
        : IReadOnlyList<CloseObservation>
    {
        public int LastIndex { get; private set; }
        public int Count => path.Count;
        public CloseObservation this[int index]
        {
            get
            {
                LastIndex = index;
                if (index == 10) owner.Cancel();
                return path[index];
            }
        }
        public IEnumerator<CloseObservation> GetEnumerator() => path.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Theory]
    [InlineData(1, ChangeDirection.Favorable)]
    [InlineData(-1, ChangeDirection.Unfavorable)]
    [InlineData(0, ChangeDirection.Neutral)]
    public void ExpectancyPreservesSmallSignedChangesOnCardsAndInTable(int sign, ChangeDirection direction)
    {
        var prior = Start.AddHours(-1);
        var view = Present(Close(Start, 100 + sign * .01m), Close(Start, 0), Close(Start, 0),
            Close(prior, 100), Close(prior, 0), Close(prior, 0));
        var row = view.Cards.Single(r => r.Label == "Expectancy / Trade");
        Assert.Contains(row, view.Rows);
        Assert.Equal(direction, row.Direction);
        string expected = sign == 0 ? $"{0:N2} USD" : (sign > 0 ? "+" : "") + $"{sign * .0033m} USD";
        Assert.Equal(expected, row.Change);
        Assert.Contains("Change " + expected, row.PriorLine);
        if (sign != 0)
            Assert.Contains($"{PerformanceComparison.For(view.Report, PerformanceMetric.Expectancy).Change:G29}", row.Note);
    }

    [Fact]
    public void UnrepresentableDeltaDoesNotLoseTwoValidPeriodResults()
    {
        var view = Present(Close(Start.AddHours(-1), decimal.MinValue), Close(Start, decimal.MaxValue));
        Assert.False(view.HasExplanation);
        foreach (var row in view.Cards.Where(row => row.Label is "Expectancy / Trade" or "Realized P&L"))
        {
            Assert.Equal($"{decimal.MinValue:N2} USD", row.Previous);
            Assert.Equal($"{decimal.MaxValue:N2} USD", row.Current);
            Assert.Equal("—", row.Change);
            Assert.Equal(ChangeDirection.Neutral, row.Direction);
            Assert.Contains("range", row.Note);
        }
    }

    [Fact]
    public void SmallRateAndFactorChangesKeepTheirUnitsAndVerySmallValuesRemainVisible()
    {
        var prior = Start.AddHours(-1);
        var view = Present([Close(Start, 100.01m), Close(Start, -100),
            Close(prior, 100), Close(prior, -100),
            .. Enumerable.Range(0, 98).Select(_ => Close(Start, 0)),
            .. Enumerable.Range(0, 99).Select(_ => Close(prior, 0))]);
        Assert.Equal($"+{.0099m} pp", view.Rows.Single(r => r.Label == "Win rate").Change);
        Assert.Equal($"+{.0001m}", view.Rows.Single(r => r.Label == "Profit factor").Change);
        var tiny = Present(Close(Start, 1), Close(Start, -10000000), Close(prior, 2), Close(prior, -10000000));
        var factor = tiny.Rows.Single(r => r.Label == "Profit factor");
        Assert.Equal(-.0000001m, decimal.Parse(factor.Change, NumberStyles.Float, CultureInfo.CurrentCulture));
    }

    [Fact]
    public void GregorianDatesAndRepeatedNewYorkHourRemainDistinctInThaiCulture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            var first = new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero).AddTicks(1234567);
            var view = Present(Close(first.AddDays(-1), 2), Close(first, -1), Close(first.AddHours(1), 1));
            foreach (var text in new[] { view.Scope, view.PreviousScope, view.Samples, view.Previous!.Details,
                         view.Curve.Current.Single().Target.Label, view.Curve.Previous.Single().Target.Details,
                         view.Episodes.Single().Label, view.Episodes.Single().Details })
            {
                Assert.Contains("2026", text);
                Assert.DoesNotContain("2569", text);
            }
            Assert.Contains(LocalClock.Text(first, "HH:mm:ss.fffffff zzz"), view.Drawdown.Current[0].Target.Label);
            Assert.Contains(LocalClock.Text(first.AddHours(1), "HH:mm:ss.fffffff zzz"), view.Drawdown.Current[1].Target.Label);
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Fact]
    public async Task EveningClosesKeepTheAppliedGregorianDateWhenOpeningTrades()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            var fixture = new PerformanceFixture();
            var cutoff = Query.Current.ClosedBeforeUtc!.Value;
            fixture.Read = (q, _) => Task.FromResult(PerformanceCalculator.Calculate(q,
                [Close(cutoff.AddHours(-6).AddMinutes(-1), 1), Close(cutoff.AddHours(-6), 2),
                 Close(cutoff.AddTicks(-1), 3), Close(cutoff, 4)]));
            using var vm = fixture.Create();
            vm.Preset = PerformancePreset.Custom;
            vm.StartText = vm.EndText = "2026-11-01";
            await vm.ActivateAsync();
            var day = Assert.Single(vm.Applied!.Curve.Current);
            Assert.Equal(6m, day.Value);
            PerformanceTradeContext? opened = null;
            vm.OpenTradesAsync = context => { opened = context; return Task.CompletedTask; };
            await vm.ViewTradesCommand.ExecuteAsync(day.Target);
            Assert.NotNull(opened);
            Assert.Equal(3, opened.Cohort.TradeIds.Count);
            Assert.Contains("2026", opened.AppliedContext);
            Assert.Contains("2026", opened.Selection);
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Fact]
    public void CardsAndInspectionUseAppliedSamplesAndKeepUnequalSeriesIndependent()
    {
        var fixture = new PerformanceFixture();
        var month = new PerformanceQuery("USD", PerformancePreset.Month, Date);
        var view = new PerformancePresentation(fixture.Sample(month), "All", "All", default);
        Assert.Equal(new[] { "Realized P&L", "Expectancy / Trade", "Profit factor", "Max drawdown" },
            view.Cards.Select(card => card.Label));
        Assert.Equal(7, view.Rows.Count);
        Assert.Contains("4 closed Trades", view.Samples);
        Assert.Contains("2 active days", view.Samples);
        Assert.Contains("1 active day", view.Samples);
        Assert.Contains("Mixed Net/Gross", view.Coverage);
        Assert.Contains("indicative", view.ComparisonNote);
        Assert.Equal("2 / 2 / 0", view.Consistency.Single(p => p.Key == "Valued Trades (4)").Value);
        Assert.Equal("2 / 0 / 0", view.Consistency.Single(p => p.Key == "Complete days (2)").Value);
        Assert.Contains(view.Curve.Previous[0].Target.Details, view.Curve.Inspect(0, false));
        Assert.Contains(view.Curve.Current[0].Target.Details, view.Curve.Inspect(0, true));
        Assert.Equal(view.Curve.Current[1].Target.Details, view.Curve.Inspect(1, false));
        Assert.DoesNotContain("Up and Down", view.Drawdown.Help);
        Assert.Contains("Up and Down", view.Curve.Help);
    }

    [Fact]
    public void EmptyOpenOnlyPreviousOnlyAndIncompleteReportsHaveDifferentActions()
    {
        var empty = Present();
        Assert.False(empty.HasData);
        Assert.Contains("currency", empty.EmptyMessage);
        var open = Present(new TradeAnalyticsFact(Guid.NewGuid(), TradeStatus.Open, Start, null, "USD", null, null, null, null));
        Assert.False(open.HasData);
        Assert.Contains("1 open Trade", open.EmptyMessage);
        var previous = Present(Close(Start.AddMinutes(-1), 2));
        Assert.True(previous.HasData);
        Assert.False(previous.HasCurrent);
        Assert.True(previous.HasPrevious);
        Assert.True(previous.Curve.HasPrevious);
        Assert.False(previous.Curve.HasCurrent);
        Assert.DoesNotContain("Up and Down", previous.Curve.Help);
        Assert.Contains("previous period", previous.EmptyMessage);
        var partial = Present(Close(Start, 1), Close(Start, null));
        Assert.True(partial.HasCurrent);
        Assert.False(partial.Curve.HasPoints);
        Assert.Contains("1 unvalued", partial.Coverage);
        Assert.Equal("1 / 0 / 0", partial.Consistency.Single(p => p.Key == "Valued Trades (1)").Value);
        Assert.Equal("—", partial.Consistency.Single(p => p.Key == "Complete days (0)").Value);
    }

    [Fact]
    public void ContributionsAndRiskUseAppliedPeriodsWithIndependentCoverage()
    {
        var view = Present(Close(Start.AddDays(-1), 20), Close(Start, 18) with { InitialRisk = 9 }, Close(Start, 18));
        Assert.Contains($"+{16m:N2} USD", view.ChangeHeading);
        Assert.Contains($"+{20m:N2} USD", view.ChangeExplanation);
        Assert.Contains($"{-4m:N2} USD", view.ChangeExplanation);
        Assert.Contains($"+{2m:N2}R · 1/2 eligible", view.AverageR);
        Assert.Contains("No positive Initial Risk on verified Trades · 0/1 eligible", view.AverageR);
        var small = Present(Close(Start.AddDays(-1), 1), Close(Start, 1.001m) with { InitialRisk = 1001 });
        Assert.Contains($"+{.001m} USD", small.ChangeExplanation);
        Assert.Contains($"+{.001m}R", small.AverageR);
        Assert.Empty(Present(Close(Start, 1)).ChangeExplanation);
        Assert.Empty(Present(Close(Start, null), Close(Start.AddDays(-1), 2)).ChangeExplanation);
    }

    [Fact]
    public void DetailsFollowInclusiveEpisodeBoundsEvenWhenInspectedOutOfOrder()
    {
        var view = Present(new decimal[] { 1, -3, 3, 2, -4 }
            .Select((amount, i) => Close(Start.AddSeconds(i), amount)).ToArray());
        var points = view.Drawdown.Current;
        Assert.Contains("Ongoing at", points[4].Target.Details);
        Assert.EndsWith(view.Episodes[1].Details, points[4].Target.Details);
        Assert.EndsWith("At the high-water mark.", points[3].Target.Details);
        Assert.Contains("Recovered", points[2].Target.Details);
        Assert.EndsWith(view.Episodes[0].Details, points[2].Target.Details);
        Assert.EndsWith(view.Episodes[0].Details, points[1].Target.Details);
        Assert.EndsWith("At the high-water mark.", points[0].Target.Details);
        Assert.Same(points[2].Target.Details, view.Drawdown.Inspect(2, false));
        Assert.Same(view.Episodes[0].Label, view.Episodes[0].ToString());
    }

    [Fact]
    public void SelectionMatchesExactDayOrInstantAndUnorderedContributors()
    {
        var first = Close(Start, 10);
        var second = Close(Start, -5);
        var view = Present(first, second);
        var day = view.Curve.Current.Single().Target;
        var close = view.Drawdown.Current.Single().Target;
        var reversed = Present(second, first);
        Assert.True(day.SameSelection(reversed.Curve.Current.Single().Target));
        Assert.True(close.SameSelection(reversed.Drawdown.Current.Single().Target));
        Assert.False(day.SameSelection(close));
        var tomorrow = Date.AddDays(1);
        var next = new PerformanceQuery("USD", PerformancePreset.Custom, tomorrow, tomorrow);
        var prior = PerformanceCalculator.Calculate(next, [first, second]);
        Assert.False(day.SameSelection(new PerformancePresentation(prior, "All", "All", default)
            .Curve.Previous.Single().Target));
        var nextDay = PerformanceCalculator.Calculate(next, [first with { ClosedAtUtc = next.Current.ClosedFromUtc },
            second with { ClosedAtUtc = next.Current.ClosedFromUtc }]);
        Assert.False(day.SameSelection(new PerformancePresentation(nextDay, "All", "All", default)
            .Curve.Current.Single().Target));
        var moved = Present(first with { ClosedAtUtc = Start.AddTicks(1) }, second with { ClosedAtUtc = Start.AddTicks(1) });
        Assert.True(day.SameSelection(moved.Curve.Current.Single().Target));
        Assert.False(close.SameSelection(moved.Drawdown.Current.Single().Target));
        var replaced = Present(first, Close(Start, -5));
        Assert.False(day.SameSelection(replaced.Curve.Current.Single().Target));
        Assert.False(close.SameSelection(replaced.Drawdown.Current.Single().Target));
    }

    [Fact]
    public void CountsUseSingularForOneAndPluralForZeroOrMany()
    {
        var view = Present(Close(Start, -1), Close(Start.AddMinutes(1), 1),
            new(Guid.NewGuid(), TradeStatus.Open, Start, null, "USD", null, null, null, null));
        Assert.Contains("1 open Trade excluded", view.Coverage);
        Assert.Contains("1 episode.", view.Drawdown.Summary);
        Assert.Contains("1 close date ", view.Curve.Summary);
        Assert.Contains("0 close dates", view.Curve.Summary);
        Assert.Contains("1 Trade\n", view.Drawdown.Current[0].Target.Details);
        Assert.Contains("2 Trades closed", view.Curve.Current.Single().Target.Details);
        Assert.Contains("1 win and 1 loss.", view.ConsistencyNote);
        Assert.Equal("1 Trade", view.Consistency.Single(pair => pair.Key == "Best winning streak").Value);
        Assert.Contains("1 incomplete day excluded", Present(Close(Start, null)).ConsistencyNote);
        var fixture = new PerformanceFixture();
        var month = new PerformanceQuery("USD", PerformancePreset.Month, Date);
        var sample = new PerformancePresentation(fixture.Sample(month), "All", "All", default);
        Assert.Contains("1 trading day ·", sample.Episodes.Single().Details);
        Assert.Contains("1 Trade closed", sample.Curve.Current[0].Target.Details);
    }
}
