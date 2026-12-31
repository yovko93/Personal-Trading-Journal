using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Desktop.Tests.Journals;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Rules;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Rules;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Storage;

namespace PersonalTradingJournal.Desktop.Tests.Rules;

public sealed class ManualAssessmentSqliteTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HistoricalDayAssessmentsKeepTheirExactScopeAndAreReadOnlyAfterRestart(bool aggregate)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var account = new TradingAccount("Synthetic assessment account", TradingAccountType.Personal, null, null, "USD", 0, DateTimeOffset.UtcNow.AddDays(-2));
        await db.Provider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        var scope = aggregate ? TradingRuleAccountScope.AllAccounts : TradingRuleAccountScope.ForAccount(account.Id);
        var date = new DateOnly(2026, 11, 1);
        var journal = (await db.Repository.CreateAsync(new(date, aggregate ? null : account.Id, "Synthetic user observation"))).Journal!.Entry;
        var rule = TradingRuleRevision.Create(Guid.NewGuid(), new("Review reflection", "Evaluate the recorded observation", "A saved daily Journal"), DateTimeOffset.UtcNow.AddDays(-1));
        Assert.True(await db.Provider.GetRequiredService<ITradingRuleStore>().TryAppendAsync(rule, 0));
        RuleAssessmentViewModel Create(IServiceProvider services) => new(services.GetRequiredService<IManualRuleAssessmentReader>(), services.GetRequiredService<ITradingRuleReader>(),
            services.GetRequiredService<ITradingRuleStore>(), services.GetRequiredService<ITradingRuleAssessmentStore>(),
            new(services.GetRequiredService<ITradingRuleStore>(), services.GetRequiredService<ITradingRuleAssessmentStore>(), TimeProvider.System), new FakeDialogService { ConfirmationResult = true });
        // Seed the stored format from earlier releases, including an amendment.
        var target = TradingRuleAssessmentTarget.ForNewYorkDay(date, scope);
        var store = db.Provider.GetRequiredService<ITradingRuleAssessmentStore>();
        var recordedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        Guid? prior = null;
        foreach (var outcome in new[] { TradingRuleAssessmentOutcome.CannotEvaluate, TradingRuleAssessmentOutcome.NoViolation, TradingRuleAssessmentOutcome.ConfirmedViolation })
        {
            var entry = TradingRuleAssessment.Record(Guid.NewGuid(), rule, target, outcome, TradingRuleAssessmentSource.Manual,
                TradingRuleAssessmentBasis.RecordedEvidence, outcome == TradingRuleAssessmentOutcome.CannotEvaluate
                    ? TradingRuleEvidenceSufficiency.Missing : TradingRuleEvidenceSufficiency.Sufficient,
                "Recorded reflection", [new(TradingRuleEvidenceKind.Journal, journal.Id, journal.Revision)], prior, recordedAt);
            Assert.True(await store.TryAppendAsync(entry, 1, prior));
            prior = entry.Id;
            recordedAt = recordedAt.AddMinutes(1);
        }
        await using var context = await db.ContextFactory.CreateDbContextAsync();
        var root = Path.GetDirectoryName(Path.GetDirectoryName(context.Database.GetDbConnection().DataSource))!;
        await using var restart = new ServiceCollection().AddPersistence(new LocalApplicationPaths(root)).BuildServiceProvider();
        var fresh = Create(restart); await fresh.OpenAsync(null, rule.RuleId);
        Assert.Equal(3, fresh.History.Count);
        Assert.Equal(prior, fresh.History[0].Details.Assessment.Id);
        Assert.All(fresh.History, row =>
        {
            Assert.Equal(target, row.Details.Assessment.Target);
            Assert.Equal(journal.Id, Assert.Single(row.Details.Evidence).Reference.SourceId);
            Assert.False(row.CanCorrect);
            Assert.False(fresh.OpenTargetCommand.CanExecute(row));
        });
        await fresh.OpenTargetCommand.ExecuteAsync(fresh.History[0]);
        Assert.False(fresh.HasTarget);
        Assert.False(fresh.CanRecord);
        Assert.False(fresh.RunChecksCommand.CanExecute(null));
        await Assert.ThrowsAsync<ArgumentException>(() => fresh.OpenAsync(target));
        Assert.Equal(3, await context.TradingRuleAssessments.CountAsync());
        fresh.Deactivate();
    }
}
