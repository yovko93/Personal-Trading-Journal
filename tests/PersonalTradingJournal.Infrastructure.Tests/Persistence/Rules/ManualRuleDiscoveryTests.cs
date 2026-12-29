using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Rules;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Rules;

public sealed partial class TradingRulePersistenceTests
{
    [Fact]
    public async Task ManualDiscoveryOffersOnlyTheSelectedTradeAndNoDayTargets()
    {
        await using var f = await Fixture.Create();
        var first = await f.Seed();
        await f.Seed("Other", "EUR");
        var exact = await f.Rule(Definition());
        var discovery = f.Get<IManualRuleAssessmentReader>();
        foreach (var scope in new[] { TradingRuleAccountScope.AllAccounts, TradingRuleAccountScope.ForAccount(first.TradingAccountId) })
        {
            var day = TradingRuleAssessmentTarget.ForNewYorkDay(new(2026, 11, 1), scope);
            Assert.False((await discovery.ReadTargetAsync(day)).Available);
            Assert.Empty((await discovery.ReadRulesAsync(day)).Items);
            Assert.Empty(await discovery.ReadEvidenceAsync(day, TradingRuleEvidenceKind.Trade));
            Assert.Empty(await discovery.ReadEvidenceAsync(day, TradingRuleEvidenceKind.Journal));
        }
        var target = TradingRuleAssessmentTarget.ForTrade(first.Id, first.TradingAccountId);
        Assert.True((await discovery.ReadTargetAsync(target)).Available);
        Assert.Equal(exact.RuleId, Assert.Single((await discovery.ReadRulesAsync(target)).Items).Revision.RuleId);
        Assert.Empty(await discovery.ReadEvidenceAsync(target, TradingRuleEvidenceKind.Journal));
        var option = Assert.Single(await discovery.ReadEvidenceAsync(target, TradingRuleEvidenceKind.Trade));
        Assert.Equal(first.Id, option.Reference.SourceId);
        Assert.Contains("Unavailable", option.Description);
        var saved = Assess(exact, target); Assert.True(await f.Assessments.TryAppendAsync(saved, 1, null));
        Assert.True(await f.Rules.TryAppendAsync(exact.Archive(1, Now), 1));
        Assert.Contains((await discovery.ReadRulesAsync(target)).Items, r => r.Revision.RuleId == exact.RuleId && !r.Revision.IsActive);
        await using var db = f.Context(); Assert.Single(await db.TradingRuleAssessments.ToArrayAsync());
    }

    [Theory]
    [InlineData(3, 8, 6, 59, 7, 1)]
    [InlineData(11, 1, 5, 59, 6, 1)]
    [InlineData(11, 1, 3, 59, 4, 1)]
    public async Task ManualSourcePickerMatchesWriterAtNewYorkDstAndMidnight(int month, int date, int eh, int em, int ch, int cm)
    {
        await using var f = await Fixture.Create();
        var trade = await f.Seed(entry: new(2026, month, date, eh, em, 0, TimeSpan.Zero), close: new(2026, month, date, ch, cm, 0, TimeSpan.Zero));
        var target = TradingRuleAssessmentTarget.ForTrade(trade.Id, trade.TradingAccountId);
        var reader = f.Get<IManualRuleAssessmentReader>();
        var option = Assert.Single(await reader.ReadEvidenceAsync(target, TradingRuleEvidenceKind.Trade));
        Assert.Equal(trade.Id, option.Reference.SourceId);
        var rule = await f.Rule(Definition());
        Assert.True(await f.Assessments.TryAppendAsync(Assess(rule, target, null, option.Reference), 1, null));
    }

    [Fact]
    public async Task ManualHistoryBoundedDiscoveryRetainsDeletedTargetsAfterRestartAndCancellationWritesNothing()
    {
        await using var f = await Fixture.Create(); var trade = await f.Seed(); var rule = await f.Rule(Definition());
        var target = TradingRuleAssessmentTarget.ForTrade(trade.Id, trade.TradingAccountId); Guid? previous = null;
        for (int i = 0; i < 20; i++) { var a = Assess(rule, target, previous); Assert.True(await f.Assessments.TryAppendAsync(a, 1, previous)); previous = a.Id; }
        await f.Get<ITradeDeletionStore>().DeleteAsync(trade.Id); await f.Restart();
        var reader = f.Get<IManualRuleAssessmentReader>();
        Assert.False((await reader.ReadTargetAsync(target)).Available);
        var first = await reader.ReadRuleHistoryAsync(rule.RuleId); var second = await reader.ReadRuleHistoryAsync(rule.RuleId, 2);
        Assert.Equal(11, first.Count); Assert.Equal(10, second.Count);
        Assert.Equal(20, first.Take(10).Concat(second).Select(x => x.Assessment.Id).Distinct().Count());
        Assert.All(first.Concat(second), x => Assert.Equal(TradingRuleSourceState.Unavailable, x.TargetState));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadRulesAsync(target, token: new(true)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadEvidenceAsync(target, TradingRuleEvidenceKind.Trade, token: new(true)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadRuleHistoryAsync(rule.RuleId, pageSize: 101));
        await using var db = f.Context(); Assert.Equal(20, await db.TradingRuleAssessments.CountAsync());
    }
}
