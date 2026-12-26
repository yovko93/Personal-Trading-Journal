using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Infrastructure.Backups;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Tests.Persistence;
using PersonalTradingJournal.Infrastructure.Tests.Persistence.DailyReview;
using Fixture = PersonalTradingJournal.Infrastructure.Tests.Backups.BackupArchiveTests.Fixture;

namespace PersonalTradingJournal.Infrastructure.Tests.Backups;

public sealed class SavedPeriodPortabilityTests
{
    [Fact]
    public async Task ClearingRemovedAccountFocusRemovesItsTextAndLabelFromNewExports()
    {
        await using var fixture = await Fixture.Create();
        var account = new TradingAccount("Removed private name", TradingAccountType.Personal, null, null, "USD", 0, DateTimeOffset.UtcNow);
        await fixture.Services.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        var goals = fixture.Services.GetRequiredService<IPeriodGoalRepository>();
        var period = PeriodReviewRepositoryTests.Query(account.Id, ReviewPeriodKind.Month);
        var saved = await goals.SaveAsync(period, "Private monthly goal", 0);
        await fixture.Services.GetRequiredService<ITradingAccountDeletionStore>().DeleteAsync(account.Id);
        var cleared = await goals.ClearHistoricalAsync(period, saved.Revision);

        string path = Path.Combine(fixture.Root, "cleared-export");
        Assert.True((await fixture.Services.GetRequiredService<IPortableExportService>().CreateAsync(path)).Succeeded);
        string json = await File.ReadAllTextAsync(Path.Combine(path, PortableExportContract.DataFile));
        Assert.DoesNotContain(saved.Text, json);
        Assert.DoesNotContain(account.Name, json);
        using var export = JsonDocument.Parse(json);
        var row = Assert.Single(export.RootElement.GetProperty("tables").GetProperty("periodGoals").EnumerateArray());
        Assert.Equal(account.Id, row.GetProperty("accountId").GetGuid());
        Assert.Equal(cleared.Revision, row.GetProperty("revision").GetInt64());
        Assert.Equal("", row.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("accountDisplayName").ValueKind);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task PeriodBackupPreflightOfflineRestoreRecoveryAndExportPreserveExactSnapshots(bool interrupted)
    {
        await using var source = await Fixture.Create(); await source.Add("synthetic.png");
        var store = source.Services.GetRequiredService<IPeriodReviewRepository>(); var account = Guid.NewGuid();
        var week = await store.SaveAsync(PeriodReviewRepositoryTests.Snapshot(PeriodReviewRepositoryTests.Query(account)));
        var month = await store.SaveAsync(PeriodReviewRepositoryTests.Snapshot(PeriodReviewRepositoryTests.Query(null, ReviewPeriodKind.Month)));
        var period = PeriodReviewRepositoryTests.Query(null, ReviewPeriodKind.Month);
        var goal = await source.Services.GetRequiredService<IPeriodGoalRepository>().SaveAsync(period, "Цел за месеца", 0);
        Assert.True((await source.Service().CreateAsync(source.Output)).Succeeded);
        var preflight = await new RestorePreflightService().InspectAsync(source.Output, source.Root);
        Assert.True(preflight.Validated, preflight.ToString()); Assert.Equal(2, preflight.Summary!.PeriodAnalysisCount);
        Assert.Equal(2, preflight.Summary.AnalysisCount); Assert.Equal(0, preflight.Summary.DailyAnalysisCount);
        string export = Path.Combine(source.Root, "synthetic-export");
        Assert.True((await source.Services.GetRequiredService<IPortableExportService>().CreateAsync(export)).Succeeded);
        using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(export, "journal.json"))))
        {
            var root = document.RootElement; Assert.Equal(PortableExportContract.Version, root.GetProperty("version").GetInt32());
            Assert.False(root.GetProperty("restorableBackup").GetBoolean()); Assert.Equal("metadata-only", root.GetProperty("screenshotContent").GetString());
            var rows = root.GetProperty("tables").GetProperty("periodReviews"); Assert.Equal(2, rows.GetArrayLength());
            var exportedGoal = Assert.Single(root.GetProperty("tables").GetProperty("periodGoals").EnumerateArray());
            Assert.Equal(goal.Text, exportedGoal.GetProperty("text").GetString());
            Assert.Equal(goal.Revision, exportedGoal.GetProperty("revision").GetInt64());
            Assert.Equal((int)period.Kind, exportedGoal.GetProperty("kind").GetInt32());
            Assert.Equal(period.FirstDate.ToString("yyyy-MM-dd"), exportedGoal.GetProperty("firstDateNewYork").GetString());
            Assert.Equal(JsonValueKind.Null, exportedGoal.GetProperty("accountId").ValueKind);
            foreach (var r in rows.EnumerateArray())
            {
                var expected = r.GetProperty("id").GetGuid() == week.Summary.Id ? week : month;
                Assert.Equal(expected.EvidenceJson, r.GetProperty("evidenceJson").GetString()); Assert.Equal(expected.ResponseJson, r.GetProperty("responseJson").GetString());
                Assert.Equal(expected.Summary.FirstDate.ToString("yyyy-MM-dd"), r.GetProperty("firstDateNewYork").GetString());
                Assert.Equal(expected.Summary.FromUtc, DateTimeOffset.Parse(r.GetProperty("fromUtc").GetString()!));
                Assert.Equal(expected.Summary.Scope.AccountId?.ToString(), r.GetProperty("accountId").ValueKind == JsonValueKind.Null ? null : r.GetProperty("accountId").GetString()!.ToLowerInvariant());
            }
        }
        Assert.Equal(5, Directory.GetFiles(export, "*.csv").Length);
        await using var target = await Fixture.Create();
        var original = await target.Services.GetRequiredService<IPeriodReviewRepository>().SaveAsync(PeriodReviewRepositoryTests.Snapshot());
        await target.Services.DisposeAsync(); JournalDataSession.ClearOwnedPools(target.Paths);
        var request = new JournalRestoreRequest(source.Output, preflight.Summary.ArchiveSha256);
        JournalRestoreResult outcome;
        if (interrupted)
        {
            await Assert.ThrowsAsync<RestoreInterruption>(() => new JournalRestoreService(target.Paths, (phase, _) =>
            { if (phase == JournalRestorePhase.IncomingInstalled) throw new RestoreInterruption(); }).RestoreAsync(request));
            outcome = await new JournalRestoreService(target.Paths).RecoverInterruptedAsync();
            Assert.Equal(JournalRestoreStatus.RecoveredOriginal, outcome.Status);
        }
        else
        {
            outcome = await new JournalRestoreService(target.Paths).RestoreAsync(request);
            Assert.Equal(JournalRestoreStatus.Restored, outcome.Status);
        }
        Assert.NotNull(outcome.RecoveryArchivePath);
        var recovery = await new RestorePreflightService().InspectAsync(outcome.RecoveryArchivePath!, target.Root);
        Assert.True(recovery.Validated, recovery.ToString()); Assert.Equal(1, recovery.Summary!.PeriodAnalysisCount);
        await using var fresh = new ServiceCollection().AddPersistence(target.Paths).BuildServiceProvider();
        var restored = fresh.GetRequiredService<IPeriodReviewRepository>();
        Assert.Equal(interrupted ? PeriodGoal.Empty : goal, await fresh.GetRequiredService<IPeriodGoalRepository>().GetAsync(period));
        if (interrupted)
        {
            Assert.Equal(original, await restored.GetAsync(original.Summary.Id)); Assert.Null(await restored.GetAsync(week.Summary.Id));
        }
        else
        {
            Assert.Equal(week, await restored.GetAsync(week.Summary.Id)); Assert.Equal(month, await restored.GetAsync(month.Summary.Id));
            Assert.Null(await restored.GetAsync(original.Summary.Id));
            Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(Path.Combine(target.Paths.ScreenshotsDirectory, "synthetic.png")));
        }
        Assert.False(File.Exists(JournalDataSession.StatePath(target.Paths)));
        await fresh.DisposeAsync(); SqliteTestPoolCleanup.ClearPersistencePools(target.Paths.DatabasePath);
    }
}
