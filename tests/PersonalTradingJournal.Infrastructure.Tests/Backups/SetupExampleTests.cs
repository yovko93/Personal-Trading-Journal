using System.Collections.Immutable;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Domain.Setups;
using PersonalTradingJournal.Infrastructure.Backups;
using Fixture = PersonalTradingJournal.Infrastructure.Tests.Persistence.TradingPlans.TradingPlanPersistenceTests.Fixture;

namespace PersonalTradingJournal.Infrastructure.Tests.Backups;

public sealed class SetupExampleTests
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task OriginalsAndOptionalTimeframesRoundTripAndDeletionChecksEveryOwner()
    {
        await using var f = await Fixture.Create();
        var store = f.Get<ISetupExampleStore>();
        var first = await store.AddAsync(f.Setup.Id, "entry.png", Png, " 5 min ", default);
        var second = await store.AddAsync(f.Setup.Id, "exit.png", Png, null, default);
        Assert.Equal(2, (await store.ListAsync(f.Setup.Id, default)).Count);
        string archive = Path.Combine(f.Root, "examples.ptjbackup");
        Assert.True((await f.Get<IBackupArchiveService>().CreateAsync(archive)).Succeeded);
        await using var target = await Fixture.Create();
        var check = await new RestorePreflightService().InspectAsync(archive, target.Root);
        Assert.True(check.Validated, check.ToString());
        string damaged = Path.Combine(f.Root, "damaged.ptjbackup");
        File.Copy(archive, damaged);
        using (var zip = ZipFile.Open(damaged, ZipArchiveMode.Update))
        {
            using var stream = zip.GetEntry(BackupArchiveContract.ScreenshotsPrefix + first.File.StorageKey)!.Open();
            stream.WriteByte(0);
        }
        Assert.False((await new RestorePreflightService().InspectAsync(damaged, target.Root)).Validated);
        await target.Stop();
        var restored = await new JournalRestoreService(target.Paths).RestoreAsync(new(archive, check.Summary!.ArchiveSha256));
        Assert.Equal(JournalRestoreStatus.Restored, restored.Status);
        await target.Restart();
        var examples = target.Get<ISetupExampleStore>();
        var rows = await examples.ListAsync(f.Setup.Id, default);
        Assert.Equal(new[]{ first, second }, rows);
        var files = target.Get<IPlaybookImageStorage>();
        Assert.Equal(Png, await files.ReadAsync(first.File));
        Assert.Equal(Png, await files.ReadAsync(second.File));
        Assert.Equal("5 min", first.Timeframe);
        Assert.Null(second.Timeframe);

        // A second Setup retains the same original. Deleting its first owner must keep it readable.
        var other = new TradingSetup("Independent", null, f.Now);
        await target.Get<ITradingSetupStore>().AddAsync(other);
        await using (var db = target.Context())
        {
            db.SetupExamples.Add(new() { Id = Guid.NewGuid(), SetupId = other.Id, FileName = first.File.FileName,
                StorageKey = first.File.StorageKey, SizeBytes = first.File.SizeBytes, Sha256 = first.File.Sha256 });
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => examples.RemoveAsync(other.Id, first.Id, default));
        await examples.RemoveAsync(f.Setup.Id, first.Id, default);
        Assert.Equal(Png, await files.ReadAsync(first.File));
        var delete = target.Get<ITradingSetupDeletionStore>();
        await delete.DeleteAsync(other.Id);
        Assert.False(File.Exists(Path.Combine(target.Paths.ScreenshotsDirectory, first.File.StorageKey)));
        Assert.Equal(Png, await files.ReadAsync(second.File));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreatePersistsSetupAndOptionalExamplesTogether(bool withExamples)
    {
        await using var f = await Fixture.Create();
        var create = new CreateTradingSetupUseCase(f.Get<ITradingSetupStore>(), f.Get<ITradingSetupNameChecker>(),
            TimeProvider.System, f.Get<ISetupExampleStore>());
        NewSetupExample[] images = withExamples ? [new("entry.png", Png, " 5 min "), new("exit.png", Png, null)] : [];
        var id = await create.ExecuteAsync(new("Retest", "New pattern", images));
        Assert.Equal("Retest", (await f.Get<ITradingSetupStore>().GetByIdAsync(id))!.Name);
        var saved = await f.Get<ISetupExampleStore>().ListAsync(id, default);
        Assert.Equal(images.Length, saved.Count);
        if (withExamples)
        {
            Assert.Equal("5 min", saved.Single(x => x.File.FileName == "entry.png").Timeframe);
            Assert.Null(saved.Single(x => x.File.FileName == "exit.png").Timeframe);
        }
        foreach (var image in saved)
            Assert.Equal(Png, await f.Get<IPlaybookImageStorage>().ReadAsync(image.File));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedSecondFileOrDatabaseWriteRemovesOnlyPreparedFiles(bool failDatabase)
    {
        await using var f = await Fixture.Create();
        var store = f.Get<ISetupExampleStore>();
        var existing = await store.AddAsync(f.Setup.Id, "existing.png", Png, null, default);
        // A distinct name reaches the primary-key constraint after the transactional name check.
        var setup = failDatabase
            ? TradingSetup.Rehydrate(f.Setup.Id, "Conflicting ID", null, true, f.Now, f.Now)
            : new TradingSetup("Unsaved", null, f.Now);
        NewSetupExample[] images = [new("first.png", Png, null), new(failDatabase ? "second.png" : "../invalid.png", Png, "1h")];
        if (failDatabase)
            await Assert.ThrowsAsync<DbUpdateException>(() => store.CreateWithExamplesAsync(setup, images, default));
        else
            await Assert.ThrowsAsync<ArgumentException>(() => store.CreateWithExamplesAsync(setup, images, default));
        await using var db = f.Context();
        Assert.Equal(f.Setup.Id, (await db.TradingSetups.SingleAsync()).Id);
        Assert.Equal(existing.Id, (await db.SetupExamples.SingleAsync()).Id);
        Assert.Equal(existing.File.StorageKey, Path.GetFileName(Assert.Single(Directory.GetFiles(f.Paths.ScreenshotsDirectory))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditCommitsFieldsImagesAndTimeframesTogetherAndReclaimsOnlyUnusedFiles(bool rejectSave)
    {
        await using var f = await Fixture.Create();
        var store = f.Get<ISetupExampleStore>();
        var original = await store.AddAsync(f.Setup.Id, "old.png", Png, "1m", default);
        var retained = await store.AddAsync(f.Setup.Id, "keep.png", Png, null, default);
        var other = new TradingSetup("Other setup", null, f.Now);
        await f.Get<ITradingSetupStore>().AddAsync(other);
        await using (var db = f.Context())
        {
            db.SetupExamples.Add(new() { Id = Guid.NewGuid(), SetupId = other.Id, FileName = original.File.FileName,
                StorageKey = original.File.StorageKey, SizeBytes = original.File.SizeBytes, Sha256 = original.File.Sha256 });
            await db.SaveChangesAsync();
            if (rejectSave)
                await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER reject_edit BEFORE UPDATE ON TradingSetups BEGIN SELECT RAISE(ABORT, 'synthetic rejection'); END");
        }
        var update = new UpdateTradingSetupUseCase(f.Get<ITradingSetupStore>(), f.Get<ITradingSetupNameChecker>(), TimeProvider.System, store);
        var command = new UpdateTradingSetupCommand(f.Setup.Id, "Edited", "New description", new(
            [new("new.png", Png, null)], [new(original.Id, "1m", null, true), new(retained.Id, null, " 5m ", false)]));
        if (rejectSave)
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => update.ExecuteAsync(command));
            Assert.Equal(f.Setup.Name, (await f.Get<ITradingSetupStore>().GetByIdAsync(f.Setup.Id))!.Name);
            Assert.Equal(new[] { original, retained }, await store.ListAsync(f.Setup.Id, default));
            Assert.Equal(2, Directory.GetFiles(f.Paths.ScreenshotsDirectory).Length);
        }
        else
        {
            var result = await update.ExecuteAsync(command);
            Assert.True(result.CleanupComplete);
            Assert.Equal("Edited", (await f.Get<ITradingSetupStore>().GetByIdAsync(f.Setup.Id))!.Name);
            var rows = await store.ListAsync(f.Setup.Id, default);
            Assert.Equal(2, rows.Count);
            Assert.Equal("5m", rows.Single(item => item.Id == retained.Id).Timeframe);
            Assert.Null(rows.Single(item => item.File.FileName == "new.png").Timeframe);
            Assert.DoesNotContain(rows, item => item.Id == original.Id);
        }
        Assert.Equal(Png, await f.Get<IPlaybookImageStorage>().ReadAsync(original.File));
        Assert.Equal(Png, await f.Get<IPlaybookImageStorage>().ReadAsync(retained.File));
    }

    [Fact]
    public async Task CancellationAfterFirstCopyRollsBackCreateAndReclaimsItsFile()
    {
        await using var f = await Fixture.Create();
        using var cancel = new CancellationTokenSource();
        var files = new CancelAfterCopy(f.Get<IPlaybookImageStorage>(), cancel);
        var store = new Infrastructure.Setups.SetupExampleStore(f.Get<IDbContextFactory<Infrastructure.Persistence.JournalDbContext>>(), files);
        var setup = new TradingSetup("Cancelled", null, f.Now);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.CreateWithExamplesAsync(setup,
            [new("first.png", Png, null), new("second.png", Png, null)], cancel.Token));
        Assert.Empty(Directory.GetFiles(f.Paths.ScreenshotsDirectory));
        await using var db = f.Context();
        Assert.False(await db.TradingSetups.AnyAsync(row => row.Id == setup.Id));
        Assert.Empty(await db.SetupExamples.ToListAsync());
    }

    private sealed class CancelAfterCopy(IPlaybookImageStorage files, CancellationTokenSource cancel) : IPlaybookImageStorage
    {
        public async Task<PlaybookExampleImage> StoreAsync(string name, ReadOnlyMemory<byte> bytes, CancellationToken token)
        {
            var image = await files.StoreAsync(name, bytes, token);
            cancel.Cancel();
            return image;
        }
        public Task<byte[]> ReadAsync(PlaybookExampleImage image, CancellationToken token) => files.ReadAsync(image, token);
        public Task DeleteUnreferencedAsync(string key, CancellationToken token) => files.DeleteUnreferencedAsync(key, token);
    }

    [Fact]
    public async Task FailedFileCopyOrForeignKeyInsertPublishesNeitherMetadataNorBytes()
    {
        await using var f = await Fixture.Create();
        var store = f.Get<ISetupExampleStore>();
        await Assert.ThrowsAsync<DbUpdateException>(() => store.AddAsync(Guid.NewGuid(), "sample.png", Png, null, default));
        Assert.Empty(Directory.GetFiles(f.Paths.ScreenshotsDirectory));
        Directory.Delete(f.Paths.ScreenshotsDirectory);
        await File.WriteAllTextAsync(f.Paths.ScreenshotsDirectory, "synthetic path obstruction");
        await Assert.ThrowsAsync<IOException>(() => store.AddAsync(f.Setup.Id, "sample.png", Png, null, default));
        Assert.Empty(await store.ListAsync(f.Setup.Id, default));
    }

    [Theory]
    [InlineData("20261122212516_RetirePlaybook")]
    [InlineData("20261123085402_AddSetupExamples")]
    [InlineData("20261204134350_AddRuleTitles")]
    [InlineData("20261211230514_AddTradeInitialRisk")]
    [InlineData("20261216112525_RemoveJournalRevisions")]
    [InlineData("20261217154859_AddImportHistory")]
    public async Task SupportedOlderSchemaRestoresAndUpgradesWithAnEmptyGallery(string migration)
    {
        await using var old = await Fixture.Create(migration);
        Guid legacyMistakeId = Guid.NewGuid();
        ImmutableArray<string> migrations;
        await using (var db = old.Context())
        {
            db.TradingMistakes.Add(new() { Id = legacyMistakeId, Name = "Legacy inactive observation", IsActive = false, CreatedAtUtc = old.Now, UpdatedAtUtc = old.Now });
            await db.SaveChangesAsync();
            await db.TradingSetups.Where(x => x.Id == old.Setup.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsActive, false));
            migrations = [.. await db.Database.GetAppliedMigrationsAsync()];
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=DELETE");
        }
        await old.Stop();
        var bytes = await File.ReadAllBytesAsync(old.Paths.DatabasePath);
        string archive = Path.Combine(old.Root, "older.ptjbackup");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry(BackupArchiveContract.DatabasePath); entry.ExternalAttributes = 0;
            using (var stream = entry.Open()) stream.Write(bytes);
            var payload = new BackupFileEntry(entry.FullName, BackupFileKind.Database, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
            var manifest = new BackupManifest(BackupArchiveContract.Format, 1, "1.0.0", old.Now, new("sqlite", migrations),
                BackupArchiveContract.HashAlgorithm, [payload]);
            var metadata = zip.CreateEntry(BackupArchiveContract.ManifestPath); metadata.ExternalAttributes = 0;
            using var output = metadata.Open(); JsonSerializer.Serialize(output, manifest, BackupArchiveContract.JsonOptions);
        }
        await using var target = await Fixture.Create();
        var check = await new RestorePreflightService().InspectAsync(archive, target.Root);
        var expected = migration switch
        {
            "20261217154859_AddImportHistory" => BackupSchemaCompatibility.VerifiedBeforePeriodGoals,
            "20261216112525_RemoveJournalRevisions" => BackupSchemaCompatibility.VerifiedBeforeImportHistory,
            "20261211230514_AddTradeInitialRisk" => BackupSchemaCompatibility.VerifiedBeforeJournalHistoryRemoval,
            "20261204134350_AddRuleTitles" => BackupSchemaCompatibility.VerifiedBeforeInitialRisk,
            "20261123085402_AddSetupExamples" => BackupSchemaCompatibility.VerifiedBeforeRuleTitles,
            _ => BackupSchemaCompatibility.VerifiedBeforeSetupImages
        };
        Assert.Equal(expected, check.Compatibility);
        await target.Stop();
        Assert.Equal(JournalRestoreStatus.Restored, (await new JournalRestoreService(target.Paths).RestoreAsync(new(archive, check.Summary!.ArchiveSha256))).Status);
        await target.Restart();
        await using var upgraded = target.Context();
        await upgraded.Database.MigrateAsync();
        var legacy = await upgraded.TradingMistakes.SingleAsync();
        Assert.Equal(legacyMistakeId, legacy.Id); Assert.False(legacy.IsActive);
        Assert.Equal(legacyMistakeId, Assert.Single(await target.Get<PersonalTradingJournal.Application.Mistakes.ITradingMistakeReader>().GetAllAsync()).Id);
        Assert.Empty(await upgraded.RuleTitles.ToArrayAsync());
        Assert.Empty(await upgraded.ImportBatches.ToArrayAsync());
        Assert.Empty(await upgraded.ImportBatchTrades.ToArrayAsync());
        Assert.Empty(await upgraded.PeriodGoals.ToArrayAsync());
        var setup = await upgraded.TradingSetups.SingleAsync();
        Assert.Equal(old.Setup.Id, setup.Id); Assert.False(setup.IsActive);
        Assert.Contains(await target.Get<ITradingSetupReader>().GetAllAsync(), row => row.Id == setup.Id);
        Assert.Empty(await target.Get<ISetupExampleStore>().ListAsync(old.Setup.Id, default));
    }
}
