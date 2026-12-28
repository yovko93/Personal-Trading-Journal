using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Desktop.Tests.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;
using PersonalTradingJournal.Domain.Rules;
using PersonalTradingJournal.Domain.TradingPlans;

namespace PersonalTradingJournal.Desktop.Tests.PeriodReviews;

public sealed class PeriodDetailTableTests
{
    [Theory]
    [InlineData(ReviewPeriodKind.Week)]
    [InlineData(ReviewPeriodKind.Month)]
    public void PlansKeepExactRevisionsAndSeparateActivityFromClosedTrades(ReviewPeriodKind kind)
    {
        var plans = Plans(kind);
        Assert.Equal("1 ready · 1 draft only · 1 without a plan", plans.Summary);
        var ready = Assert.Single(plans.Rows, r => r.HasLatest);
        Assert.Equal("Ready + newer draft", ready.State);
        Assert.Equal(2, ready.Latest!.Source.Id.Revision);
        var earlier = Assert.Single(ready.Earlier);
        Assert.Equal(ready.Day.PlanId, earlier.Source.Id.PlanId);
        Assert.Equal(1, earlier.Source.Id.Revision);
        Assert.DoesNotContain(plans.Rows, r => r.Day.State == ReviewPlanState.NoPlan);
        Assert.True(Assert.Single(plans.Rows, r => r.Day.Key.NewYorkDate < ReviewFixture.Day).OutsidePeriod);
        Assert.Equal("Ready by entry · 1 of 2 closed trades · 1 ready later", plans.EntrySummary);
    }

    [Theory]
    [InlineData(ReviewPeriodKind.Week)]
    [InlineData(ReviewPeriodKind.Month)]
    public void RuleCountsStaySeparateByTargetScopeAndRevision(ReviewPeriodKind kind)
    {
        var rules = Rules(kind);
        var current = Assert.Single(rules.Rows, r => r.Qualification == "");
        Assert.Equal("All accounts", current.Account);
        Assert.Equal((1, 2, 1, 3), (current.Source.Compliant, current.Source.ConfirmedViolation,
            current.Source.CannotEvaluate, current.Source.NotAssessed));
        Assert.Equal(2, current.Source.Rule.Revision);
        var historical = Assert.Single(rules.Rows, r => r.Qualification.Contains("Superseded"));
        Assert.Equal(1, historical.Source.Rule.Revision);
        Assert.Contains("recorded only", historical.Qualification);
        var trade = Assert.Single(rules.Rows, r => r.Target == "Trade");
        Assert.NotEqual(current.Account, trade.Account);
        Assert.Equal("Recorded targets only", trade.Qualification);
        Assert.Same(current, rules.Rows[0]);
        Assert.Equal("Rules with assessments · 2 of 2", rules.Notice);
        Assert.Equal("1 unavailable target", trade.Warning);
        Assert.Contains("1 manual", trade.Sources);
    }

    [Fact]
    public void EmptyAndUncapturedPlansRemainDistinctAndPagingDoesNotChangeTotals()
    {
        var q = new PeriodReviewQuery(ReviewPeriodKind.Month, ReviewFixture.Day);
        var e = PeriodFixture.Pair(q, true).Current;
        var captured = new ReviewPlanEvidence(q.FirstDate, q.LastDate, null, [], [], []);
        Assert.Contains("not captured", new PeriodPlanTable(e).Summary);
        Assert.Contains("No plan records", new PeriodPlanTable(e with { Preparation = captured }).Summary);
        Assert.False(new PeriodRuleTable(new(e, [], [])).HasRows);
        var days = Enumerable.Range(0, 11).Select(i => new ReviewPlanDay(new(ReviewFixture.AccountId, q.FirstDate.AddDays(i)),
            null, ReviewPlanState.NoPlan, null, null, "Primary")).ToArray();
        var missing = new PeriodPlanTable(e with { Preparation = captured with { Days = days } });
        Assert.False(missing.HasRows);
        Assert.Equal("11 without a plan", missing.Summary);
        days = days.Select(d => d with { State = ReviewPlanState.DraftOnly, PlanId = Guid.NewGuid() }).ToArray();
        var table = new PeriodPlanTable(e with { Preparation = captured with { Days = days } });
        Assert.True(table.HasPages);
        Assert.False(table.PreviousCommand.CanExecute(null));
        Assert.Equal(days.Skip(1).Reverse(), table.Page.Select(r => r.Day));
        table.NextCommand.Execute(null);
        Assert.False(table.NextCommand.CanExecute(null));
        Assert.Equal(q.FirstDate, Assert.Single(table.Page).Day.Key.NewYorkDate);
        Assert.Contains("11 draft only", table.Summary);
        table.PreviousCommand.Execute(null);
        Assert.Equal("1–10 of 11", table.PageLabel);
    }

    [Fact]
    public void UnassessedRulesDoNotFillTheTableWithZeros()
    {
        var q = new PeriodReviewQuery(ReviewPeriodKind.Week, ReviewFixture.Day);
        var e = PeriodFixture.Pair(q, true).Current;
        var assessed = Assert.Single(Rules(q.Kind).Rows, r => r.Source.Rule.Revision == 2).Source;
        var pending = Enumerable.Range(1, 5).Select(i => assessed with
        {
            Rule = TradingRuleRevision.Create(Guid.NewGuid(), new($"Rule {i}"), q.FromUtc),
            Targets = assessed.Targets.Where(t => t.Outcome == RuleCoverageOutcome.NotAssessed).ToArray()
        }).ToArray();
        var table = new PeriodRuleTable(new(e, pending, []));
        Assert.False(table.HasRows);
        Assert.Equal("Rules with assessments · 0 of 5", table.Notice);
        var mixed = new PeriodRuleTable(new(e, [.. pending, assessed], []));
        Assert.Equal(assessed, Assert.Single(mixed.Page).Source);
        Assert.Equal("Rules with assessments · 1 of 6", mixed.Notice);
    }

    [Theory]
    [InlineData(ReviewPeriodKind.Week)]
    [InlineData(ReviewPeriodKind.Month)]
    public void ResultsUseOnlyClosedAccountRowsAndComparableNetChanges(ReviewPeriodKind kind)
    {
        var q = new PeriodReviewQuery(kind, new(2026, 11, 12));
        var pair = PeriodOverviewTests.Example(q);
        var comparison = PeriodReviewComparisonCalculator.Calculate(pair).Comparison!;
        var current = new PeriodCurrentPresentation(comparison, q.LastDate.AddDays(1));
        var row = Assert.Single(current.Results.Page);
        var expected = comparison.Groups.Single(g => g.AccountId.HasValue);
        Assert.Equal("EUR", row.Currency);
        Assert.Equal(pair.Current.ClosedTrades.Count, row.Closed);
        Assert.Equal(expected.Net.Current, row.Net);
        Assert.Equal(expected.Net.Absolute, row.Change);
        Assert.NotNull(row.Change);
        Assert.Equal(0m, row.WinRate);
        if (kind == ReviewPeriodKind.Month)
            Assert.Null(Assert.Single(new PeriodCurrentPresentation(comparison, q.FirstDate).Results.Page).Change);
    }

    internal static PeriodPlanTable Plans(ReviewPeriodKind kind)
    {
        var q = new PeriodReviewQuery(kind, ReviewFixture.Day);
        var key = new TradingPlanKey(ReviewFixture.AccountId, ReviewFixture.Day);
        var planId = Guid.NewGuid();
        var now = ReviewFixture.Now;
        ReviewPlanRevision Revision(int revision) => new(new(planId, revision), key, now, now, now, now, 1, null, now,
            new(TradingPlanSession.London, "Focus on one setup", TradingPlanIntent.Opportunities, [], [], "", "",
                new(), [], TradingPlanChecklist.None), new(key.AccountId, "Primary", "USD", now), [], [], []);
        ReviewPlanTradeComparison Trade(ReviewPlanTiming timing, DailyReviewTradeInclusion inclusion) =>
            new(Guid.NewGuid(), ReviewFixture.AccountId, Guid.NewGuid(), null, key.NewYorkDate, now, inclusion, timing,
                timing == ReviewPlanTiming.AtOrBeforeEntry ? new(planId, 1) : null, ReviewPlanMatch.Unknown,
                ReviewPlanMatch.Unknown, null, null);
        var plan = new ReviewPlanEvidence(q.FirstDate, q.LastDate, null,
            [new(key, planId, ReviewPlanState.ReadyWithDraft, 2, now, "Primary"),
             new(new(ReviewFixture.OtherId, ReviewFixture.Day), Guid.NewGuid(), ReviewPlanState.DraftOnly, null, now, "Secondary"),
             new(TradingPlanKey.AllAccounts(ReviewFixture.Day), null, ReviewPlanState.NoPlan, null, null),
             new(new(ReviewFixture.AccountId, q.FirstDate.AddDays(-1)), Guid.NewGuid(), ReviewPlanState.DraftOnly, null, now)],
            [Revision(1), Revision(2)],
            [Trade(ReviewPlanTiming.AtOrBeforeEntry, DailyReviewTradeInclusion.ClosedOnDate),
             Trade(ReviewPlanTiming.ReadyAfterEntry, DailyReviewTradeInclusion.ClosedOnDate),
             Trade(ReviewPlanTiming.NoReadyRevision, DailyReviewTradeInclusion.OpenActivityOnDate),
             Trade(ReviewPlanTiming.UnknownEntryTime, DailyReviewTradeInclusion.OpenActivityOnDate)]);
        return new(PeriodFixture.Pair(q).Current with { Preparation = plan });
    }

    internal static PeriodRuleTable Rules(ReviewPeriodKind kind)
    {
        var q = new PeriodReviewQuery(kind, ReviewFixture.Day);
        var all = TradingRuleAccountScope.AllAccounts;
        var first = TradingRuleRevision.Create(Guid.NewGuid(), new("Daily risk limit"), q.FromUtc);
        var latest = first.Revise(1, new("Daily risk limit"), q.FromUtc.AddMinutes(1));
        PeriodRuleTargetCoverage Day(int offset, RuleCoverageOutcome outcome) =>
            new(TradingRuleAssessmentTarget.ForNewYorkDay(q.FirstDate.AddDays(offset), all), outcome, false, []);
        var day = new PeriodRuleSummary(latest, PeriodRuleVersionState.CurrentGlobal, TradingRuleTargetKind.NewYorkDay,
            all, PeriodRuleDenominator.CurrentAssessmentOpportunities,
            [Day(0, RuleCoverageOutcome.Compliant), Day(1, RuleCoverageOutcome.ConfirmedViolation),
             Day(2, RuleCoverageOutcome.ConfirmedViolation), Day(3, RuleCoverageOutcome.CannotEvaluate),
             Day(4, RuleCoverageOutcome.NotAssessed), Day(5, RuleCoverageOutcome.NotAssessed), Day(6, RuleCoverageOutcome.NotAssessed)]);
        var historical = day with { Rule = first, VersionState = PeriodRuleVersionState.SupersededGlobal,
            Denominator = PeriodRuleDenominator.RecordedTargetsOnly, Targets = [Day(0, RuleCoverageOutcome.Compliant)] };
        var tradeRule = TradingRuleRevision.Create(Guid.NewGuid(), new("Check the entry signal"), q.FromUtc);
        var target = TradingRuleAssessmentTarget.ForTrade(Guid.NewGuid(), ReviewFixture.AccountId);
        var assessment = TradingRuleAssessment.Record(Guid.NewGuid(), tradeRule, target, TradingRuleAssessmentOutcome.CannotEvaluate,
            TradingRuleAssessmentSource.Manual, TradingRuleAssessmentBasis.RecordedEvidence, TradingRuleEvidenceSufficiency.Missing,
            "Observation was not recorded", [], null, q.FromUtc);
        var trade = new PeriodRuleSummary(tradeRule, PeriodRuleVersionState.CurrentGlobal, TradingRuleTargetKind.Trade,
            TradingRuleAccountScope.ForAccount(ReviewFixture.AccountId), PeriodRuleDenominator.RecordedTargetsOnly,
            [new(target, RuleCoverageOutcome.CannotEvaluate, false, [new(assessment, 1, "Primary", TradingRuleSourceState.Unavailable, [])])]);
        return new(new(PeriodFixture.Pair(q).Current, [day, historical, trade], []));
    }
}
