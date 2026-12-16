using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Rules;
using PersonalTradingJournal.Domain.Setups;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Rules;

public sealed partial class TradingRulePersistenceTests
{
    [Fact]
    public async Task OptionalDescriptionMigrationPreservesEstablishedTradeEvidenceFingerprint()
    {
        await using var f = await Fixture.Create(); var trade = await f.Seed();
        var rule = await f.Rule(Definition());
        var assessment = Assess(rule, TradingRuleAssessmentTarget.ForTrade(trade.Id, trade.TradingAccountId), null,
            new TradingRuleEvidenceReference(TradingRuleEvidenceKind.Trade, trade.Id));
        Assert.True(await f.Assessments.TryAppendAsync(assessment, 1, null));
        await using var db = f.Context();
        var row = await db.Trades.SingleAsync(t => t.Id == trade.Id);
        var executions = await db.TradeExecutions.Where(e => e.TradeId == trade.Id)
            .OrderBy(e => e.Sequence).ThenBy(e => e.Id).ToArrayAsync();
        // Independently reconstruct the persisted pre-Description JSON shape and ordering.
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            Trade = new { row.Id, row.TradingAccountId, row.InstrumentId, row.PricingPointValue,
                row.PricingCurrency, row.TradingSetupId, row.CreatedAtUtc, row.UpdatedAtUtc },
            Executions = executions
        }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var previousFingerprint = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        Assert.Equal(previousFingerprint, (await db.TradingRuleAssessments.SingleAsync()).TargetFingerprint);
        Assert.Equal(TradingRuleSourceState.Available, (await f.Reader.ReadAssessmentAsync(assessment.Id))!.TargetState);
    }

    [Fact]
    public async Task RecordedPassSurvivesRestartAndAutomaticSourceRequiresExplicitEligibility()
    {
        await using var f = await Fixture.Create(); var trade = await f.Seed(); var rule = await f.Rule(Definition());
        var target = TradingRuleAssessmentTarget.ForTrade(trade.Id, trade.TradingAccountId);
        TradingRuleAssessment Candidate(TradingRuleAssessmentSource source) => TradingRuleAssessment.Record(Guid.NewGuid(), rule, target,
            TradingRuleAssessmentOutcome.NoViolation, source, TradingRuleAssessmentBasis.RecordedEvidence,
            TradingRuleEvidenceSufficiency.Sufficient, "Execution facts were manually evaluated for this entry criterion.",
            [new(TradingRuleEvidenceKind.Execution, trade.Executions[0].Id)], null, Now.AddDays(1));
        Assert.False(await f.Assessments.TryAppendAsync(Candidate(TradingRuleAssessmentSource.AutomaticCandidate), 1, null));
        var manual = Candidate(TradingRuleAssessmentSource.Manual);
        Assert.True(await f.Assessments.TryAppendAsync(manual, 1, null)); await f.Restart();
        Assert.Equal(TradingRuleAssessmentOutcome.NoViolation, (await f.Reader.ReadAssessmentAsync(manual.Id))!.Assessment.Outcome);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Assessments.TryAppendAsync(manual, 1, null, cancelled.Token));
    }

    [Theory]
    [InlineData(3, 8, 6, 59, 7, 1)]
    [InlineData(11, 1, 5, 59, 6, 1)]
    [InlineData(11, 1, 3, 59, 4, 1)]
    public async Task DayReferencesUseNewYorkClosureDateAcrossDstAndMidnight(int month, int day,
        int entryHour, int entryMinute, int closeHour, int closeMinute)
    {
        await using var f = await Fixture.Create();
        var date = new DateOnly(2026, month, day);
        var trade = await f.Seed(entry: new(2026, month, day, entryHour, entryMinute, 0, TimeSpan.Zero),
            close: new(2026, month, day, closeHour, closeMinute, 0, TimeSpan.Zero));
        var rule = await f.Rule(Definition(applicability: TradingRuleApplicability.NewYorkDay));
        var source = new TradingRuleEvidenceReference(TradingRuleEvidenceKind.Trade, trade.Id);
        var good = Assess(rule, TradingRuleAssessmentTarget.ForNewYorkDay(date, TradingRuleAccountScope.AllAccounts), null, source);
        Assert.True(await f.Assessments.TryAppendAsync(good, 1, null));
        var wrong = Assess(rule, TradingRuleAssessmentTarget.ForNewYorkDay(date.AddDays(-1), TradingRuleAccountScope.AllAccounts), null, source);
        Assert.False(await f.Assessments.TryAppendAsync(wrong, 1, null));
        Assert.Equal(date, Assert.Single((await f.Reader.ReadAssessmentAsync(good.Id))!.Evidence).NewYorkDate);
    }

    [Fact]
    public async Task AggregateDayRetainsMultipleCurrenciesAndNullJournalWhileExactScopeRejectsOtherSources()
    {
        await using var f = await Fixture.Create(); var usd = await f.Seed(); var eur = await f.Seed("EUR", "EUR");
        var day = new DateOnly(2026, 11, 1);
        var journal = (await f.Get<IDailyJournalRepository>().CreateAsync(new(day, null, "Synthetic aggregate observation"))).Journal!.Entry;
        var rule = await f.Rule(Definition(applicability: TradingRuleApplicability.NewYorkDay));
        var refs = new TradingRuleEvidenceReference[] { new(TradingRuleEvidenceKind.Trade, usd.Id),
            new(TradingRuleEvidenceKind.Trade, eur.Id), new(TradingRuleEvidenceKind.Journal, journal.Id, journal.Revision) };
        var aggregate = Assess(rule, TradingRuleAssessmentTarget.ForNewYorkDay(day, TradingRuleAccountScope.AllAccounts), null, refs);
        Assert.True(await f.Assessments.TryAppendAsync(aggregate, 1, null));
        var read = (await f.Reader.ReadAssessmentAsync(aggregate.Id))!;
        Assert.Equal(new string?[] { "USD", "EUR", null }, read.Evidence.Select(e => e.Currency));
        Assert.Null(read.Evidence[2].AccountId);
        Assert.Equal(TradingRuleEvidenceSufficiency.Missing, read.Assessment.EvidenceSufficiency);
        var exact = Assess(rule, TradingRuleAssessmentTarget.ForNewYorkDay(day, TradingRuleAccountScope.ForAccount(usd.TradingAccountId)), null, refs);
        Assert.False(await f.Assessments.TryAppendAsync(exact, 1, null));
        var unknown = Assess(rule, aggregate.Target, aggregate.Id, new TradingRuleEvidenceReference(TradingRuleEvidenceKind.Trade, Guid.NewGuid()));
        Assert.False(await f.Assessments.TryAppendAsync(unknown, 1, aggregate.Id));
        await using var db = f.Context(); Assert.Single(await db.TradingRuleAssessments.ToArrayAsync());
        Assert.Null((await db.TradeExecutions.OrderBy(e => e.Sequence).FirstAsync()).Commission);
    }

    [Fact]
    public async Task SourceEditMoveAndDeleteAreReportedWithoutRewritingAssessment()
    {
        await using var f = await Fixture.Create(); var trade = await f.Seed(); var other = await f.Seed("Other");
        var rule = await f.Rule(Definition()); var target = TradingRuleAssessmentTarget.ForTrade(trade.Id, trade.TradingAccountId);
        var assessment = Assess(rule, target, null, new TradingRuleEvidenceReference(TradingRuleEvidenceKind.Trade, trade.Id));
        Assert.True(await f.Assessments.TryAppendAsync(assessment, 1, null));
        await using (var db = f.Context())
            await db.Trades.Where(t => t.Id == trade.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.TradingAccountId, other.TradingAccountId));
        var read = (await f.Reader.ReadAssessmentAsync(assessment.Id))!;
        Assert.Equal(TradingRuleSourceState.Changed, read.TargetState);
        Assert.Equal(TradingRuleSourceState.Changed, Assert.Single(read.Evidence).State);
        Assert.Equal(trade.TradingAccountId, read.Assessment.Target.AccountScope.AccountId);
        Assert.Equal(trade.TradingAccountId, read.Evidence[0].AccountId);
        Assert.False(await f.Assessments.TryAppendAsync(Assess(rule, target, assessment.Id), 1, assessment.Id));
    }

    [Fact]
    public async Task DayAssessmentRemainsReadableWithoutRetainingOrRetargetingEarlierJournalContent()
    {
        await using var f = await Fixture.Create(); var date = new DateOnly(2026, 11, 1);
        var rule = await f.Rule(Definition(applicability: TradingRuleApplicability.NewYorkDay));
        var target = TradingRuleAssessmentTarget.ForNewYorkDay(date, TradingRuleAccountScope.AllAccounts);
        Assert.Null(await f.Assessments.GetLatestAsync(rule.RuleId, target)); // Not assessed is absence.
        var repository = f.Get<IDailyJournalRepository>();
        var journal = (await repository.CreateAsync(new(date, null, "Synthetic"))).Journal!.Entry;
        var original = new TradingRuleEvidenceReference(TradingRuleEvidenceKind.Journal, journal.Id, journal.Revision);
        var assessment = Assess(rule, target, null, original);
        Assert.True(await f.Assessments.TryAppendAsync(assessment, 1, null));
        Assert.Equal(TradingRuleSourceState.Available, Assert.Single((await f.Reader.ReadAssessmentAsync(assessment.Id))!.Evidence).State);

        var edited = (await repository.UpdateAsync(new(journal.Id, journal.Revision, "New text"))).Journal!.Entry;
        var earlier = (await f.Reader.ReadAssessmentAsync(assessment.Id))!;
        Assert.Equal(original, Assert.Single(earlier.Evidence).Reference);
        Assert.Equal(TradingRuleSourceState.Unavailable, earlier.Evidence[0].State);
        Assert.Equal(assessment.Explanation, earlier.Assessment.Explanation);
        Assert.False(await f.Assessments.TryAppendAsync(Assess(rule, target, assessment.Id, original), 1, assessment.Id));

        var current = new TradingRuleEvidenceReference(TradingRuleEvidenceKind.Journal, edited.Id, edited.Revision);
        var correction = Assess(rule, target, assessment.Id, current);
        Assert.True(await f.Assessments.TryAppendAsync(correction, 1, assessment.Id));
        Assert.Equal(TradingRuleSourceState.Available, Assert.Single((await f.Reader.ReadAssessmentAsync(correction.Id))!.Evidence).State);
        Assert.Equal(DailyJournalWriteStatus.Deleted, (await repository.DeleteAsync(new(edited.Id, edited.Revision))).Status);
        Assert.Equal(TradingRuleSourceState.Unavailable, Assert.Single((await f.Reader.ReadAssessmentAsync(correction.Id))!.Evidence).State);
        Assert.Equal(original, Assert.Single((await f.Reader.ReadAssessmentAsync(assessment.Id))!.Evidence).Reference);
        Assert.Equal(current, Assert.Single((await f.Assessments.GetLatestAsync(rule.RuleId, target))!.EvidenceReferences));
        await using var db = f.Context(); Assert.Empty(await db.Trades.ToArrayAsync());
    }
}
