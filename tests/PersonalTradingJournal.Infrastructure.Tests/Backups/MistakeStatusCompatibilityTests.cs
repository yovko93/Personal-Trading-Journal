using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Infrastructure.Backups;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;
using Fixture = PersonalTradingJournal.Infrastructure.Tests.Backups.BackupArchiveTests.Fixture;

namespace PersonalTradingJournal.Infrastructure.Tests.Backups;

public sealed class MistakeStatusCompatibilityTests
{
    [Fact]
    public async Task LegacyInactiveMistakeAndHistoricalLinkRoundTripAndRemainAssignableAfterRestore()
    {
        await using var source = await Fixture.Create();
        var now = DateTimeOffset.UnixEpoch;
        Guid account = Guid.NewGuid(), instrument = Guid.NewGuid(), trade = Guid.NewGuid(), secondTrade = Guid.NewGuid(), mistake = Guid.NewGuid(), link = Guid.NewGuid();
        await using (var db = source.Context())
        {
            db.TradingAccounts.Add(new() { Id = account, Name = "Synthetic", AccountType = TradingAccountType.Demo, Currency = "USD", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now });
            db.Instruments.Add(new() { Id = instrument, Symbol = "SYN", DisplayName = "Synthetic", AssetClass = AssetClass.Futures, Currency = "USD", TickSize = 1, TickValue = 1, IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now });
            foreach (var id in new[] { trade, secondTrade })
                db.Trades.Add(new() { Id = id, TradingAccountId = account, InstrumentId = instrument, PricingPointValue = 1, PricingCurrency = "USD", CreatedAtUtc = now, UpdatedAtUtc = now });
            db.TradingMistakes.Add(new() { Id = mistake, Name = "Legacy observation", Description = "Full historical description", IsActive = false, CreatedAtUtc = now, UpdatedAtUtc = now });
            db.TradeMistakes.Add(new() { Id = link, TradeId = trade, TradingMistakeId = mistake, Note = "Original note", CreatedAtUtc = now, UpdatedAtUtc = now });
            await db.SaveChangesAsync();
        }
        var original = Assert.Single(await source.Services.GetRequiredService<ITradeMistakeReader>().GetByTradeIdAsync(trade));
        await new UpdateTradeMistakeNoteUseCase(source.Services.GetRequiredService<ITradeMistakeStore>(), TimeProvider.System)
            .ExecuteAsync(trade, original, "Updated note");
        string export = Path.Combine(source.Root, "export");
        Assert.True((await source.Services.GetRequiredService<IPortableExportService>().CreateAsync(export)).Succeeded);
        using (var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(export, "journal.json"))))
        {
            var tables = json.RootElement.GetProperty("tables");
            Assert.False(tables.GetProperty("mistakes")[0].GetProperty("isActive").GetBoolean());
            Assert.Equal("Updated note", tables.GetProperty("tradeMistakes")[0].GetProperty("note").GetString());
            Assert.Equal(link, tables.GetProperty("tradeMistakes")[0].GetProperty("id").GetGuid());
        }
        Assert.True((await source.Service().CreateAsync(source.Output)).Succeeded);
        var check = await new RestorePreflightService().InspectAsync(source.Output, source.Root);
        Assert.True(check.Validated);
        await using var target = await Fixture.Create();
        await target.Services.DisposeAsync(); JournalDataSession.ClearOwnedPools(target.Paths);
        Assert.Equal(JournalRestoreStatus.Restored, (await new JournalRestoreService(target.Paths).RestoreAsync(new(source.Output, check.Summary!.ArchiveSha256))).Status);
        await using var services = new ServiceCollection().AddPersistence(target.Paths).BuildServiceProvider();
        var catalog = await services.GetRequiredService<ITradingMistakeReader>().GetAllAsync();
        Assert.Equal(mistake, Assert.Single(catalog).Id); Assert.False(catalog[0].IsActive);
        var store = services.GetRequiredService<ITradingMistakeStore>();
        var loaded = (await store.GetByIdAsync(mistake))!;
        loaded.UpdateDetails("Edited legacy observation", loaded.Description, now.AddMinutes(1)); await store.UpdateAsync(loaded);
        var assign = new AssignTradeMistakeUseCase(services.GetRequiredService<ITradeExistenceReader>(), store, services.GetRequiredService<ITradeMistakeStore>(), TimeProvider.System);
        await assign.ExecuteAsync(new(secondTrade, mistake, "New association"));
        await using var restored = await services.GetRequiredService<IDbContextFactory<JournalDbContext>>().CreateDbContextAsync();
        var old = await restored.TradeMistakes.SingleAsync(x => x.Id == link);
        Assert.Equal(trade, old.TradeId); Assert.Equal(mistake, old.TradingMistakeId); Assert.Equal("Updated note", old.Note);
        Assert.Equal(now, old.CreatedAtUtc); Assert.True(old.UpdatedAtUtc > now);
        Assert.Equal(2, await restored.TradeMistakes.CountAsync());
        var saved = await restored.TradingMistakes.SingleAsync();
        Assert.Equal(mistake, saved.Id); Assert.False(saved.IsActive); Assert.Equal(now, saved.CreatedAtUtc);
    }
}
