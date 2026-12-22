using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Mistakes;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Mistakes;

public sealed class TradingMistakeDeletionStoreTests
{
    private static readonly DateTimeOffset Timestamp =
        new(2026, 9, 17, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HasTradeMistakesAsyncUsesAssociationScopedExistenceCheck()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingMistake referenced, _, _) = await SeedReferencedMistakeAsync(database);
        var unused = new TradingMistake("Unused", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingMistakeStore>()
            .AddAsync(unused);
        ITradingMistakeDeletionStore store =
            database.ServiceProvider.GetRequiredService<ITradingMistakeDeletionStore>();

        Assert.True(await store.HasTradeMistakesAsync(referenced.Id));
        Assert.False(await store.HasTradeMistakesAsync(unused.Id));
    }

    [Fact]
    public async Task DeleteRechecksTheConfirmedVersionInsideTheTransaction()
    {
        await using var database = await ReaderTestDatabase.CreateAsync();
        var store = database.ServiceProvider.GetRequiredService<ITradingMistakeStore>();
        var delete = database.ServiceProvider.GetRequiredService<ITradingMistakeDeletionStore>();
        var reader = database.ServiceProvider.GetRequiredService<ITradingMistakeReader>();
        var mistake = new TradingMistake("Unused", null, Timestamp);
        await store.AddAsync(mistake);
        var original = Assert.IsType<TradingMistakeDetails>(await reader.GetByIdAsync(mistake.Id));
        mistake.UpdateDetails("Renamed", null, Timestamp.AddMinutes(1));
        await store.UpdateAsync(mistake);
        await Assert.ThrowsAsync<MistakeConflictException>(() => delete.DeleteAsync(mistake.Id, expected: original));
        var current = Assert.IsType<TradingMistakeDetails>(await reader.GetByIdAsync(mistake.Id));
        Assert.Equal("Renamed", current.Name);
        await delete.DeleteAsync(mistake.Id, expected: current);
        Assert.Null(await reader.GetByIdAsync(mistake.Id));
    }

    [Fact]
    public async Task DeleteAsyncRemovesUnusedMistake()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        var mistake = new TradingMistake("Unused", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingMistakeStore>()
            .AddAsync(mistake);

        await database.ServiceProvider.GetRequiredService<ITradingMistakeDeletionStore>()
            .DeleteAsync(mistake.Id);

        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        Assert.False(await context.TradingMistakes.AsNoTracking()
            .AnyAsync(candidate => candidate.Id == mistake.Id));
    }

    [Fact]
    public async Task DeleteAsyncTranslatesForeignKeyRestrictionAndPreservesAssociation()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingMistake mistake, Trade trade, TradeMistake association) =
            await SeedReferencedMistakeAsync(database);
        ITradingMistakeDeletionStore store =
            database.ServiceProvider.GetRequiredService<ITradingMistakeDeletionStore>();

        await Assert.ThrowsAsync<TradingMistakeDeleteBlockedException>(() =>
            store.DeleteAsync(mistake.Id));

        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        Assert.True(await context.TradingMistakes.AsNoTracking()
            .AnyAsync(candidate => candidate.Id == mistake.Id));
        var persisted = await context.TradeMistakes.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == association.Id);
        Assert.Equal(trade.Id, persisted.TradeId);
        Assert.Equal(mistake.Id, persisted.TradingMistakeId);
    }

    [Fact]
    public async Task LegacyInactiveReferencedMistakeCanBeEditedWithoutRewritingAssociation()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingMistake mistake, _, TradeMistake association) =
            await SeedReferencedMistakeAsync(database);
        ITradingMistakeStore store =
            database.ServiceProvider.GetRequiredService<ITradingMistakeStore>();
        TradingMistake loaded = Assert.IsType<TradingMistake>(
            await store.GetByIdAsync(mistake.Id));
        loaded.UpdateDetails("Renamed Mistake", "Clarified", Timestamp.AddHours(2));
        loaded = TradingMistake.Rehydrate(loaded.Id, loaded.Name, loaded.Description, false, loaded.CreatedAtUtc, loaded.UpdatedAtUtc);

        await store.UpdateAsync(loaded);

        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(mistake.Id, (await context.TradeMistakes.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == association.Id)).TradingMistakeId);
        Assert.False((await context.TradingMistakes.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == mistake.Id)).IsActive);
    }

    [Fact]
    public async Task OperationsPropagatePreCancelledToken()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        var mistake = new TradingMistake("Unused", null, Timestamp);
        await database.ServiceProvider.GetRequiredService<ITradingMistakeStore>()
            .AddAsync(mistake);
        ITradingMistakeDeletionStore store =
            database.ServiceProvider.GetRequiredService<ITradingMistakeDeletionStore>();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.HasTradeMistakesAsync(mistake.Id, source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.DeleteAsync(mistake.Id, source.Token));
    }

    [Fact]
    public async Task CatalogCountsAndNotesFollowTheExactTradeAndMistakeAcrossAccountsAndCurrencies()
    {
        await using var database = await ReaderTestDatabase.CreateAsync();
        var (mistake, open, first) = await SeedReferencedMistakeAsync(database);
        var services = database.ServiceProvider;
        var reader = services.GetRequiredService<ITradingMistakeReader>();
        var links = services.GetRequiredService<ITradeMistakeStore>();
        var other = new TradingAccount("Second", TradingAccountType.Personal, null, null, "EUR", null, Timestamp);
        await services.GetRequiredService<ITradingAccountStore>().AddAsync(other);
        var instrument = new Instrument("ABC", "Test", AssetClass.Futures, "CME", "EUR", 0.25m, 5m, Timestamp);
        await services.GetRequiredService<IInstrumentStore>().AddAsync(instrument);
        var id = Guid.NewGuid();
        var closed = Trade.Start(other.Id, instrument.Id, new TradePricingSnapshot(20m, "EUR"),
            new TradeExecution(id, 1, Timestamp, ExecutionSide.Buy, 1m, 200m, 1m, 0m, null, null, "ABC"), Timestamp);
        var exit = Timestamp.AddMinutes(2);
        closed.AddExecution(new TradeExecution(id, 2, exit, ExecutionSide.Sell, 1m, 201m, 1m, 0m, null, null, "ABC"), exit);
        await services.GetRequiredService<ITradeStore>().AddAsync(closed);
        var copy = new TradingMistake("Other", null, Timestamp);
        await services.GetRequiredService<ITradingMistakeStore>().AddAsync(copy);
        await using var db = await database.ContextFactory.CreateDbContextAsync();
        await db.TradingMistakes.Where(row => row.Id == copy.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, mistake.Name));
        var second = new TradeMistake(closed.Id, mistake.Id, "Other trade", exit);
        await links.AddAsync(second);
        await links.AddAsync(new TradeMistake(closed.Id, copy.Id, null, exit));
        var rows = await reader.GetAllAsync();
        Assert.Equal(2, rows.Single(r => r.Id == mistake.Id).TradeCount);
        Assert.Equal(1, rows.Single(r => r.Id == copy.Id).TradeCount);
        Assert.All(rows, row => Assert.Contains(row.Id.ToString(), row.DisplayName));
        var details = (await reader.GetByIdAsync(mistake.Id))!;
        Assert.Equal(2, details.TradeCount);
        var trades = services.GetRequiredService<ITradeListReader>();
        var ids = new HashSet<Guid>();
        for (int page = 1; page <= details.TradeCount; page++)
        {
            var result = await trades.GetPageAsync(new TradeListQuery(page, 1, TradeListSortColumn.OpenedAtUtc,
                TradeListSortDirection.Descending, mistake: new(true, mistake.Id)));
            Assert.Equal(details.TradeCount, result.TotalCount);
            Assert.True(ids.Add(Assert.Single(result.Items).Id));
        }
        Assert.True(ids.SetEquals([open.Id, closed.Id]));

        var original = Assert.Single(await services.GetRequiredService<ITradeMistakeReader>().GetByTradeIdAsync(open.Id));
        var edit = new UpdateTradeMistakeNoteUseCase(links, new NoteClock());
        await Assert.ThrowsAsync<MistakeConflictException>(() => edit.ExecuteAsync(closed.Id, original, "Wrong"));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => edit.ExecuteAsync(open.Id, original, new string('x', 2001)));
        await edit.ExecuteAsync(open.Id, original, "  Observed  ");
        Assert.Equal(first.UpdatedAtUtc, (await links.GetByIdAsync(first.Id))!.UpdatedAtUtc);
        await edit.ExecuteAsync(open.Id, original, "  Corrected  ");
        var changed = (await links.GetByIdAsync(first.Id))!;
        Assert.Equal("Corrected", changed.Note);
        Assert.Equal(first.CreatedAtUtc, changed.CreatedAtUtc);
        Assert.Equal(Timestamp.AddDays(1), changed.UpdatedAtUtc);
        Assert.Equal("Other trade", (await links.GetByIdAsync(second.Id))!.Note);
        await Assert.ThrowsAsync<MistakeConflictException>(() => links.RemoveAsync(first.Id, expected: original));
        await Assert.ThrowsAsync<MistakeConflictException>(() => links.UpdateNoteAsync(first, original, default));
        await links.RemoveAsync(second.Id);
        Assert.Equal(1, (await reader.GetByIdAsync(mistake.Id))!.TradeCount);
    }

    private sealed class NoteClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Timestamp.AddDays(1);
    }

    private static async Task<(TradingMistake Mistake, Trade Trade, TradeMistake Association)>
        SeedReferencedMistakeAsync(ReaderTestDatabase database)
    {
        var account = new TradingAccount(
            "Primary", TradingAccountType.Personal, null, null, "USD", null, Timestamp);
        var instrument = new Instrument(
            "NQ", "Nasdaq", AssetClass.Futures, "CME", "USD", 0.25m, 5m, Timestamp);
        var mistake = new TradingMistake("FOMO Entry", "Entered early", Timestamp);
        Guid tradeId = Guid.NewGuid();
        var execution = new TradeExecution(
            tradeId, 1, Timestamp, ExecutionSide.Buy, 1m, 20000m,
            1m, 0m, null, null, "NQ");
        Trade trade = Trade.Start(
            account.Id, instrument.Id, new TradePricingSnapshot(20m, "USD"),
            execution, Timestamp);
        var association = new TradeMistake(
            trade.Id, mistake.Id, "Observed", Timestamp.AddHours(1));

        await database.ServiceProvider.GetRequiredService<ITradingAccountStore>()
            .AddAsync(account);
        await database.ServiceProvider.GetRequiredService<IInstrumentStore>()
            .AddAsync(instrument);
        await database.ServiceProvider.GetRequiredService<ITradingMistakeStore>()
            .AddAsync(mistake);
        await database.ServiceProvider.GetRequiredService<ITradeStore>()
            .AddAsync(trade);
        await database.ServiceProvider.GetRequiredService<ITradeMistakeStore>()
            .AddAsync(association);
        return (mistake, trade, association);
    }
}
