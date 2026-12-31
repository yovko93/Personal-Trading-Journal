using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Common.Storage;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.DailyReview;

public sealed class ManualReviewDeletionTests
{
    private static readonly DateOnly Day = new(2026, 10, 2);

    [Theory]
    [InlineData(ManualReviewKind.Daily)]
    [InlineData(ManualReviewKind.Weekly)]
    [InlineData(ManualReviewKind.Monthly)]
    public async Task DeletingReportClearsItsSavedCopyAcrossRestartOnly(ManualReviewKind kind)
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var saved = await Save(db, kind);
        var otherKind = kind == ManualReviewKind.Daily ? ManualReviewKind.Weekly : ManualReviewKind.Daily;
        var other = await ManualReviewTests.Service(db).PrepareAsync(new(otherKind, Day, null, "All accounts"));
        Assert.True(File.Exists(PathFor(db, kind, ".json")));

        Assert.True(await Delete(db, saved));

        var restarted = ManualReviewTests.Service(db);
        Assert.False(await Exists(db, saved));
        Assert.False(File.Exists(PathFor(db, kind, ".json")));
        Assert.Null(await restarted.LoadAsync(kind));
        Assert.Equal(other, await restarted.LoadAsync(otherKind));
    }

    [Theory]
    [InlineData(ManualReviewKind.Daily)]
    [InlineData(ManualReviewKind.Weekly)]
    [InlineData(ManualReviewKind.Monthly)]
    public async Task ClearingTheCopyKeepsHistoryAndDeletingHistoryKeepsAnotherDraft(ManualReviewKind kind)
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var saved = await Save(db, kind);
        var service = ManualReviewTests.Service(db);
        await Assert.ThrowsAsync<ManualReviewException>(() => service.DiscardAsync(saved with { Revision = saved.Revision - 1 }));
        Assert.Equal(saved, await service.LoadAsync(kind));
        await service.DiscardAsync(saved);
        Assert.True(await Exists(db, saved));
        Assert.Null(await service.LoadAsync(kind));
        var pending = await service.PrepareAsync(saved.Request);
        pending = await service.KeepResponseAsync(pending, "Unrelated private draft");

        Assert.True(await Delete(db, saved));
        Assert.Equal(pending, await ManualReviewTests.Service(db).LoadAsync(kind));
    }

    [Theory]
    [InlineData(ManualReviewKind.Daily)]
    [InlineData(ManualReviewKind.Weekly)]
    [InlineData(ManualReviewKind.Monthly)]
    public async Task LockedWorkingCopyRollsBackHistoryDeletionAndAllowsRetry(ManualReviewKind kind)
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var saved = await Save(db, kind);
        using (new FileStream(PathFor(db, kind, ".lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Assert.ThrowsAsync<ManualReviewException>(() => Delete(db, saved));

        Assert.True(await Exists(db, saved));
        Assert.Equal(saved, await ManualReviewTests.Service(db).LoadAsync(kind));
        Assert.True(await Delete(db, saved));
    }

    [Fact]
    public async Task UnconfirmedDeletionAndUnreadableCopyKeepTheReport()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var saved = await Save(db, ManualReviewKind.Monthly);
        var history = db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>();
        Assert.Equal(PeriodReviewDeleteStatus.NotConfirmed, await history.DeleteAsync(saved.Id, false));
        Assert.Equal(saved, await ManualReviewTests.Service(db).LoadAsync(saved.Request.Kind));
        var file = PathFor(db, saved.Request.Kind, ".json");
        await File.WriteAllTextAsync(file, "{}");
        await Assert.ThrowsAsync<ManualReviewException>(() => Delete(db, saved));
        Assert.True(await Exists(db, saved));
        Assert.Equal("{}", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task InterruptedSaveRequiresReconciliationBeforeRemoval()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var pending = await Save(db, ManualReviewKind.Weekly, interrupted: true);
        await Assert.ThrowsAsync<ManualReviewException>(() => Delete(db, pending));
        Assert.True(await Exists(db, pending));

        var service = ManualReviewTests.Service(db);
        Assert.Equal(pending, await service.LoadAsync(pending.Request.Kind));
        var saved = await service.SaveAsync(pending);
        Assert.True(await Delete(db, saved));
        Assert.Null(await service.LoadAsync(pending.Request.Kind));
    }

    private static string PathFor(ReaderTestDatabase db, ManualReviewKind kind, string suffix) =>
        Path.Combine(db.ServiceProvider.GetRequiredService<IApplicationPaths>().DataDirectory, "pending-review-prompts", kind + suffix);

    private static async Task<ManualReviewDraft> Save(ReaderTestDatabase db, ManualReviewKind kind, bool interrupted = false)
    {
        await db.ServiceProvider.GetRequiredService<IDailyJournalRepository>().CreateAsync(new(Day, null, "Synthetic data"));
        var service = ManualReviewTests.Service(db, failAfterCommit: interrupted);
        var draft = await service.PrepareAsync(new(kind, Day, null, "All accounts"));
        draft = await service.KeepResponseAsync(draft, ManualReviewTests.Response(draft));
        if (!interrupted) return await service.SaveAsync(draft);
        await Assert.ThrowsAsync<IOException>(() => service.SaveAsync(draft));
        return draft;
    }

    private static async Task<bool> Exists(ReaderTestDatabase db, ManualReviewDraft draft) =>
        draft.Request.Kind == ManualReviewKind.Daily
            ? await db.ServiceProvider.GetRequiredService<ICoachingAnalysisRepository>().GetAsync(draft.Id) is not null
            : await db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>().GetAsync(draft.Id) is not null;

    private static async Task<bool> Delete(ReaderTestDatabase db, ManualReviewDraft draft) =>
        draft.Request.Kind == ManualReviewKind.Daily
            ? await db.ServiceProvider.GetRequiredService<ICoachingAnalysisRepository>().DeleteAsync(draft.Id)
            : await db.ServiceProvider.GetRequiredService<IPeriodReviewRepository>().DeleteAsync(draft.Id, true) == PeriodReviewDeleteStatus.Deleted;
}
