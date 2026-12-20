using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;
using PersonalTradingJournal.Infrastructure.Tests.Persistence;

namespace PersonalTradingJournal.Infrastructure.Tests.Imports.Tradovate;

public sealed class TradovateImportStoreTests
{
    private static readonly DateTimeOffset ImportedAt =
        new(2026, 9, 23, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AnalyticsRefreshesAfterCommittedTradovateImportWithoutInventingNet()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        IDashboardAnalyticsReader reader = database.ServiceProvider.GetRequiredService<IDashboardAnalyticsReader>();
        var query = new DashboardAnalyticsQuery(accountId);
        Assert.Empty((await reader.GetAsync(query)).Currencies);
        ITradovateImportStore store = database.ServiceProvider.GetRequiredService<ITradovateImportStore>();
        var request = new TradovateImportRequest(Preparation(accountId), ImportedAt);
        Assert.Equal(TradovateImportStatus.Imported, (await store.ImportAsync(request)).Status);
        ClosedTradeMetrics metrics = Assert.Single((await reader.GetAsync(query)).Currencies).Metrics;
        Assert.Equal(2m, metrics.Gross.Total);
        Assert.Null(metrics.Net.Total);
        Assert.Null(metrics.Net.KnownSubtotal);
        Assert.Equal(2m, metrics.EffectiveNet.Total);
        Assert.True(metrics.EffectiveNet.IsEstimated);
        Assert.Equal(1, metrics.EffectiveNet.EstimatedTradeCount);
        Assert.Equal(1, metrics.UnknownCostTradeCount);
        Assert.Equal(TradovateImportStatus.NoChanges, (await store.ImportAsync(request)).Status);
        Assert.Equal(metrics, Assert.Single((await reader.GetAsync(query)).Currencies).Metrics);
    }

    [Fact]
    public async Task ImportAsyncPersistsCompleteGraphUnknownCostsAndDurableIdentities()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        TradovateImportPreparationResult preparation = Preparation(accountId);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        Assert.Equal(TradovateImportStatus.Imported, result.Status);
        Assert.Equal(1, result.ImportedTradeCount);
        Assert.Equal(1, result.CreatedInstrumentCount);
        Guid tradeId = Assert.Single(result.ImportedTradeIds);

        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        TradeRecord trade = await context.Trades.AsNoTracking().SingleAsync();
        InstrumentRecord instrument = await context.Instruments.AsNoTracking().SingleAsync();
        TradeExecutionRecord[] executions = await context.TradeExecutions
            .AsNoTracking().OrderBy(item => item.Sequence).ToArrayAsync();
        TradeBrowseRecord browse = await context.TradeBrowse.AsNoTracking().SingleAsync();
        TradovateImportedExecutionRecord[] identities = await context
            .TradovateImportedExecutions.AsNoTracking()
            .OrderBy(item => item.ExternalExecutionId).ToArrayAsync();

        Assert.Equal(tradeId, trade.Id);
        Assert.Equal(accountId, trade.TradingAccountId);
        Assert.Equal(instrument.Id, trade.InstrumentId);
        Assert.Equal(2m, trade.PricingPointValue);
        Assert.Equal("USD", trade.PricingCurrency);
        Assert.Equal(ImportedAt, trade.CreatedAtUtc);
        Assert.Equal(ImportedAt, trade.UpdatedAtUtc);
        Assert.Equal(2, executions.Length);
        Assert.All(executions, execution =>
        {
            Assert.Null(execution.Commission);
            Assert.Null(execution.Fees);
            Assert.Equal("MNQU6", execution.BrokerSymbol);
        });
        Assert.Equal("BUY-1", executions[0].ExternalExecutionId);
        Assert.Equal("SELL-1", executions[1].ExternalExecutionId);
        Assert.Null(browse.TotalCosts);
        Assert.Equal(2m, browse.GrossPnL);
        Assert.Null(browse.NetPnL);
        Assert.Equal(2, identities.Length);
        Assert.All(identities, identity =>
        {
            Assert.Equal(accountId, identity.TradingAccountIdAtImport);
            Assert.Equal(tradeId, identity.TradeId);
            Assert.Equal(ImportedAt, identity.ImportedAtUtc);
        });

        ITradeDetailReader detailReader = database.ServiceProvider
            .GetRequiredService<ITradeDetailReader>();
        TradeDetail detail = Assert.IsType<TradeDetail>(
            await detailReader.GetByIdAsync(tradeId));
        Assert.Equal(2m, detail.GrossPnL);
        Assert.Null(detail.TotalCosts);
        Assert.Null(detail.NetPnL);
        Assert.All(detail.Executions, execution =>
        {
            Assert.Null(execution.Commission);
            Assert.Null(execution.Fees);
            Assert.Null(execution.TotalCosts);
        });

        ITradeListReader listReader = database.ServiceProvider
            .GetRequiredService<ITradeListReader>();
        TradeListItem listItem = Assert.Single((await listReader.GetPageAsync(
            new TradeListQuery(
                1,
                20,
                TradeListSortColumn.OpenedAtUtc,
                TradeListSortDirection.Descending))).Items);
        Assert.Equal(2m, listItem.GrossPnL);
        Assert.Null(listItem.TotalCosts);
        Assert.Null(listItem.NetPnL);
    }

    [Fact]
    public async Task ExactRetryReturnsNoChangesWithoutCreatingAnotherInstrument()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        TradovateImportPreparationResult preparation = Preparation(accountId);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();
        TradovateImportResult first = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        TradovateImportResult retry = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt.AddMinutes(1)));

        Assert.Equal(TradovateImportStatus.NoChanges, retry.Status);
        Assert.Equal(0, retry.ImportedTradeCount);
        Assert.Equal(1, retry.SkippedDuplicateTradeCount);
        Assert.Equal(first.ImportedTradeIds, retry.DuplicateTradeIds);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(1, await context.Trades.CountAsync());
        Assert.Equal(1, await context.Instruments.CountAsync());
        Assert.Equal(2, await context.TradovateImportedExecutions.CountAsync());
    }

    [Fact]
    public async Task PartialIdentityOverlapBlocksAndRollsBackEntireRequest()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();
        await store.ImportAsync(new TradovateImportRequest(
            Preparation(accountId), ImportedAt));
        TradovateImportPreparationResult overlap = Preparation(
            accountId,
            exitExternalId: "DIFFERENT-SELL");

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(overlap, ImportedAt.AddMinutes(1)));

        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        Assert.Equal(
            TradovateImportConflictCodes.DeduplicationConflict,
            result.ConflictCode);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(1, await context.Trades.CountAsync());
        Assert.Equal(2, await context.TradovateImportedExecutions.CountAsync());
    }

    [Fact]
    public async Task ProposalRaceReusesOneCurrentInstrumentWithMatchingEconomics()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        Guid existingInstrumentId = await SeedInstrumentAsync(database, 0.50m);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(Preparation(accountId), ImportedAt));

        Assert.Equal(TradovateImportStatus.Imported, result.Status);
        Assert.Equal(0, result.CreatedInstrumentCount);
        Assert.Empty(result.CreatedInstrumentIds);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(1, await context.Instruments.CountAsync());
        Assert.Equal(
            existingInstrumentId,
            (await context.Trades.AsNoTracking().SingleAsync()).InstrumentId);
    }

    [Fact]
    public async Task ProposalRaceWithConflictingEconomicsBlocksWithoutWrites()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        await SeedInstrumentAsync(database, 1.25m);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(Preparation(accountId), ImportedAt));

        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        Assert.Equal(
            TradovateImportConflictCodes.ReferenceDataChanged,
            result.ConflictCode);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Empty(await context.Trades.ToArrayAsync());
        Assert.Empty(await context.TradovateImportedExecutions.ToArrayAsync());
        Assert.Equal(1, await context.Instruments.CountAsync());
    }

    [Fact]
    public async Task ExistingInstrumentMaterialChangeAfterPreviewBlocksImport()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        Guid instrumentId = await SeedInstrumentAsync(database, 1.25m);
        TradovateImportPreparationResult stale = ExistingPreparation(
            Preparation(accountId), instrumentId, expectedTickValue: 0.50m);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(stale, ImportedAt));

        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        Assert.Equal(
            TradovateImportConflictCodes.ReferenceDataChanged,
            result.ConflictCode);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Empty(await context.Trades.ToArrayAsync());
    }

    [Theory]
    [InlineData("MNQ")]
    [InlineData("mnq")]
    public async Task ExistingInstrumentBecomesAmbiguousAfterPreviewBlocksImport(
        string secondSymbol)
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        Guid expectedInstrumentId = await SeedInstrumentAsync(database, 0.50m);
        TradovateImportPreparationResult preparation = ExistingPreparation(
            Preparation(accountId), expectedInstrumentId, expectedTickValue: 0.50m);
        Guid secondInstrumentId = await SeedInstrumentAsync(
            database, 0.50m, secondSymbol);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        Assert.Equal(
            TradovateImportConflictCodes.ReferenceDataChanged,
            result.ConflictCode);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        InstrumentRecord[] instruments = await context.Instruments
            .AsNoTracking().OrderBy(item => item.Id).ToArrayAsync();
        Assert.Equal(2, instruments.Length);
        Assert.Contains(instruments, item => item.Id == expectedInstrumentId);
        Assert.Contains(instruments, item => item.Id == secondInstrumentId);
        Assert.Empty(await context.Trades.ToArrayAsync());
        Assert.Empty(await context.TradeExecutions.ToArrayAsync());
        Assert.Empty(await context.TradeBrowse.ToArrayAsync());
        Assert.Empty(await context.TradovateImportedExecutions.ToArrayAsync());
    }

    [Fact]
    public async Task MissingExpectedExistingInstrumentAfterPreviewBlocksImport()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        Guid expectedInstrumentId = await SeedInstrumentAsync(database, 0.50m);
        TradovateImportPreparationResult preparation = ExistingPreparation(
            Preparation(accountId), expectedInstrumentId, expectedTickValue: 0.50m);
        await DeleteInstrumentAsync(database, expectedInstrumentId);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        AssertBlockedReferenceDataWithoutImportRows(result, database);
    }

    [Fact]
    public async Task ReplacementExistingInstrumentAfterPreviewDoesNotSilentlyRemap()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        Guid expectedInstrumentId = await SeedInstrumentAsync(database, 0.50m);
        TradovateImportPreparationResult preparation = ExistingPreparation(
            Preparation(accountId), expectedInstrumentId, expectedTickValue: 0.50m);
        await DeleteInstrumentAsync(database, expectedInstrumentId);
        Guid replacementId = await SeedInstrumentAsync(database, 0.50m);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        AssertBlockedReferenceDataWithoutImportRows(result, database);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(
            replacementId,
            (await context.Instruments.AsNoTracking().SingleAsync()).Id);
    }

    [Fact]
    public async Task SingleExpectedExistingInstrumentWithSafeEconomicsImports()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        Guid instrumentId = await SeedInstrumentAsync(database, 0.50m);
        TradovateImportPreparationResult preparation = ExistingPreparation(
            Preparation(accountId), instrumentId, expectedTickValue: 0.50m);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        Assert.Equal(TradovateImportStatus.Imported, result.Status);
        Assert.Equal(0, result.CreatedInstrumentCount);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(
            instrumentId,
            (await context.Trades.AsNoTracking().SingleAsync()).InstrumentId);
    }

    [Fact]
    public async Task AccountRemovedAfterPreviewReturnsTypedBlockedResult()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        TradovateImportPreparationResult preparation = Preparation(accountId);
        await using (JournalDbContext deleteContext =
                     await database.ContextFactory.CreateDbContextAsync())
        {
            deleteContext.TradingAccounts.Remove(
                await deleteContext.TradingAccounts.SingleAsync());
            await deleteContext.SaveChangesAsync();
        }
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        Assert.Equal(
            TradovateImportConflictCodes.TradingAccountNotFound,
            result.ConflictCode);
    }

    [Fact]
    public async Task SameBrokerIdentitiesCanBeImportedToDifferentAccounts()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountA = await SeedAccountAsync(database);
        Guid accountB = await SeedAccountAsync(database);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        TradovateImportResult first = await store.ImportAsync(
            new TradovateImportRequest(Preparation(accountA), ImportedAt));
        TradovateImportResult second = await store.ImportAsync(
            new TradovateImportRequest(Preparation(accountB), ImportedAt.AddMinutes(1)));

        Assert.Equal(TradovateImportStatus.Imported, first.Status);
        Assert.Equal(TradovateImportStatus.Imported, second.Status);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(2, await context.Trades.CountAsync());
        Assert.Equal(4, await context.TradovateImportedExecutions.CountAsync());
        Assert.Equal(1, await context.Instruments.CountAsync());
    }

    [Fact]
    public async Task FailureInHistoryLinkRollsBackTradesAndBatchAndPermitsRetry()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var account = await SeedAccountAsync(db);
        var store = db.ServiceProvider.GetRequiredService<ITradovateImportStore>();
        var request = new TradovateImportRequest(Preparation(account), ImportedAt);
        await using var context = db.ContextFactory.CreateDbContext();
        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_link BEFORE INSERT ON ImportBatchTrades
            BEGIN SELECT RAISE(ABORT, 'link failed'); END;
            """);
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => store.ImportAsync(request));
        Assert.Empty(context.Trades);
        Assert.Empty(context.Instruments);
        Assert.Empty(context.TradovateImportedExecutions);
        Assert.Empty(context.ImportBatches);
        Assert.Empty(context.ImportBatchTrades);
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_link");
        Assert.Equal(TradovateImportStatus.Imported, (await store.ImportAsync(request)).Status);
        Assert.Single(context.ImportBatches);
        Assert.Single(context.ImportBatchTrades);
    }

    [Fact]
    public async Task MixedDuplicateAndNewCandidatesSkipsAndImportsAtomically()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();
        TradovateImportPreparationResult candidateA = Preparation(accountId);
        TradovateImportPreparationResult candidateB = Preparation(
            accountId, "BUY-2", "SELL-2");
        await store.ImportAsync(new TradovateImportRequest(candidateA, ImportedAt));
        var mixed = new TradovateImportPreparationResult(
            candidateA.AccountSnapshot,
            candidateA.InstrumentResolution,
            candidateA.PreparedExecutions.Concat(candidateB.PreparedExecutions),
            candidateA.PreparedCandidates.Concat(candidateB.PreparedCandidates),
            [],
            TradovateImportPreparationStatus.ReadyForPreview);

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(mixed, ImportedAt.AddMinutes(1)));

        Assert.Equal(TradovateImportStatus.Imported, result.Status);
        Assert.Equal(1, result.ImportedTradeCount);
        Assert.Equal(1, result.SkippedDuplicateTradeCount);
        Assert.Equal(0, result.CreatedInstrumentCount);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(2, await context.Trades.CountAsync());
        Assert.Equal(4, await context.TradovateImportedExecutions.CountAsync());

        var history = database.ServiceProvider.GetRequiredService<IImportHistory>();
        var latest = Assert.Single((await history.ReadAsync(0, 1)).Items);
        var earlier = Assert.Single((await history.ReadAsync(1, 1)).Items);
        Assert.Equal((accountId, ImportedAt.AddMinutes(1), "Tradovate", "Performance"),
            (latest.TradingAccountId, latest.ImportedAtUtc, latest.Provider, latest.Mode));
        Assert.Equal((1, 0, 1, 0), (latest.Imported, latest.Updated, latest.Skipped, latest.CreatedInstruments));
        Assert.Equal(1, earlier.CreatedInstruments);
        Assert.NotEqual(earlier.SourceSha256, latest.SourceSha256);
        Assert.Null(latest.FillsSha256);
        Assert.Null(latest.CashSha256);
        Assert.Equal(Assert.Single(result.ImportedTradeIds), Assert.Single(await history.ReadTradesAsync(latest.Id, 0, 2)).TradeId);
        await history.ForgetAsync(latest.Id);
        Assert.Empty(await history.ReadTradesAsync(latest.Id, 0, 1));
        Assert.Equal(earlier, Assert.Single((await history.ReadAsync(0, 2)).Items));
        Assert.Equal(TradovateImportStatus.NoChanges, (await store.ImportAsync(new(mixed, ImportedAt.AddMinutes(2)))).Status);
        Assert.Equal(2, await context.Trades.CountAsync());
        Assert.Single(context.ImportBatches);
    }

    [Fact]
    public async Task CandidateIdentitiesAcrossMultiplePersistedTradesBlockImport()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();
        TradovateImportPreparationResult candidateA = Preparation(
            accountId, "BUY-A", "SELL-A");
        TradovateImportPreparationResult candidateB = Preparation(
            accountId, "BUY-B", "SELL-B");
        await store.ImportAsync(new TradovateImportRequest(candidateA, ImportedAt));
        await store.ImportAsync(new TradovateImportRequest(
            candidateB, ImportedAt.AddMinutes(1)));
        TradovatePreparedExecution entry = candidateA.PreparedExecutions[0];
        TradovatePreparedExecution exit = candidateB.PreparedExecutions[1];
        TradovatePreparedTradeCandidate crossTrade = candidateA.PreparedCandidates[0] with
        {
            OrderedExecutions = [entry, exit],
        };
        var conflicting = new TradovateImportPreparationResult(
            candidateA.AccountSnapshot,
            candidateA.InstrumentResolution,
            [entry, exit],
            [crossTrade],
            [],
            TradovateImportPreparationStatus.ReadyForPreview);

        TradovateImportResult result = await store.ImportAsync(
            new TradovateImportRequest(conflicting, ImportedAt.AddMinutes(2)));

        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        Assert.Equal(
            TradovateImportConflictCodes.DeduplicationConflict,
            result.ConflictCode);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(2, await context.Trades.CountAsync());
        Assert.Equal(4, await context.TradovateImportedExecutions.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletingImportedTradeCascadesIdentitiesAndAllowsReimport(bool bulk)
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        TradovateImportPreparationResult preparation = Preparation(accountId);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();
        TradovateImportResult first = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt));

        ITradeDeletionStore deletionStore = database.ServiceProvider
            .GetRequiredService<ITradeDeletionStore>();
        if (bulk)
        {
            var all = database.ServiceProvider.GetRequiredService<IAccountTradeDeletionStore>();
            Assert.Equal(AccountTradeDeletionStatus.Deleted, (await all.DeleteAsync((await all.PrepareAsync(accountId))!)).Status);
            Assert.Null(await database.ServiceProvider.GetRequiredService<ITradeDetailReader>().GetByIdAsync(first.ImportedTradeIds[0]));
        }
        else Assert.NotNull(await deletionStore.DeleteAsync(first.ImportedTradeIds[0]));

        TradovateImportResult reimport = await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt.AddMinutes(1)));

        Assert.Equal(TradovateImportStatus.Imported, reimport.Status);
        Assert.Equal(0, reimport.CreatedInstrumentCount);
        Assert.NotEqual(first.ImportedTradeIds[0], reimport.ImportedTradeIds[0]);
        Assert.Equal(TradovateImportStatus.NoChanges, (await store.ImportAsync(
            new TradovateImportRequest(preparation, ImportedAt.AddMinutes(2)))).Status);
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Equal(1, await context.Trades.CountAsync());
        Assert.Equal(2, await context.TradovateImportedExecutions.CountAsync());
        var history = database.ServiceProvider.GetRequiredService<IImportHistory>();
        var batches = (await history.ReadAsync(0, 3)).Items;
        Assert.Equal(2, batches.Count);
        Assert.Equal(batches[0].SourceSha256, batches[1].SourceSha256);
        Assert.Null(Assert.Single(await history.ReadTradesAsync(batches[1].Id, 0, 1)).TradeId);
        Assert.Equal(reimport.ImportedTradeIds[0], Assert.Single(await history.ReadTradesAsync(batches[0].Id, 0, 1)).TradeId);
        await deletionStore.DeleteAsync(reimport.ImportedTradeIds[0]);
        await database.ServiceProvider.GetRequiredService<PersonalTradingJournal.Application.Accounts.ITradingAccountDeletionStore>()
            .DeleteAsync(accountId);
        Assert.Empty(context.ImportBatches);
        Assert.Empty(context.ImportBatchTrades);
    }

    [Fact]
    public async Task PreCancelledTokenPreventsImport()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ImportAsync(
            new TradovateImportRequest(Preparation(accountId), ImportedAt),
            source.Token));

        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Empty(await context.Trades.ToArrayAsync());
    }

    [Fact]
    public async Task PersistenceFailureAfterStagingRollsBackEveryImportOwnedWrite()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid accountId = await SeedAccountAsync(database);
        await using (JournalDbContext triggerContext =
                     await database.ContextFactory.CreateDbContextAsync())
        {
            await triggerContext.Database.ExecuteSqlRawAsync(
                """
                CREATE TRIGGER ForceTradovateIdentityFailure
                BEFORE INSERT ON TradovateImportedExecutions
                BEGIN
                    SELECT RAISE(ABORT, 'forced test failure');
                END;
                """);
        }
        ITradovateImportStore store = database.ServiceProvider
            .GetRequiredService<ITradovateImportStore>();

        await Assert.ThrowsAsync<DbUpdateException>(() => store.ImportAsync(
            new TradovateImportRequest(Preparation(accountId), ImportedAt)));

        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        Assert.Empty(await context.Instruments.ToArrayAsync());
        Assert.Empty(await context.Trades.ToArrayAsync());
        Assert.Empty(await context.TradeExecutions.ToArrayAsync());
        Assert.Empty(await context.TradeBrowse.ToArrayAsync());
        Assert.Empty(await context.TradovateImportedExecutions.ToArrayAsync());
    }

    [Fact]
    public async Task ChangedAccountCannotAcceptReviewedPreparation()
    {
        await using var database = await ReaderTestDatabase.CreateAsync();
        var id = await SeedAccountAsync(database);
        var request = new TradovateImportRequest(Preparation(id), ImportedAt);
        await using var db = database.ContextFactory.CreateDbContext();
        var account = await db.TradingAccounts.SingleAsync();
        account.ExternalAccountId = "CHANGED";
        await db.SaveChangesAsync();

        var result = await database.ServiceProvider.GetRequiredService<ITradovateImportStore>().ImportAsync(request);
        AssertBlockedReferenceDataWithoutImportRows(result, database);
        Assert.Empty(db.Instruments);
    }

    [Fact]
    public async Task ReplayUsesFullContractWithoutCaseAndBlocksHistoricalCollisions()
    {
        await using var database = await ReaderTestDatabase.CreateAsync();
        var id = await SeedAccountAsync(database);
        var request = new TradovateImportRequest(Preparation(id), ImportedAt);
        var store = database.ServiceProvider.GetRequiredService<ITradovateImportStore>();
        Assert.Equal(TradovateImportStatus.Imported, (await store.ImportAsync(request)).Status);
        await using var db = database.ContextFactory.CreateDbContext();
        await db.TradovateImportedExecutions.ExecuteUpdateAsync(u => u.SetProperty(e => e.BrokerSymbol, "mnqu6"));
        await db.TradeExecutions.ExecuteUpdateAsync(u => u.SetProperty(e => e.BrokerSymbol, "mnqu6"));
        Assert.Equal(TradovateImportStatus.NoChanges, (await store.ImportAsync(request)).Status);
        Assert.Single(db.Trades);

        var old = await db.TradovateImportedExecutions.AsNoTracking().FirstAsync();
        old.TradeExecutionId = Guid.NewGuid();
        old.BrokerSymbol = "MNQU6";
        db.TradovateImportedExecutions.Add(old);
        await db.SaveChangesAsync();
        Assert.Equal(TradovateImportStatus.Blocked, (await store.ImportAsync(request)).Status);
        Assert.Single(db.Trades);
        Assert.Equal(3, await db.TradovateImportedExecutions.CountAsync());
    }

    [Fact]
    public async Task CancellationAfterSqlFlushRollsBackBeforeCommit()
    {
        await using var database = await ReaderTestDatabase.CreateAsync();
        var id = await SeedAccountAsync(database);
        await using var reader = database.ContextFactory.CreateDbContext();
        using var cancellation = new CancellationTokenSource();
        var factory = new CancelFactory(new DbContextOptionsBuilder<JournalDbContext>()
            .UseSqlite(reader.Database.GetDbConnection().ConnectionString)
            .AddInterceptors(new CancelAfterFlush(cancellation)).Options);
        var store = new Infrastructure.Imports.Tradovate.TradovateImportStore(factory);
        var request = new TradovateImportRequest(Preparation(id), ImportedAt);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ImportAsync(request, cancellation.Token));
        Assert.Empty(reader.Trades);
        Assert.Empty(reader.Instruments);
        Assert.Empty(reader.TradeExecutions);
        Assert.Empty(reader.TradeBrowse);
        Assert.Empty(reader.TradovateImportedExecutions);
        Assert.Empty(reader.ImportBatches);
        Assert.Empty(reader.ImportBatchTrades);
        Assert.Equal(TradovateImportStatus.Imported, (await store.ImportAsync(request)).Status);
    }

    [Fact]
    public async Task CancellationBetweenWriteBatchesRollsBackInstrumentAndAllFiveHundredTrades()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var id = await SeedAccountAsync(db);
        await using var reader = db.ContextFactory.CreateDbContext();
        using var cancellation = new CancellationTokenSource();
        var factory = new CancelFactory(new DbContextOptionsBuilder<JournalDbContext>()
            .UseSqlite(reader.Database.GetDbConnection().ConnectionString)
            .AddInterceptors(new CancelAfterFlush(cancellation, 1000)).Options);
        var store = new Infrastructure.Imports.Tradovate.TradovateImportStore(factory);
        var first = Preparation(id);
        var candidates = Enumerable.Range(1, 501).Select(i =>
            Preparation(id, $"B{i}", $"S{i}").PreparedCandidates.Single() with { SourceRecordIndices = [i] }).ToArray();
        var preparation = new TradovateImportPreparationResult(first.AccountSnapshot, first.InstrumentResolution,
            candidates.SelectMany(c => c.OrderedExecutions), candidates, [], first.Status);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.ImportAsync(new(preparation, ImportedAt), cancellation.Token));
        Assert.Empty(reader.Trades);
        Assert.Empty(reader.Instruments);
        Assert.Empty(reader.TradeExecutions);
        Assert.Empty(reader.TradeBrowse);
        Assert.Empty(reader.TradovateImportedExecutions);
        Assert.Empty(reader.ImportBatches);
        Assert.Empty(reader.ImportBatchTrades);
    }

    [Fact]
    public async Task VerifiedReviewLoadsBothReversalTradesWithOneSetOfQueries()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var request = await TradovateVerifiedCostTests.Prepare(db);
        await using var reader = db.ContextFactory.CreateDbContext();
        int commands = 0;
        var factory = new CancelFactory(new DbContextOptionsBuilder<JournalDbContext>()
            .UseSqlite(reader.Database.GetDbConnection().ConnectionString)
            .LogTo(_ => commands++, [RelationalEventId.CommandExecuted]).Options);
        var store = new Infrastructure.Imports.Tradovate.TradovateImportStore(factory);
        Assert.Equal(2, (await store.ImportAsync(request with { CostSources = null })).ImportedTradeCount);
        commands = 0;
        var review = await store.InspectAsync(request);
        Assert.Equal(2, review.Rows.Count);
        Assert.Equal(5, commands); // Ledger, Trades, executions, projections and cross-provider warning.
        Assert.All(reader.TradeExecutions, e => Assert.Null(e.Commission));
    }

    private sealed class CancelFactory(DbContextOptions<JournalDbContext> options) : IDbContextFactory<JournalDbContext>
    {
        public JournalDbContext CreateDbContext() => new(options);
    }

    private sealed class CancelAfterFlush(CancellationTokenSource cancellation, int expected = 2) : SaveChangesInterceptor
    {
        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data, int result,
            CancellationToken cancellationToken = default)
        {
            var context = (JournalDbContext)data.Context!;
            Assert.Equal(expected, await context.TradovateImportedExecutions.CountAsync(cancellationToken));
            cancellation.Cancel();
            return result;
        }
    }

    private static async Task<Guid> SeedAccountAsync(ReaderTestDatabase database)
    {
        Guid accountId = Guid.NewGuid();
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        context.TradingAccounts.Add(new TradingAccountRecord
        {
            Id = accountId,
            Name = "Tradovate",
            AccountType = TradingAccountType.Personal,
            ProviderName = "Tradovate",
            ExternalAccountId = "SIM-1",
            Currency = "USD",
            IsActive = true,
            CreatedAtUtc = ImportedAt.AddDays(-1),
            UpdatedAtUtc = ImportedAt.AddDays(-1),
        });
        await context.SaveChangesAsync();
        return accountId;
    }

    private static async Task<Guid> SeedInstrumentAsync(
        ReaderTestDatabase database,
        decimal tickValue,
        string symbol = "MNQ")
    {
        Guid instrumentId = Guid.NewGuid();
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        context.Instruments.Add(new InstrumentRecord
        {
            Id = instrumentId,
            Symbol = symbol,
            DisplayName = "Current MNQ",
            AssetClass = AssetClass.Futures,
            Exchange = "Current exchange",
            Currency = "USD",
            TickSize = 0.25m,
            TickValue = tickValue,
            IsActive = false,
            CreatedAtUtc = ImportedAt.AddDays(-1),
            UpdatedAtUtc = ImportedAt.AddDays(-1),
        });
        await context.SaveChangesAsync();
        return instrumentId;
    }

    private static async Task DeleteInstrumentAsync(
        ReaderTestDatabase database,
        Guid instrumentId)
    {
        await using JournalDbContext context =
            await database.ContextFactory.CreateDbContextAsync();
        context.Instruments.Remove(await context.Instruments.SingleAsync(item =>
            item.Id == instrumentId));
        await context.SaveChangesAsync();
    }

    private static void AssertBlockedReferenceDataWithoutImportRows(
        TradovateImportResult result,
        ReaderTestDatabase database)
    {
        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        Assert.Equal(
            TradovateImportConflictCodes.ReferenceDataChanged,
            result.ConflictCode);

        using JournalDbContext context = database.ContextFactory.CreateDbContext();
        Assert.Empty(context.Trades);
        Assert.Empty(context.TradeExecutions);
        Assert.Empty(context.TradeBrowse);
        Assert.Empty(context.TradovateImportedExecutions);
    }

    private static TradovateImportPreparationResult Preparation(
        Guid accountId,
        string entryExternalId = "BUY-1",
        string exitExternalId = "SELL-1")
    {
        var proposal = new TradovateInstrumentCreationProposal(
            "MNQ", "Micro Nasdaq", AssetClass.Futures, "CME", "USD",
            0.25m, 0.50m, ["MNQU6"], "Verified test profile");
        var resolution = new TradovateInstrumentResolutionResult(
            [new TradovateBrokerSymbolMapping(
                "MNQU6", "MNQ", TradovateInstrumentResolutionStatus.ProposedCreation,
                null, null, [])],
            [new TradovateCanonicalInstrumentResolution(
                "MNQ", ["MNQU6"], 0.25m,
                TradovateInstrumentResolutionStatus.ProposedCreation,
                null, null, [], proposal, [], "USD")],
            [],
            TradovateInstrumentResolutionOverallStatus.ReadyForPreview);
        TradovatePreparedExecution entry = Prepared(
            ExecutionSide.Buy, entryExternalId, 100m, ImportedAt.AddHours(-1));
        TradovatePreparedExecution exit = Prepared(
            ExecutionSide.Sell, exitExternalId, 101m, ImportedAt.AddMinutes(-59));
        var account = new TradovateImportAccountSnapshot(
            accountId, "Tradovate", TradingAccountType.Personal,
            "Tradovate", "SIM-1", "USD", true);
        var candidate = new TradovatePreparedTradeCandidate(
            "MNQU6", "MNQ", null, proposal, accountId, TradeDirection.Long,
            [entry, exit], entry.ExecutedAtUtc, exit.ExecutedAtUtc,
            entry.ExecutedAtUtc.ToOffset(TimeSpan.FromHours(-4)),
            exit.ExecutedAtUtc.ToOffset(TimeSpan.FromHours(-4)), [1]);
        return new TradovateImportPreparationResult(
            account, resolution, [entry, exit], [candidate], [],
            TradovateImportPreparationStatus.ReadyForPreview);
    }

    private static TradovateImportPreparationResult ExistingPreparation(
        TradovateImportPreparationResult proposed,
        Guid instrumentId,
        decimal expectedTickValue)
    {
        var snapshot = new TradovateExistingInstrumentSnapshot(
            "Preview MNQ",
            AssetClass.Futures,
            "Preview exchange",
            "USD",
            0.25m,
            expectedTickValue);
        var resolution = new TradovateInstrumentResolutionResult(
            [new TradovateBrokerSymbolMapping(
                "MNQU6", "MNQ", TradovateInstrumentResolutionStatus.ExistingInstrument,
                instrumentId, false, [])],
            [new TradovateCanonicalInstrumentResolution(
                "MNQ", ["MNQU6"], 0.25m,
                TradovateInstrumentResolutionStatus.ExistingInstrument,
                instrumentId, false, [instrumentId], null, [], "USD", snapshot)],
            [],
            TradovateInstrumentResolutionOverallStatus.ReadyForPreview);
        TradovatePreparedTradeCandidate candidate = proposed.PreparedCandidates[0] with
        {
            ExistingInstrumentId = instrumentId,
            InstrumentCreationProposal = null,
        };
        return new TradovateImportPreparationResult(
            proposed.AccountSnapshot,
            resolution,
            proposed.PreparedExecutions,
            [candidate],
            [],
            TradovateImportPreparationStatus.ReadyForPreview);
    }

    private static TradovatePreparedExecution Prepared(
        ExecutionSide side,
        string externalId,
        decimal price,
        DateTimeOffset utc) =>
        new(
            "MNQU6", side, externalId, 1m, price,
            DateTime.SpecifyKind(utc.DateTime, DateTimeKind.Unspecified),
            TradingTimePolicy.TradovateSourceTimeZoneId,
            utc,
            utc.ToOffset(TimeSpan.FromHours(-4)).DateTime,
            TimeSpan.FromHours(-4),
            TradingTimePolicy.TradingTimeZoneId,
            [1], [2]);
}
