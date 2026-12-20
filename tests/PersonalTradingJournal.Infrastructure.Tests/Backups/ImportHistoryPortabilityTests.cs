using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Infrastructure.Backups;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Tests.Persistence;
using Fixture = PersonalTradingJournal.Infrastructure.Tests.Backups.BackupArchiveTests.Fixture;

namespace PersonalTradingJournal.Infrastructure.Tests.Backups;

public sealed class ImportHistoryPortabilityTests
{
    [Fact]
    public async Task BackupRestoresLinksAndDeletedMarkersAndExportOnlyIncludesAllowlistedHistoryData()
    {
        await using var source = await Fixture.Create();
        await source.Add("image.png");
        Guid batchId = Guid.NewGuid();
        await using (var db = source.Context())
        {
            var trade = await db.Trades.SingleAsync();
            db.ImportBatches.Add(new()
            {
                Id = batchId, TradingAccountId = trade.TradingAccountId, ImportedAtUtc = DateTimeOffset.UtcNow,
                Provider = "Tradovate", Mode = "Performance", Status = "Imported", SourceSha256 = new('a', 64),
                Imported = 2, Skipped = 1, CreatedInstruments = 1
            });
            db.ImportBatchTrades.Add(new() { BatchId = batchId, Position = 1, TradeId = trade.Id, Action = "Imported" });
            db.ImportBatchTrades.Add(new() { BatchId = batchId, Position = 2, TradeId = null, Action = "Imported" });
            await db.SaveChangesAsync();
        }

        var history = source.Services.GetRequiredService<IImportHistory>();
        var saved = Assert.Single((await history.ReadAsync(0, 1)).Items);
        var links = await history.ReadTradesAsync(batchId, 0, 2);
        Assert.True((await source.Service().CreateAsync(source.Output)).Succeeded);
        var preview = await new RestorePreflightService().InspectAsync(source.Output, source.Root);
        Assert.True(preview.Validated);
        Assert.Equal(BackupSchemaCompatibility.Exact, preview.Compatibility);
        string directory = Path.Combine(source.Root, "export");
        Assert.True((await source.Services.GetRequiredService<IPortableExportService>().CreateAsync(directory)).Succeeded);
        using var export = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, PortableExportContract.DataFile)));
        var tables = export.RootElement.GetProperty("tables");
        var entry = Assert.Single(tables.GetProperty("importBatches").EnumerateArray());
        Assert.Equal(new[] { "id", "tradingAccountId", "importedAtUtc", "provider", "mode", "status",
                "imported", "updated", "skipped", "createdInstruments", "sourceSha256", "fillsSha256", "cashSha256" },
            entry.EnumerateObject().Select(p => p.Name));
        Assert.Equal(batchId, entry.GetProperty("id").GetGuid());
        Assert.Equal(saved.SourceSha256, entry.GetProperty("sourceSha256").GetString());
        var exportedLinks = tables.GetProperty("importBatchTrades");
        Assert.Equal(batchId, exportedLinks[0].GetProperty("batchId").GetGuid());
        Assert.Equal(links[0].TradeId, exportedLinks[0].GetProperty("tradeId").GetGuid());
        Assert.Equal(JsonValueKind.Null, exportedLinks[1].GetProperty("tradeId").ValueKind);

        await history.ForgetAsync(batchId);
        Assert.Empty((await history.ReadAsync(0, 1)).Items);
        await using var target = await Fixture.Create();
        await target.Services.DisposeAsync();
        JournalDataSession.ClearOwnedPools(target.Paths);
        var restored = await new JournalRestoreService(target.Paths).RestoreAsync(new(source.Output, preview.Summary!.ArchiveSha256));
        Assert.Equal(JournalRestoreStatus.Restored, restored.Status);
        await using var fresh = new ServiceCollection().AddPersistence(target.Paths).BuildServiceProvider();
        var recovered = fresh.GetRequiredService<IImportHistory>();
        Assert.Equal(saved, Assert.Single((await recovered.ReadAsync(0, 1)).Items));
        Assert.Equal(links, await recovered.ReadTradesAsync(batchId, 0, 2));
        await fresh.DisposeAsync();
        SqliteTestPoolCleanup.ClearPersistencePools(target.Paths.DatabasePath);
    }
}
