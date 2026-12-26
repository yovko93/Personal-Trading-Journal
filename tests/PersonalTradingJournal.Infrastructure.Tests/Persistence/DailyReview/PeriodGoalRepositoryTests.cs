using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Domain.Accounts;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.DailyReview;

public sealed class PeriodGoalRepositoryTests
{
    // Both periods start on the same Monday.
    private static readonly DateOnly Day = new(2026, 6, 1);
    private static readonly PeriodReviewQuery Week = new(ReviewPeriodKind.Week, Day);

    [Fact]
    public async Task GoalFollowsNewYorkPeriodAndExactAccountWithoutNeedingTradesOrAnalysis()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var goals = db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>();
        var account = await AddAccount(db);
        var exact = new PeriodReviewQuery(ReviewPeriodKind.Week, Day, account.Id);
        var month = new PeriodReviewQuery(ReviewPeriodKind.Month, Day);
        Assert.Equal(PeriodGoal.Empty, await goals.GetAsync(Week));
        var weekly = await goals.SaveAsync(Week, "  Спазвай плана.  ", 0);
        Assert.Equal(new PeriodGoal("Спазвай плана.", 1), weekly);
        var monthly = await goals.SaveAsync(month, "Check monthly progress", 0);
        var specific = await goals.SaveAsync(exact, "Check account", 0);

        var reader = db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>();
        Assert.Equal(weekly, await reader.GetAsync(new(ReviewPeriodKind.Week, Day.AddDays(6))));
        Assert.Equal(monthly, await reader.GetAsync(new(ReviewPeriodKind.Month, Day.AddDays(29))));
        Assert.Equal(specific, await reader.GetAsync(exact));
        Assert.Equal(PeriodGoal.Empty, await reader.GetAsync(new(ReviewPeriodKind.Week, Day.AddDays(7))));
        Assert.Equal(PeriodGoal.Empty, await reader.GetAsync(new(ReviewPeriodKind.Month, Day.AddMonths(1))));
        Assert.Equal(PeriodGoal.Empty, await reader.GetAsync(new(ReviewPeriodKind.Month, Day, account.Id)));
        Assert.Empty((await db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>().BrowseAsync(new(Week))).Items);
    }

    [Fact]
    public async Task PrivateGoalTextIsExcludedFromAnalysisPromptsAndEvidence()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        await db.ServiceProvider.GetRequiredService<IDailyJournalRepository>().CreateAsync(new(Day, null, "Included observation"));
        var goal = await db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>().SaveAsync(Week, "Private focus", 0);
        var service = ManualReviewTests.Service(db);
        var draft = await service.PrepareAsync(new(ManualReviewKind.Weekly, Day, null, "All accounts"));
        Assert.Contains("Included observation", draft.Prompt);
        Assert.DoesNotContain(goal.Text, draft.Prompt);
        Assert.DoesNotContain(goal.Text, draft.EvidenceJson);
    }

    [Fact]
    public async Task ClearDoesNotPermitAStaleEditorToOverwriteOrRecreateAGoal()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var goals = db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>();
        Assert.Equal(PeriodGoal.Empty, await goals.SaveAsync(Week, " ", 0));
        var first = await goals.SaveAsync(Week, "First", 0);
        Assert.Equal(first, await goals.SaveAsync(Week, "First", first.Revision));
        var second = await goals.SaveAsync(Week, "Second", first.Revision);
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => goals.SaveAsync(Week, "stale", first.Revision));
        var cleared = await goals.SaveAsync(Week, " ", second.Revision);
        Assert.Equal(new PeriodGoal("", 3), cleared);
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => goals.SaveAsync(Week, "stale", 0));
        Assert.Equal(cleared, await goals.GetAsync(Week));
        Assert.Empty((await db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>().BrowseScopesAsync(new(Week))).Items);
        Assert.Equal(new PeriodGoal("New", 4), await goals.SaveAsync(Week, "New", cleared.Revision));
    }

    [Fact]
    public async Task ConcurrentCreatesReportOneConflictAndPreserveTheWinningWrite()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var goals = db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>();
        var writes = new[] { "First", "Second" }.Select(value => Task.Run(() => goals.SaveAsync(Week, value, 0))).ToArray();
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => Task.WhenAll(writes));
        var winner = Assert.Single(writes, write => write.IsCompletedSuccessfully);
        Assert.Equal(await winner, await goals.GetAsync(Week));
    }

    [Fact]
    public async Task InvalidOrCancelledSavesLeaveTheCurrentGoalUntouched()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var goals = db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>();
        var current = await goals.SaveAsync(Week, new string('x', PeriodGoal.MaxLength), 0);
        await Assert.ThrowsAsync<ArgumentException>(() => goals.SaveAsync(Week, current.Text + "x", current.Revision));
        await Assert.ThrowsAsync<ArgumentException>(() => goals.SaveAsync(Week, "a\0b", current.Revision));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => goals.SaveAsync(Week, "a", -1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => goals.SaveAsync(Week, "b", current.Revision, new(true)));
        Assert.Equal(current, await goals.GetAsync(Week));
    }

    [Fact]
    public async Task HistoricalAccountGoalRemainsReadableWhenAnAnalysisOrAccountIsRemoved()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var goals = db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>();
        var reviews = db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>();
        var account = await AddAccount(db);
        var exact = new PeriodReviewQuery(ReviewPeriodKind.Week, Day, account.Id);
        var goal = await goals.SaveAsync(exact, "Log every entry", 0);
        var review = await reviews.SaveAsync(PeriodReviewRepositoryTests.Snapshot(exact, label: "Historical review"));
        Assert.Equal("Historical review", Assert.Single((await reviews.BrowseScopesAsync(new(Week))).Items).AccountDisplayName);
        await reviews.DeleteAsync(review.Summary.Id, true);
        await db.ServiceProvider.GetRequiredService<ITradingAccountDeletionStore>().DeleteAsync(account.Id);
        var scope = Assert.Single((await reviews.BrowseScopesAsync(new(Week))).Items);
        Assert.Equal(account.Id, scope.Scope.AccountId);
        Assert.Equal(account.Name, scope.AccountDisplayName);
        Assert.Equal(goal, await goals.GetAsync(exact));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => goals.SaveAsync(exact, "Changed", goal.Revision));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => goals.SaveAsync(exact, "", goal.Revision));
        var cleared = await goals.ClearHistoricalAsync(exact, goal.Revision);
        Assert.Equal(new PeriodGoal("", goal.Revision + 1), cleared);
        Assert.Equal(cleared, await goals.GetAsync(exact));
        Assert.Empty((await reviews.BrowseScopesAsync(new(Week))).Items);
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => goals.ClearHistoricalAsync(exact, cleared.Revision));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => goals.SaveAsync(exact, "Recreate", cleared.Revision));
        Assert.Equal(PeriodGoal.Empty, await goals.GetAsync(Week));
    }

    [Fact]
    public async Task HistoricalClearRequiresRemovedAccountExistingGoalAndCurrentRevision()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var goals = db.ServiceProvider.GetRequiredService<IPeriodGoalRepository>();
        var account = await AddAccount(db);
        var exact = new PeriodReviewQuery(ReviewPeriodKind.Week, Day, account.Id);
        var missing = new PeriodReviewQuery(ReviewPeriodKind.Month, Day, account.Id);
        var aggregate = await goals.SaveAsync(Week, "Shared", 0);
        var first = await goals.SaveAsync(exact, "Earlier draft", 0);
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => goals.ClearHistoricalAsync(Week, aggregate.Revision));
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => goals.ClearHistoricalAsync(exact, first.Revision));

        var current = await goals.SaveAsync(exact, "Latest draft", first.Revision);
        await db.ServiceProvider.GetRequiredService<ITradingAccountDeletionStore>().DeleteAsync(account.Id);
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => goals.ClearHistoricalAsync(missing, 0));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => goals.SaveAsync(missing, "New", 0));
        await Assert.ThrowsAsync<PeriodGoalConflictException>(() => goals.ClearHistoricalAsync(exact, first.Revision));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => goals.ClearHistoricalAsync(exact, current.Revision, new(true)));
        Assert.Equal(PeriodGoal.Empty, await goals.GetAsync(missing));
        Assert.Equal(current, await goals.GetAsync(exact));
        Assert.Equal(aggregate, await goals.GetAsync(Week));
    }

    private static async Task<TradingAccount> AddAccount(ReaderTestDatabase db)
    {
        var account = new TradingAccount("Personal", TradingAccountType.Personal, null, null, "USD", 0, DateTimeOffset.UtcNow);
        await db.ServiceProvider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        return account;
    }
}
