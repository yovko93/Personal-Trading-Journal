using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Domain.Rules;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.DailyReview.Coaching;
using PersonalTradingJournal.Infrastructure.Storage;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.DailyReview;

public sealed class LargeManualPeriodReviewTests
{
    private const int TradesPerPeriod = 52;
    private const int RuleCount = 20;
    private const int AssessmentCount = 5;
    private const string ExecutionMarker = "synthetic-execution-local-only";

    [Theory]
    [InlineData(2, 135_000, "ChatGPT evidence exceeds 256 KiB")]
    [InlineData(1, 270_000, "record exceeds 256 KiB")]
    [InlineData(1, 100, "could not be verified", PeriodSourceConsistency.IndependentReads)]
    public async Task PreparationExplainsTheActualFailureAndLeavesNoPendingFile(int entries, int size,
        string reason, PeriodSourceConsistency consistency = PeriodSourceConsistency.SingleReadTransaction)
    {
        var q = new PeriodReviewQuery(ReviewPeriodKind.Week, new(2026, 12, 24));
        var journals = Enumerable.Range(0, entries).Select(i => new DailyReviewJournalEvidence(Guid.NewGuid(),
            q.FirstDate.AddDays(i), null, null, DailyJournalAccountState.AllAccounts, new string('x', size),
            new("", "", ""), false, 1, q.FromUtc, q.FromUtc)).ToArray();
        var pair = new PeriodComparisonEvidence(new(PeriodComparisonEvidence.PreviousQuery(q), [], [], [], [], [], []),
            new(q, [], [], journals, [], [], []), consistency);
        await using var db = await ReaderTestDatabase.CreateAsync();
        await using var context = await db.ContextFactory.CreateDbContextAsync();
        var paths = new LocalApplicationPaths(Path.GetDirectoryName(context.Database.GetDbConnection().DataSource)!);
        var service = new ManualReviewService(paths, db.ServiceProvider.GetRequiredService<IDailyReviewEvidenceReader>(),
            new FixedReader(pair), db.ServiceProvider.GetRequiredService<ICoachingAnalysisRepository>(),
            db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<ManualReviewException>(() =>
            service.PrepareAsync(new(ManualReviewKind.Weekly, q.FirstDate, null, "All accounts")));
        Assert.Contains(reason, error.Message);
        Assert.DoesNotContain("xxxxx", error.Message);
        Assert.Null(await service.LoadAsync(ManualReviewKind.Weekly));
    }

    [Theory]
    [InlineData(ManualReviewKind.Weekly)]
    [InlineData(ManualReviewKind.Monthly)]
    public async Task LargeLocalSnapshotPreservesAllTradesAndOnlySharesSelectedExamples(ManualReviewKind kind)
    {
        var date = new DateOnly(2026, 12, 24);
        var query = new PeriodReviewQuery(kind == ManualReviewKind.Weekly ? ReviewPeriodKind.Week : ReviewPeriodKind.Month,
            date, Guid.NewGuid());
        var evidence = Pair(query);
        var direct = PeriodCoachingPacketBuilder.Build(evidence);
        Assert.Equal(CoachingPacketBuildStatus.TooLarge, direct.Status);
        Assert.Equal(PeriodPacketLimit.LocalSnapshot, direct.Limit);

        await using var db = await ReaderTestDatabase.CreateAsync();
        await using var context = await db.ContextFactory.CreateDbContextAsync();
        var paths = new LocalApplicationPaths(Path.GetDirectoryName(context.Database.GetDbConnection().DataSource)!);
        var repository = db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>();
        var reader = new FixedReader(evidence);
        var service = new ManualReviewService(paths, db.ServiceProvider.GetRequiredService<IDailyReviewEvidenceReader>(),
            reader, db.ServiceProvider.GetRequiredService<ICoachingAnalysisRepository>(), repository, TimeProvider.System);

        var draft = await service.PrepareAsync(new(kind, date, query.Scope.AccountId, "Synthetic account"));
        Assert.Equal(query.FirstDate, draft.Request.Date);
        Assert.Equal(1, reader.Calls);
        Assert.Empty(draft.ResponseText);
        Assert.InRange(Encoding.UTF8.GetByteCount(draft.Prompt), 1, ManualReviewDraft.MaximumPromptBytes);
        Assert.DoesNotContain(ExecutionMarker, draft.Prompt);
        using var prepared = JsonDocument.Parse(draft.EvidenceJson);
        var packed = prepared.RootElement.GetProperty("content").GetProperty("sources");
        Assert.True(packed.GetProperty("length").GetInt32() > PeriodCoachingContract.MaximumSnapshotBytes);
        Assert.Equal((0, 0), PeriodSnapshotSources.CurrentJournals(packed));
        var projection = prepared.RootElement.GetProperty("providerProjection");
        var id = ManualReviewTests.PacketId(draft);
        Assert.Equal(id, projection.GetProperty("packetId").GetString());
        Assert.Contains(projection.GetRawText(), draft.Prompt);
        var supplied = projection.GetProperty("sources").EnumerateArray().ToArray();
        foreach (string side in new[] { "current", "previous" })
        {
            var stats = Assert.Single(supplied, s => s.GetProperty("id").GetString() == side + ":statistics");
            Assert.Equal(TradesPerPeriod, stats.GetProperty("content").GetProperty("population").GetProperty("closed").GetInt32());
            Assert.Equal(2, supplied.Count(s => s.GetProperty("period").GetString() == side && s.GetProperty("kind").GetString() == "Trade"));
        }

        // The real reader after restart has no synthetic trades. Validation must use only the frozen packet.
        var resumed = await ManualReviewTests.Service(db);
        Assert.Equal(draft, await resumed.LoadAsync(kind));
        var edited = await resumed.KeepResponseAsync(draft, ManualReviewTests.Response(draft));
        var validation = resumed.Validate(edited);
        Assert.True(validation.Valid, validation.Message);
        Assert.Null(await repository.GetAsync(draft.Id));
        var saved = await resumed.SaveAsync(edited);
        Assert.True(saved.Saved);
        Assert.Equal(saved, await (await ManualReviewTests.Service(db)).LoadAsync(kind));

        var report = Assert.IsType<SavedPeriodReview>(await repository.GetAsync(draft.Id));
        Assert.Equal(ManualReviewContract.ProviderId, report.Summary.Provider);
        Assert.Equal(query.Scope.AccountId, report.Summary.Scope.AccountId);
        Assert.Equal((query.FirstDate, query.LastDate), (report.Summary.FirstDate, report.Summary.LastDate));
        Assert.Equal(id, report.PacketId);
        Assert.Equal(draft.EvidenceJson, report.EvidenceJson);
        using var reopened = JsonDocument.Parse(report.EvidenceJson);
        var sources = PeriodSnapshotSources.Read(reopened.RootElement.GetProperty("content").GetProperty("sources"));
        foreach (var (side, period) in new[] { ("current", evidence.Current), ("previous", evidence.Previous) })
        {
            var local = sources.Where(s => s.Period == side).ToArray();
            var trades = local.Where(s => s.Kind == PeriodCoachingSourceKind.Trade).ToArray();
            Assert.Equal(period.ClosedTrades.Select(t => t.TradeId).Order(),
                trades.Select(s => s.Content.GetProperty("tradeId").GetGuid()).Order());
            Assert.Equal(TradesPerPeriod * 2, local.Count(s => s.Kind == PeriodCoachingSourceKind.Execution));
            Assert.Equal(RuleCount, local.Count(s => s.Kind == PeriodCoachingSourceKind.RuleRevision));
            Assert.Equal(AssessmentCount, local.Count(s => s.Kind == PeriodCoachingSourceKind.Assessment));
            Assert.All(trades, trade => Assert.Contains(ExecutionMarker, trade.Content.GetRawText()));
        }
    }

    private static PeriodComparisonEvidence Pair(PeriodReviewQuery query)
    {
        var previous = PeriodComparisonEvidence.PreviousQuery(query);
        var rules = Enumerable.Range(1, RuleCount).Select(index => TradingRuleRevision.Create(Guid.NewGuid(),
            new TradingRuleDefinition($"Synthetic rule {index}", "Check the plan", "Recorded review"), previous.FromUtc)).ToArray();
        var account = new DailyReviewReference(query.Scope.AccountId!.Value, "Synthetic account", true);
        var instrument = new DailyReviewReference(Guid.NewGuid(), "NQ", true);
        return new(Side(previous), Side(query), PeriodSourceConsistency.SingleReadTransaction);

        PeriodReviewEvidence Side(PeriodReviewQuery q)
        {
            var trades = Enumerable.Range(0, TradesPerPeriod).Select(i =>
            {
                var close = q.FromUtc.AddDays(i % 5).AddHours(12).AddMinutes(i);
                var open = close.AddMinutes(-1);
                return new DailyReviewTradeEvidence(Guid.NewGuid(), account, instrument, null, "USD", 20m, open, close,
                    DailyReviewTradeInclusion.ClosedOnDate,
                    new(1, TradeStatus.Closed, TradeDirection.Long, open, close, 0, 100, 101, 2, 20, 18),
                    [new(Guid.NewGuid(), 1, open, ExecutionSide.Buy, 1, 100, 1, 0, 1, "NQZ6", ExecutionMarker, null),
                     new(Guid.NewGuid(), 2, close, ExecutionSide.Sell, 1, 101, 1, 0, 1, "NQZ6", ExecutionMarker, null)],
                    [], DailyReviewTradeQuality.None, new(ReviewPlaybookState.NoAssociation, []));
            }).ToArray();
            var assessments = trades.Take(AssessmentCount).Select(t => new TradingRuleAssessmentDetails(
                TradingRuleAssessment.Record(Guid.NewGuid(), rules[0], TradingRuleAssessmentTarget.ForTrade(t.TradeId, account.Id),
                    TradingRuleAssessmentOutcome.ConfirmedViolation, TradingRuleAssessmentSource.Manual,
                    TradingRuleAssessmentBasis.UserEnteredViolation, TradingRuleEvidenceSufficiency.Missing,
                    "Synthetic assessment", [], null, q.BeforeUtc), 1, account.Name, TradingRuleSourceState.Available, [])).ToArray();
            return new(q, trades, [], [], rules, assessments, [],
                ReviewPlanEvidence.Build(q.FirstDate, q.LastDate, account.Id, [], [], trades));
        }
    }

    private sealed class FixedReader(PeriodComparisonEvidence pair) : IPeriodComparisonEvidenceReader
    {
        public int Calls { get; private set; }

        public Task<PeriodComparisonEvidenceResult> ReadComparisonAsync(PeriodReviewQuery query, CancellationToken cancellationToken = default)
        {
            Assert.Equal(pair.Current.Query, query);
            Calls++;
            return Task.FromResult(new PeriodComparisonEvidenceResult(PeriodEvidenceStatus.Ready, pair, null));
        }
    }
}
