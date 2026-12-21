using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Setups;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Setups;

public sealed class TradingSetupDeletionStoreTests
{
    private static readonly DateTimeOffset Timestamp =
        new(2026, 9, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HasReferencesAsyncUsesSetupScopedExistenceCheck()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingSetup referenced, _) = await SeedReferencedSetupAsync(database);
        var unused = new TradingSetup("Unused", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingSetupStore>().AddAsync(unused);
        ITradingSetupDeletionStore store =
            database.ServiceProvider.GetRequiredService<ITradingSetupDeletionStore>();

        Assert.True(await store.HasReferencesAsync(referenced.Id));
        Assert.False(await store.HasReferencesAsync(unused.Id));
    }

    [Fact]
    public async Task DeleteAsyncRemovesUnusedSetup()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        var setup = new TradingSetup("Unused", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingSetupStore>().AddAsync(setup);

        await database.ServiceProvider.GetRequiredService<ITradingSetupDeletionStore>()
            .DeleteAsync(setup.Id);

        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        Assert.False(await context.TradingSetups.AsNoTracking()
            .AnyAsync(candidate => candidate.Id == setup.Id));
    }

    [Fact]
    public async Task DeleteAsyncTranslatesForeignKeyRestrictionAndPreservesHistoricalClassification()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingSetup setup, Trade trade) = await SeedReferencedSetupAsync(database);
        ITradingSetupDeletionStore store =
            database.ServiceProvider.GetRequiredService<ITradingSetupDeletionStore>();

        await Assert.ThrowsAsync<TradingSetupDeleteBlockedException>(() =>
            store.DeleteAsync(setup.Id));

        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        Assert.True(await context.TradingSetups.AsNoTracking()
            .AnyAsync(candidate => candidate.Id == setup.Id));
        Assert.Equal(setup.Id, (await context.Trades.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == trade.Id)).TradingSetupId);
    }

    [Fact]
    public async Task LegacyInactiveReferencedSetupCanBeEditedWithoutRewritingTrade()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingSetup setup, Trade trade) = await SeedReferencedSetupAsync(database);
        ITradingSetupStore store = database.ServiceProvider.GetRequiredService<ITradingSetupStore>();
        await using (var seed = await database.ContextFactory.CreateDbContextAsync())
            await seed.TradingSetups.Where(x => x.Id == setup.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsActive, false));
        TradingSetup loaded = Assert.IsType<TradingSetup>(await store.GetByIdAsync(setup.Id));
        loaded.UpdateDetails("Renamed Setup", "Revised", Timestamp.AddHours(2));

        await store.UpdateAsync(loaded);

        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(setup.Id, (await context.Trades.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == trade.Id)).TradingSetupId);
        Assert.False((await context.TradingSetups.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == setup.Id)).IsActive);
    }

    [Fact]
    public async Task OperationsPropagatePreCancelledToken()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        var setup = new TradingSetup("Unused", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingSetupStore>().AddAsync(setup);
        ITradingSetupDeletionStore store =
            database.ServiceProvider.GetRequiredService<ITradingSetupDeletionStore>();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.HasReferencesAsync(setup.Id, source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.DeleteAsync(setup.Id, source.Token));
    }

    [Fact]
    public async Task SetupCatalogAndDetailsCountByIdentityAcrossAccountsAndCurrencies()
    {
        await using var database = await ReaderTestDatabase.CreateAsync();
        var (setup, open) = await SeedReferencedSetupAsync(database);
        var reader = database.ServiceProvider.GetRequiredService<ITradingSetupReader>();
        var other = new TradingAccount("Second", TradingAccountType.Personal, null, null, "EUR", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingAccountStore>().AddAsync(other);
        await using var db = await database.ContextFactory.CreateDbContextAsync();
        var instrument = new Instrument("ABC", "Test", AssetClass.Futures, "CME", "EUR", 0.25m, 5m, Timestamp);
        await database.ServiceProvider.GetRequiredService<IInstrumentStore>().AddAsync(instrument);
        var tradeId = Guid.NewGuid();
        var trade = Trade.Start(other.Id, instrument.Id, new TradePricingSnapshot(20m, "EUR"),
            new TradeExecution(tradeId, 1, Timestamp, ExecutionSide.Buy, 1m, 200m, 1m, 0m, null, null, "ABC"), Timestamp);
        trade.SetTradingSetup(setup.Id, Timestamp.AddMinutes(1));
        var exit = Timestamp.AddMinutes(2);
        trade.AddExecution(new TradeExecution(tradeId, 2, exit, ExecutionSide.Sell, 1m, 201m, 1m, 0m, null, null, "ABC"), exit);
        await database.ServiceProvider.GetRequiredService<ITradeStore>().AddAsync(trade);
        var copy = new TradingSetup("Other", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingSetupStore>().AddAsync(copy);
        await db.TradingSetups.Where(row => row.Id == copy.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, setup.Name));
        var rows = await reader.GetCatalogAsync();
        Assert.Equal(2, rows.Single(r => r.Id == setup.Id).TradeCount);
        Assert.Equal(0, rows.Single(r => r.Id == copy.Id).TradeCount);
        var details = (await reader.GetByIdAsync(setup.Id))!;
        Assert.Equal(2, details.TradeCount);
        Assert.All(rows, row => Assert.Contains(row.Id.ToString(), row.DisplayName));

        var trades = database.ServiceProvider.GetRequiredService<ITradeListReader>();
        var ids = new HashSet<Guid>();
        for (int page = 1; page <= details.TradeCount; page++)
        {
            var result = await trades.GetPageAsync(new TradeListQuery(page, 1,
                TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Descending, setup: new(setup.Id)));
            Assert.Equal(details.TradeCount, result.TotalCount);
            var item = Assert.Single(result.Items);
            Assert.True(ids.Add(item.Id));
            Assert.Equal(item.Id == open.Id ? TradeStatus.Open : TradeStatus.Closed, item.Status);
        }
        Assert.True(ids.SetEquals([open.Id, trade.Id]));
    }

    [Fact]
    public async Task CleanupFailureAfterCommitReportsWarningAndStillChecksEveryKey()
    {
        await using var database = await ReaderTestDatabase.CreateAsync();
        var store = database.ServiceProvider.GetRequiredService<ITradingSetupStore>();
        var setup = new TradingSetup("Unused", null, Timestamp);
        await store.AddAsync(setup);
        await using var db = await database.ContextFactory.CreateDbContextAsync();
        foreach (var name in new[] { "one.png", "two.png" })
            db.SetupExamples.Add(new() { Id = Guid.NewGuid(), SetupId = setup.Id, FileName = name,
                StorageKey = name, SizeBytes = 1, Sha256 = new string('A', 64) });
        await db.SaveChangesAsync();
        var files = new FailingCleanup();
        var deletion = new Infrastructure.Setups.TradingSetupDeletionStore(database.ContextFactory, files);
        Assert.Equal(DeleteTradingSetupResult.DeletedWithCleanupWarning,
            await new DeleteTradingSetupUseCase(store, deletion).ExecuteAsync(setup.Id));
        Assert.Equal(2, files.Calls);
        Assert.Null(await store.GetByIdAsync(setup.Id));
        Assert.Empty(await db.SetupExamples.AsNoTracking().ToListAsync());
    }

    private sealed class FailingCleanup : IPlaybookImageStorage
    {
        public int Calls { get; private set; }
        public Task DeleteUnreferencedAsync(string key, CancellationToken token)
        {
            if (++Calls == 1) throw new IOException("Synthetic failure");
            return Task.CompletedTask;
        }
        public Task<PlaybookExampleImage> StoreAsync(string name, ReadOnlyMemory<byte> bytes, CancellationToken token)
            => throw new NotSupportedException();
        public Task<byte[]> ReadAsync(PlaybookExampleImage image, CancellationToken token) => throw new NotSupportedException();
    }

    private static async Task<(TradingSetup Setup, Trade Trade)> SeedReferencedSetupAsync(
        ReaderTestDatabase database)
    {
        var account = new TradingAccount(
            "Primary", TradingAccountType.Personal, null, null, "USD", null, Timestamp);
        var instrument = new Instrument(
            "NQ", "Nasdaq", AssetClass.Futures, "CME", "USD", 0.25m, 5m, Timestamp);
        var setup = new TradingSetup("Silver Bullet", "Timed model", Timestamp);
        Guid tradeId = Guid.NewGuid();
        var execution = new TradeExecution(
            tradeId, 1, Timestamp, ExecutionSide.Buy, 1m, 20000m,
            1m, 0m, null, null, "NQ");
        Trade trade = Trade.Start(
            account.Id, instrument.Id, new TradePricingSnapshot(20m, "USD"),
            execution, Timestamp);
        trade.SetTradingSetup(setup.Id, Timestamp.AddHours(1));

        await database.ServiceProvider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        await database.ServiceProvider.GetRequiredService<IInstrumentStore>().AddAsync(instrument);
        await database.ServiceProvider.GetRequiredService<ITradingSetupStore>().AddAsync(setup);
        await database.ServiceProvider.GetRequiredService<ITradeStore>().AddAsync(trade);
        return (setup, trade);
    }
}
