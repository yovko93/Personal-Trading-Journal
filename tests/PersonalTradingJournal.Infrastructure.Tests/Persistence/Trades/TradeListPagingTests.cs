using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Trades;

public sealed partial class TradeListPagingTests
{
    private static readonly DateTimeOffset CreatedAtUtc =
        new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AccountFilteringPrecedesCountAndPagingAndIncludesInactiveAccountsAndOpenTrades()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        var (archive, instrument) = await PersistReferencesAsync(database, "Archive", "ARCH");
        var (other, _) = await PersistReferencesAsync(database, "Other", "OTHER", "2");
        archive.Deactivate(CreatedAtUtc.AddHours(1));
        await database.ServiceProvider.GetRequiredService<ITradingAccountStore>().UpdateAsync(archive);
        var expected = new List<Guid>();
        for (int i = 0; i < 12; i++)
        {
            Guid id = Guid.NewGuid();
            expected.Insert(0, id);
            await PersistTradeAsync(database, OpenTrade(archive.Id, instrument.Id, id, CreatedAtUtc.AddMinutes(i), 1m, 100m));
            await PersistTradeAsync(database, OpenTrade(other.Id, instrument.Id, Guid.NewGuid(), CreatedAtUtc.AddDays(1).AddMinutes(i), 1m, 100m));
        }
        ITradeListReader reader = GetReader(database);
        var page = await reader.GetPageAsync(new(1, 10, TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Descending, archive.Id));
        Assert.Equal(12, page.TotalCount);
        Assert.Equal(expected.Take(10), page.Items.Select(t => t.Id));
        Assert.All(page.Items, t => { Assert.Equal(archive.Id, t.TradingAccountId); Assert.Equal(TradeStatus.Open, t.Status); });
        var missing = await reader.GetPageAsync(new(1, 10, TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Descending, Guid.NewGuid()));
        Assert.Empty(missing.Items);
        Assert.Equal(0, missing.TotalCount);
    }

    [Fact]
    public async Task GetPageAsyncPaginatesAllTradesWithoutDuplicates()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingAccount account, Instrument instrument) = await PersistReferencesAsync(database);
        var expectedIds = new HashSet<Guid>();
        for (int index = 0; index < 45; index++)
        {
            Guid id = Guid.Parse($"00000000-0000-0000-0000-{index + 1:D12}");
            expectedIds.Add(id);
            await PersistTradeAsync(database, OpenTrade(
                account.Id,
                instrument.Id,
                id,
                CreatedAtUtc.AddMinutes(index),
                index + 1m,
                100m + index));
        }

        ITradeListReader reader = GetReader(database);
        TradeListPage first = await reader.GetPageAsync(Query(1));
        TradeListPage second = await reader.GetPageAsync(Query(2));
        TradeListPage third = await reader.GetPageAsync(Query(3));

        Assert.Equal(20, first.Items.Count);
        Assert.Equal(20, second.Items.Count);
        Assert.Equal(5, third.Items.Count);
        Assert.All([first, second, third], page => Assert.Equal(45, page.TotalCount));
        Guid[] actualIds = first.Items.Concat(second.Items).Concat(third.Items)
            .Select(item => item.Id)
            .ToArray();
        Assert.Equal(45, actualIds.Distinct().Count());
        Assert.True(expectedIds.SetEquals(actualIds));
        Assert.Equal(Enumerable.Range(1, 45).Reverse().Select(value => (decimal)value),
            first.Items.Concat(second.Items).Concat(third.Items).Select(item => item.Size));
        Assert.Empty((await reader.GetPageAsync(Query(4))).Items);
    }

    [Fact]
    public async Task OpenedSortSupportsBothDirectionsAndTradeIdTieBreaker()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingAccount account, Instrument instrument) = await PersistReferencesAsync(database);
        Guid lowerId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        Guid higherId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        Guid newestId = Guid.Parse("00000000-0000-0000-0000-000000000003");
        DateTimeOffset tiedTime = CreatedAtUtc.AddDays(2);
        await PersistTradeAsync(database, OpenTrade(
            account.Id, instrument.Id, higherId, tiedTime, 1m, 100m));
        await PersistTradeAsync(database, OpenTrade(
            account.Id, instrument.Id, newestId, tiedTime.AddDays(1), 1m, 100m));
        await PersistTradeAsync(database, OpenTrade(
            account.Id, instrument.Id, lowerId, tiedTime, 1m, 100m));

        ITradeListReader reader = GetReader(database);
        TradeListPage ascending = await reader.GetPageAsync(Query(
            1,
            TradeListSortColumn.OpenedAtUtc,
            TradeListSortDirection.Ascending));
        TradeListPage descending = await reader.GetPageAsync(Query(
            1,
            TradeListSortColumn.OpenedAtUtc,
            TradeListSortDirection.Descending));

        Assert.Equal([lowerId, higherId, newestId], ascending.Items.Select(x => x.Id));
        Assert.Equal([newestId, lowerId, higherId], descending.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task LiveInstrumentAndAccountLabelsSortInBothDirections()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingAccount alpha, Instrument es) = await PersistReferencesAsync(
            database, "Alpha", "ES");
        (TradingAccount zulu, Instrument nq) = await PersistReferencesAsync(
            database, "Zulu", "NQ", "2");
        Guid firstId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        Guid secondId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        Guid thirdId = Guid.Parse("00000000-0000-0000-0000-000000000003");
        await PersistTradeAsync(database, OpenTrade(
            zulu.Id, es.Id, thirdId, CreatedAtUtc, 1m, 100m));
        await PersistTradeAsync(database, OpenTrade(
            alpha.Id, nq.Id, secondId, CreatedAtUtc, 1m, 100m));
        await PersistTradeAsync(database, OpenTrade(
            alpha.Id, es.Id, firstId, CreatedAtUtc, 1m, 100m));

        ITradeListReader reader = GetReader(database);
        TradeListPage instrumentAsc = await reader.GetPageAsync(Query(
            1, TradeListSortColumn.Instrument, TradeListSortDirection.Ascending));
        TradeListPage instrumentDesc = await reader.GetPageAsync(Query(
            1, TradeListSortColumn.Instrument, TradeListSortDirection.Descending));
        TradeListPage accountAsc = await reader.GetPageAsync(Query(
            1, TradeListSortColumn.Account, TradeListSortDirection.Ascending));
        TradeListPage accountDesc = await reader.GetPageAsync(Query(
            1, TradeListSortColumn.Account, TradeListSortDirection.Descending));

        Assert.Equal([firstId, thirdId, secondId], instrumentAsc.Items.Select(x => x.Id));
        Assert.Equal([secondId, firstId, thirdId], instrumentDesc.Items.Select(x => x.Id));
        Assert.Equal([firstId, secondId, thirdId], accountAsc.Items.Select(x => x.Id));
        Assert.Equal([thirdId, firstId, secondId], accountDesc.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task SizeAndOpenQuantitySortNumericallyInBothDirections()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingAccount account, Instrument instrument) = await PersistReferencesAsync(database);
        decimal[] prices = [10m, 1.20m, 29131.25m, 2m, 1.25m];
        decimal[] quantities = [10m, 1m, 2m, 5m, 3m];
        for (int index = 0; index < prices.Length; index++)
        {
            await PersistTradeAsync(database, OpenTrade(
                account.Id,
                instrument.Id,
                Guid.NewGuid(),
                CreatedAtUtc.AddMinutes(index),
                quantities[index],
                prices[index]));
        }

        ITradeListReader reader = GetReader(database);
        TradeListPage sizeAsc = await reader.GetPageAsync(Query(
            1,
            TradeListSortColumn.Size,
            TradeListSortDirection.Ascending));
        TradeListPage sizeDesc = await reader.GetPageAsync(Query(
            1,
            TradeListSortColumn.Size,
            TradeListSortDirection.Descending));
        TradeListPage quantityAsc = await reader.GetPageAsync(Query(
            1,
            TradeListSortColumn.OpenQuantity,
            TradeListSortDirection.Ascending));
        TradeListPage quantityDesc = await reader.GetPageAsync(Query(
            1,
            TradeListSortColumn.OpenQuantity,
            TradeListSortDirection.Descending));

        Assert.Equal(quantities.Order(), sizeAsc.Items.Select(x => x.Size));
        Assert.Equal(quantities.OrderDescending(), sizeDesc.Items.Select(x => x.Size));
        Assert.Equal(quantities.Order(), quantityAsc.Items.Select(x => x.OpenQuantity));
        Assert.Equal(quantities.OrderDescending(), quantityDesc.Items.Select(x => x.OpenQuantity));
    }

    [Fact]
    public async Task SizeSortUsesPeakExposureWithExactFractionsAndStableFilteredPages()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var (account, instrument) = await PersistReferencesAsync(db);
        var (other, _) = await PersistReferencesAsync(db, "Other", "NQ", "2");
        Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
        var id = Id(4);
        var at = CreatedAtUtc;
        // Short, reduce, add, close. Total entries 4, peak 3, remaining quantity 0.
        await PersistTradeAsync(db, Trade.Rehydrate(id, account.Id, instrument.Id,
            new TradePricingSnapshot(1m, "USD"), null,
            [Execution(id, 1, at, ExecutionSide.Sell, 2m, 100m),
             Execution(id, 2, at, ExecutionSide.Buy, 1m, 100m),
             Execution(id, 3, at, ExecutionSide.Sell, 2m, 100m),
             Execution(id, 4, at, ExecutionSide.Buy, 3m, 100m)], at, at));
        const decimal above = 3.000000000000000001m;
        await PersistTradeAsync(db, OpenTrade(account.Id, instrument.Id, Id(1), at, above, 100m));
        await PersistTradeAsync(db, OpenTrade(account.Id, instrument.Id, Id(2), at, 3m, 100m));
        await PersistTradeAsync(db, OpenTrade(account.Id, instrument.Id, Id(3), at, 2.5m, 100m));
        await PersistTradeAsync(db, OpenTrade(other.Id, instrument.Id, Id(5), at, 7m, 100m));
        await PersistTradeAsync(db, OpenTrade(account.Id, instrument.Id, Id(6), at, 1m, 100m));
        var cohort = new TradeIdCohort([Id(1), Id(2), Id(3), Id(4), Id(5)]);
        var reader = GetReader(db);
        foreach (var direction in Enum.GetValues<TradeListSortDirection>())
        {
            Task<TradeListPage> Read(int page) => reader.GetPageAsync(new(
                page, 2, TradeListSortColumn.Size, direction, account.Id, cohort));
            var first = await Read(1);
            var second = await Read(2);
            Assert.Equal(4, first.TotalCount);
            Assert.Equal(4, second.TotalCount);
            var items = first.Items.Concat(second.Items).ToArray();
            bool ascending = direction == TradeListSortDirection.Ascending;
            Assert.Equal(ascending ? new[] { Id(3), Id(2), Id(4), Id(1) } : [Id(1), Id(2), Id(4), Id(3)],
                items.Select(x => x.Id));
            Assert.Equal(ascending ? new[] { 2.5m, 3m, 3m, above } : [above, 3m, 3m, 2.5m],
                items.Select(x => x.Size));
        }
    }

    [Fact]
    public async Task NetPnlSortsExactlyWithNullAlwaysLast()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingAccount account, Instrument instrument) = await PersistReferencesAsync(database);
        decimal[] outcomes = [-100m, -2m, 0m, 2m, 100m];
        for (int index = 0; index < outcomes.Length; index++)
        {
            await PersistTradeAsync(database, ClosedTrade(
                account.Id,
                instrument.Id,
                Guid.NewGuid(),
                CreatedAtUtc.AddMinutes(index),
                outcomes[index]));
        }

        await PersistTradeAsync(database, OpenTrade(
            account.Id,
            instrument.Id,
            Guid.NewGuid(),
            CreatedAtUtc.AddHours(1),
            1m,
            100m));

        ITradeListReader reader = GetReader(database);
        TradeListPage ascending = await reader.GetPageAsync(Query(
            1, TradeListSortColumn.NetPnL, TradeListSortDirection.Ascending));
        TradeListPage descending = await reader.GetPageAsync(Query(
            1, TradeListSortColumn.NetPnL, TradeListSortDirection.Descending));

        Assert.Equal(
            outcomes.Cast<decimal?>().Append(null),
            ascending.Items.Select(x => x.NetPnL));
        Assert.Equal(
            outcomes.OrderDescending().Cast<decimal?>().Append(null),
            descending.Items.Select(x => x.NetPnL));
    }

    [Fact]
    public async Task GlobalSortIsAppliedBeforeCrossPageSkipAndTake()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        (TradingAccount account, Instrument instrument) = await PersistReferencesAsync(database);
        decimal[] shuffledSizes = Enumerable.Range(1, 35)
            .Select(value => (decimal)value)
            .OrderBy(value => (value * 17m) % 37m)
            .ToArray();
        foreach (decimal size in shuffledSizes)
        {
            await PersistTradeAsync(database, OpenTrade(
                account.Id,
                instrument.Id,
                Guid.NewGuid(),
                CreatedAtUtc.AddMinutes((double)size),
                size,
                100m));
        }

        ITradeListReader reader = GetReader(database);
        TradeListPage first = await reader.GetPageAsync(Query(
            1,
            TradeListSortColumn.Size,
            TradeListSortDirection.Ascending));
        TradeListPage second = await reader.GetPageAsync(Query(
            2,
            TradeListSortColumn.Size,
            TradeListSortDirection.Ascending));

        Assert.Equal(
            Enumerable.Range(1, 35).Select(value => (decimal)value),
            first.Items.Concat(second.Items).Select(item => item.Size));
    }

    [Theory]
    [InlineData(3, 8, 23, 23)]
    [InlineData(11, 1, 22, 25)]
    public async Task TradingDateIncludesPreviousEveningThroughNextCutoffExclusively(
        int month, int day, int startHourUtc, int hours)
    {
        var date = new DateOnly(2026, month, day);
        var period = TradeClosurePeriod.For(TradePeriodFilter.Day, date)!;
        var start = new DateTimeOffset(2026, month, day, startHourUtc, 0, 0, TimeSpan.Zero).AddDays(-1);
        Assert.Equal(start, period.FromUtc);
        Assert.Equal(start.AddHours(hours), period.BeforeUtc);
        await using var db = await ReaderTestDatabase.CreateAsync();
        var (account, instrument) = await PersistReferencesAsync(db);
        DateTimeOffset[] closes = [start.AddTicks(-1), start, period.BeforeUtc.AddTicks(-1), period.BeforeUtc];
        foreach (var close in closes)
            await PersistTradeAsync(db, ClosedTrade(account.Id, instrument.Id, Guid.NewGuid(), close.AddMinutes(-1), 0));
        await PersistTradeAsync(db, OpenTrade(account.Id, instrument.Id, Guid.NewGuid(), start, 1, 100));
        var page = await GetReader(db).GetPageAsync(new(1, 10, TradeListSortColumn.OpenedAtUtc,
            TradeListSortDirection.Ascending, closurePeriod: period));
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(closes[1..3], page.Items.Select(x => x.ClosedAtUtc!.Value));
    }

    [Fact]
    public async Task CombinedFiltersClassifyEffectiveNetBeforeCountSortAndPaging()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var (account, instrument) = await PersistReferencesAsync(db);
        var (otherAccount, otherInstrument) = await PersistReferencesAsync(db, "Other", "NQ", "2");
        var setupId = Guid.NewGuid();
        await using (var context = await db.ContextFactory.CreateDbContextAsync())
        {
            context.TradingSetups.Add(new PersonalTradingJournal.Infrastructure.Persistence.Records.TradingSetupRecord
            {
                Id = setupId, Name = "Historical setup", IsActive = false,
                CreatedAtUtc = CreatedAtUtc, UpdatedAtUtc = CreatedAtUtc,
            });
            await context.SaveChangesAsync();
        }
        var period = TradeClosurePeriod.For(TradePeriodFilter.Week, new(2026, 9, 6))!;
        Assert.Equal(new DateOnly(2026, 8, 31), period.First);
        Assert.Equal(new DateOnly(2026, 9, 6), period.Last);
        var month = TradeClosurePeriod.For(TradePeriodFilter.Month, period.First)!;
        Assert.Equal(new DateOnly(2026, 8, 1), month.First);
        Assert.Equal(period.First, month.Last);

        async Task<Guid> Add(decimal gross, decimal? commission, int minute,
            Guid? accountId = null, Guid? instrumentId = null, bool assigned = true)
        {
            Guid id = Guid.NewGuid();
            var at = period.FromUtc.AddMinutes(minute);
            var trade = Trade.Rehydrate(id, accountId ?? account.Id, instrumentId ?? instrument.Id,
                new TradePricingSnapshot(1m, "USD"), assigned ? setupId : null,
                [Execution(id, 1, at, ExecutionSide.Buy, 1m, 100m, commission),
                 Execution(id, 2, at.AddMinutes(1), ExecutionSide.Sell, 1m, 100m + gross)],
                at, at.AddMinutes(1));
            await PersistTradeAsync(db, trade);
            return id;
        }
        var estimate = await Add(3, null, 2);
        var verified = await Add(3, 1, 3);
        var loss = await Add(3, 4, 4);
        var zero = await Add(3, 3, 5);
        var estimatedZero = await Add(0, null, 6);
        await Add(9, 0, -5);
        await Add(9, 0, 7, accountId: otherAccount.Id);
        await Add(9, 0, 8, instrumentId: otherInstrument.Id);
        var unassigned = await Add(8, 0, 9, assigned: false);
        account.Deactivate(CreatedAtUtc.AddDays(1));
        instrument.Deactivate(CreatedAtUtc.AddDays(1));
        await db.ServiceProvider.GetRequiredService<ITradingAccountStore>().UpdateAsync(account);
        await db.ServiceProvider.GetRequiredService<IInstrumentStore>().UpdateAsync(instrument);

        Task<TradeListPage> Read(TradeOutcomeFilter outcome, int page = 1, int size = 10, bool assigned = true) =>
            GetReader(db).GetPageAsync(new(page, size, TradeListSortColumn.OpenedAtUtc,
                TradeListSortDirection.Descending, account.Id, instrumentId: instrument.Id,
                closurePeriod: period, outcome: outcome, setup: new(assigned ? setupId : null)));
        var first = await Read(TradeOutcomeFilter.Profit, 1, 1);
        var second = await Read(TradeOutcomeFilter.Profit, 2, 1);
        Assert.Equal(unassigned, Assert.Single((await Read(TradeOutcomeFilter.Profit, assigned: false)).Items).Id);
        Assert.Equal(2, first.TotalCount);
        Assert.Equal(2, second.TotalCount);
        Assert.Equal(verified, Assert.Single(first.Items).Id);
        Assert.Equal(estimate, Assert.Single(second.Items).Id);
        Assert.False(first.Items[0].EffectiveNet.IsEstimated);
        Assert.True(second.Items[0].EffectiveNet.IsEstimated);
        Assert.Equal(loss, Assert.Single((await Read(TradeOutcomeFilter.Loss)).Items).Id);
        Assert.Equal([estimatedZero, zero], (await Read(TradeOutcomeFilter.Breakeven)).Items.Select(x => x.Id));
    }

    [Fact]
    public async Task MistakeDirectionAndStatusFilterBeforePagingWithoutCountingAssignmentsTwice()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var (account, instrument) = await PersistReferencesAsync(db);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid(), open = Guid.NewGuid(), shortId = Guid.NewGuid();
        var at = CreatedAtUtc;
        await PersistTradeAsync(db, ClosedTrade(account.Id, instrument.Id, first, at, 25m));
        await PersistTradeAsync(db, ClosedTrade(account.Id, instrument.Id, second, at.AddMinutes(2), -4m));
        await PersistTradeAsync(db, OpenTrade(account.Id, instrument.Id, open, at, 1m, 100m));
        await PersistTradeAsync(db, Trade.Rehydrate(shortId, account.Id, instrument.Id,
            new TradePricingSnapshot(1m, "USD"), null,
            [Execution(shortId, 1, at, ExecutionSide.Sell, 2m, 100m)], at, at));
        Guid fomo = Guid.NewGuid(), late = Guid.NewGuid();
        await using (var context = await db.ContextFactory.CreateDbContextAsync())
        {
            foreach (var id in new[] { fomo, late })
                context.TradingMistakes.Add(new()
                {
                    Id = id, Name = id == fomo ? "FOMO" : "Late", IsActive = id == late,
                    CreatedAtUtc = at, UpdatedAtUtc = at,
                });
            foreach (var (tradeId, mistakeId) in new[] { (first, fomo), (first, late), (second, late), (shortId, late) })
                context.TradeMistakes.Add(new()
                {
                    Id = Guid.NewGuid(), TradeId = tradeId, TradingMistakeId = mistakeId,
                    CreatedAtUtc = at, UpdatedAtUtc = at,
                });
            (await context.Trades.FindAsync(first))!.InitialRisk = 10m;
            await context.SaveChangesAsync();
        }
        Task<TradeListPage> Read(TradeMistakeFilter filter, TradeDirection direction = TradeDirection.Long,
            TradeStatus status = TradeStatus.Closed, int page = 1) =>
            GetReader(db).GetPageAsync(new(page, 1, TradeListSortColumn.OpenedAtUtc,
                TradeListSortDirection.Ascending, account.Id, direction: direction, status: status, mistake: filter));

        var matched = await Read(new(true));
        Assert.Equal(2, matched.TotalCount);
        Assert.Equal(2.5m, Assert.Single(matched.Items).RMultiple);
        Assert.Equal(second, Assert.Single((await Read(new(true, late), page: 2)).Items).Id);
        Assert.Equal(first, Assert.Single((await Read(new(true, fomo))).Items).Id);
        Assert.Equal(open, Assert.Single((await Read(new(false), status: TradeStatus.Open)).Items).Id);
        Assert.Equal(shortId, Assert.Single((await Read(new(true), TradeDirection.Short, TradeStatus.Open)).Items).Id);
        Assert.Empty((await Read(new(false))).Items);
    }

    private static ITradeListReader GetReader(ReaderTestDatabase database) =>
        database.ServiceProvider.GetRequiredService<ITradeListReader>();

    private static TradeListQuery Query(
        int pageNumber,
        TradeListSortColumn sortColumn = TradeListSortColumn.OpenedAtUtc,
        TradeListSortDirection sortDirection = TradeListSortDirection.Descending) =>
        new(pageNumber, 20, sortColumn, sortDirection);

    private static async Task<(TradingAccount Account, Instrument Instrument)>
        PersistReferencesAsync(
            ReaderTestDatabase database,
            string accountName = "Paging Account",
            string instrumentSymbol = "ES",
            string suffix = "1")
    {
        var account = new TradingAccount(
            accountName,
            TradingAccountType.Personal,
            "Provider",
            $"ACCOUNT-{suffix}",
            "USD",
            100000m,
            CreatedAtUtc);
        var instrument = new Instrument(
            instrumentSymbol,
            $"{instrumentSymbol} Display",
            AssetClass.Futures,
            "CME",
            "USD",
            0.01m,
            0.01m,
            CreatedAtUtc);
        await database.ServiceProvider.GetRequiredService<ITradingAccountStore>()
            .AddAsync(account);
        await database.ServiceProvider.GetRequiredService<IInstrumentStore>()
            .AddAsync(instrument);
        return (account, instrument);
    }

    private static Task PersistTradeAsync(ReaderTestDatabase database, Trade trade) =>
        database.ServiceProvider.GetRequiredService<ITradeStore>().AddAsync(trade);

    private static Trade OpenTrade(
        Guid accountId,
        Guid instrumentId,
        Guid tradeId,
        DateTimeOffset openedAtUtc,
        decimal quantity,
        decimal price) => Trade.Rehydrate(
            tradeId,
            accountId,
            instrumentId,
            new TradePricingSnapshot(1m, "USD"),
            tradingSetupId: null,
            [Execution(tradeId, 1, openedAtUtc, ExecutionSide.Buy, quantity, price)],
            openedAtUtc,
            openedAtUtc);

    private static Trade ClosedTrade(
        Guid accountId,
        Guid instrumentId,
        Guid tradeId,
        DateTimeOffset openedAtUtc,
        decimal outcome) => Trade.Rehydrate(
            tradeId,
            accountId,
            instrumentId,
            new TradePricingSnapshot(1m, "USD"),
            tradingSetupId: null,
            [
                Execution(tradeId, 1, openedAtUtc, ExecutionSide.Buy, 1m, 200m),
                Execution(
                    tradeId,
                    2,
                    openedAtUtc.AddMinutes(1),
                    ExecutionSide.Sell,
                    1m,
                    200m + outcome),
            ],
            openedAtUtc,
            openedAtUtc.AddMinutes(1));

    private static TradeExecution Execution(
        Guid tradeId,
        int sequence,
        DateTimeOffset executedAtUtc,
        ExecutionSide side,
        decimal quantity,
        decimal price,
        decimal? commission = 0m) => TradeExecution.Rehydrate(
            Guid.NewGuid(),
            tradeId,
            sequence,
            executedAtUtc,
            side,
            quantity,
            price,
            commission: commission,
            fees: 0m,
            externalExecutionId: null,
            externalOrderId: null,
            brokerSymbol: "TEST");
}
