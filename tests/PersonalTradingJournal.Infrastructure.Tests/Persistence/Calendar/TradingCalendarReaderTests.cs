using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Mapping;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Calendar;

public sealed class TradingCalendarReaderTests
{
    private static readonly DateTimeOffset Audit = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task InactiveAccountScopedMonthAndDayResultsShareHistoricalCurrenciesAndWeekendTotals()
    {
        await using ReaderTestDatabase db = await ReaderTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "Calendar historical");
        Guid other = await AddAccount(db, "Calendar other");
        Guid instrument = await AddInstrument(db);
        var store = db.ServiceProvider.GetRequiredService<ITradingAccountStore>();
        TradingAccount historical = (await store.GetByIdAsync(account))!;
        historical.Deactivate(Audit.AddDays(1));
        await store.UpdateAsync(historical);
        DateTimeOffset saturday = new(2026, 9, 5, 16, 0, 0, TimeSpan.Zero);
        await Add(db, Closed(account, instrument, saturday, -285m, null),
            Closed(account, instrument, saturday, 0m),
            Closed(account, instrument, saturday, 10m, currency: "EUR"),
            Closed(account, instrument, saturday.AddDays(1), 20m),
            Closed(other, instrument, saturday, 999m));
        var monthReader = db.ServiceProvider.GetRequiredService<ITradingCalendarReader>();
        var dayReader = db.ServiceProvider.GetRequiredService<ITradingCalendarDayReader>();
        var all = await monthReader.GetAsync(new(2026, 9));
        var allDay = await dayReader.GetAsync(TradingCalendarDayQuery.ForTradingDate(new(2026, 9, 5)));
        Assert.Equal(other, Assert.Single(allDay.Trades).TradingAccountId);
        Assert.Equal(999m, Assert.Single(TradingCalendarMonthlyPnl.From(all)).Total);
        Assert.Equal(Assert.Single(allDay.Currencies).Metrics, Assert.Single(all.Currencies).Weeks[0].Days[5].Metrics);
        Assert.Equal(1, all.Currencies[0].Weeks[0].ClosedTradeCount);
        var month = await monthReader.GetAsync(new(2026, 9, account));
        var day = await dayReader.GetAsync(TradingCalendarDayQuery.ForTradingDate(new(2026, 9, 5), account));
        Assert.Equal(3, day.ClosedTradeCount);
        Assert.All(day.Trades, t => Assert.Equal(account, t.TradingAccountId));
        foreach (string currency in new[] { "USD", "EUR" })
        {
            var bucket = month.Currencies.Single(c => c.Currency == currency);
            var week = bucket.Weeks[0];
            var daily = day.Currencies.Single(c => c.Currency == currency).Metrics;
            Assert.Equal(daily, week.Days[5].Metrics);
            Assert.Equal(currency == "USD" ? -265m : 10m, week.EffectiveNetTotal);
            Assert.Equal(currency == "USD" ? 3 : 1, week.ClosedTradeCount);
            Assert.Equal(currency == "USD" ? 2 : 1, day.Trades.Count(t => t.Currency == currency));
        }
        Assert.Empty((await monthReader.GetAsync(new(2026, 10, account))).Currencies);
        Assert.Empty((await dayReader.GetAsync(TradingCalendarDayQuery.ForTradingDate(new(2026, 10, 5), account))).Trades);
        var monthly = TradingCalendarMonthlyPnl.From(month);
        Assert.Equal(-265m, Assert.Single(monthly, m => m.Currency == "USD").Total);
        Assert.Equal(10m, Assert.Single(monthly, m => m.Currency == "EUR").Total);
        Assert.True(monthly.Single(m => m.Currency == "USD").IsEstimated);
        await using JournalDbContext check = await db.ContextFactory.CreateDbContextAsync();
        Assert.Equal(5, await check.Trades.CountAsync());
        Assert.Equal(10, await check.TradeExecutions.CountAsync());
        Assert.Empty(check.ChangeTracker.Entries());
        Assert.Contains(await db.ServiceProvider.GetRequiredService<ITradingAccountReader>().GetAllAsync(),
            a => a.Id == account && !a.IsActive);
    }

    [Fact]
    public async Task MigratedSqliteUsesNewYorkClosuresFullGridAccountFilterAndNoWrites()
    {
        await using ReaderTestDatabase db = await ReaderTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "Calendar A");
        Guid other = await AddAccount(db, "Calendar B");
        Guid instrument = await AddInstrument(db);
        // Mar 7 at 23:59 EST and Mar 8 at midnight both belong to the Mar 8 trading day.
        await Add(db, Closed(account, instrument, new(2026, 3, 8, 4, 59, 0, TimeSpan.Zero), 3m),
            Closed(account, instrument, new(2026, 3, 8, 5, 0, 0, TimeSpan.Zero), 0m),
            Closed(account, instrument, new(2026, 3, 8, 12, 0, 0, TimeSpan.Zero), -5m, null),
            Closed(account, instrument, new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero), 2m),
            Closed(other, instrument, new(2026, 3, 8, 12, 0, 0, TimeSpan.Zero), 100m),
            Closed(account, instrument, new(2026, 3, 8, 12, 0, 0, TimeSpan.Zero), 8m, currency: "EUR"),
            Open(account, instrument, new(2026, 3, 8, 12, 0, 0, TimeSpan.Zero)));

        ITradingCalendarReader reader = db.ServiceProvider.GetRequiredService<ITradingCalendarReader>();
        TradingCalendarMonth march = await reader.GetAsync(new(2026, 3, account));
        Assert.Equal(new DateOnly(2026, 2, 23), march.GridStart);
        Assert.Equal(new DateOnly(2026, 4, 5), march.GridEnd);
        var usd = Assert.Single(march.Currencies, x => x.Currency == "USD");
        TradingCalendarWeek dstWeek = Assert.Single(usd.Weeks, x => x.Monday == new DateOnly(2026, 3, 2));
        Assert.Equal(3, dstWeek.ClosedTradeCount); // Three Sunday Trades, including the estimated loss.
        Assert.Equal(-2m, dstWeek.EffectiveNetTotal);
        Assert.True(dstWeek.IsEstimated);
        Assert.Null(dstWeek.Metrics!.Net.Total);
        Assert.Null(dstWeek.Days[5].Metrics);
        Assert.Equal(-2m, dstWeek.Days[6].EffectiveNetTotal);
        Assert.Equal(3, dstWeek.Days[6].ClosedTradeCount);
        Assert.Equal(2m, usd.Weeks[2].EffectiveNetTotal); // Monday after the DST Sunday.
        Assert.Equal(8m, Assert.Single(march.Currencies, x => x.Currency == "EUR")
            .Weeks[1].EffectiveNetTotal);

        TradingCalendarMonth all = await reader.GetAsync(new(2026, 3));
        Assert.Equal(98m, Assert.Single(all.Currencies, x => x.Currency == "USD")
            .Weeks[1].EffectiveNetTotal);
        TradingCalendarMonth unavailable = await reader.GetAsync(new(2026, 3, Guid.NewGuid()));
        Assert.Empty(unavailable.Currencies);
        Assert.Equal(march.GridDates, unavailable.GridDates);

        await using JournalDbContext check = await db.ContextFactory.CreateDbContextAsync();
        Assert.Equal(7, await check.Trades.CountAsync());
        Assert.Equal(13, await check.TradeExecutions.CountAsync());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.GetAsync(new(2026, 3, account), cancellation.Token));
        Assert.Equal(7, await check.Trades.CountAsync());
    }

    [Fact]
    public async Task FallDstBoundaryUsesNewYorkDatesRatherThanFixedUtcOffset()
    {
        await using ReaderTestDatabase db = await ReaderTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "Fall DST");
        Guid instrument = await AddInstrument(db);
        await Add(db,
            Closed(account, instrument, new(2026, 11, 1, 3, 59, 0, TimeSpan.Zero), 1m), // Oct 31
            Closed(account, instrument, new(2026, 11, 1, 4, 0, 0, TimeSpan.Zero), 2m), // Nov 1 EDT
            Closed(account, instrument, new(2026, 11, 2, 4, 59, 0, TimeSpan.Zero), 3m), // Nov 1 EST
            Closed(account, instrument, new(2026, 11, 2, 5, 0, 0, TimeSpan.Zero), 4m)); // Nov 2

        TradingCalendarMonth november = await db.ServiceProvider.GetRequiredService<ITradingCalendarReader>()
            .GetAsync(new(2026, 11, account));
        TradingCalendarCurrency usd = Assert.Single(november.Currencies);
        TradingCalendarWeek first = usd.Weeks[0];
        Assert.Equal(new DateOnly(2026, 10, 26), first.Monday);
        Assert.Null(first.Days[5].Metrics);
        Assert.Equal(3m, first.Days[6].EffectiveNetTotal);
        Assert.Equal(2, first.ClosedTradeCount);
        Assert.Equal(3m, first.EffectiveNetTotal);
        Assert.Equal(7m, usd.Weeks[1].Days[0].EffectiveNetTotal);
        Assert.Equal(10m, Assert.Single(TradingCalendarMonthlyPnl.From(november)).Total);
    }

    [Theory]
    [InlineData(2026, 3, 8, -4)] // Spring DST Sunday into the next week.
    [InlineData(2026, 11, 1, -5)] // 18:12 EST belongs to November 2.
    [InlineData(2027, 1, 31, -5)] // Sunday ends the January grid. February starts Monday.
    [InlineData(2026, 12, 31, -5)] // The closing date rolls into a new year.
    public async Task GridAndDayDetailsShareTheEveningCutoffAndExactAccountScope(int year, int month, int day, int offsetHours)
    {
        await using ReaderTestDatabase db = await ReaderTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "Calendar cutoff A");
        Guid other = await AddAccount(db, "Calendar cutoff B");
        Guid instrument = await AddInstrument(db);
        var date = new DateOnly(year, month, day);
        DateOnly next = date.AddDays(1);
        var cutoff = new DateTimeOffset(year, month, day, 18, 0, 0, TimeSpan.FromHours(offsetHours));
        Trade before = Closed(account, instrument, cutoff.AddSeconds(-1).ToUniversalTime(), 1m);
        Trade at = Closed(account, instrument, cutoff.ToUniversalTime(), 2m);
        Trade after = Closed(account, instrument, cutoff.AddMinutes(12).ToUniversalTime(), 3m);
        Trade midnight = Closed(account, instrument, cutoff.AddHours(6).ToUniversalTime(), 4m);
        Trade otherAfter = Closed(other, instrument, cutoff.AddMinutes(12).ToUniversalTime(), 16m);
        await Add(db, before, at, after, midnight, otherAfter);

        var months = db.ServiceProvider.GetRequiredService<ITradingCalendarReader>();
        var days = db.ServiceProvider.GetRequiredService<ITradingCalendarDayReader>();
        foreach (Guid? scope in new Guid?[] { account, null })
        {
            TradingCalendarMonth first = await months.GetAsync(new(date.Year, date.Month, scope));
            TradingCalendarMonth second = date.Month == next.Month ? first : await months.GetAsync(new(next.Year, next.Month, scope));
            var firstDay = await days.GetAsync(TradingCalendarDayQuery.ForTradingDate(date, scope));
            var nextDay = await days.GetAsync(TradingCalendarDayQuery.ForTradingDate(next, scope));
            Assert.Equal(before.Id, Assert.Single(firstDay.Trades).Id);
            Guid[] expected = scope.HasValue ? [at.Id, after.Id, midnight.Id] : [at.Id, after.Id, midnight.Id, otherAfter.Id];
            Assert.Equal(expected.Order(), nextDay.Trades.Select(t => t.Id).Order());
            Assert.Equal(after.ClosedAtUtc, nextDay.Trades.Single(t => t.Id == after.Id).ClosedAtUtc);
            Assert.Equal(Assert.Single(firstDay.Currencies).Metrics, Cell(first, date).Metrics);
            Assert.Equal(Assert.Single(nextDay.Currencies).Metrics, Cell(second, next).Metrics);
            decimal nextTotal = scope.HasValue ? 9m : 25m;
            Assert.Equal(nextTotal, Cell(second, next).EffectiveNetTotal);
            Assert.Equal(date.Month == next.Month ? 1m + nextTotal : 1m, Assert.Single(TradingCalendarMonthlyPnl.From(first)).Total);
            if (date.Month != next.Month)
                Assert.Equal(nextTotal, Assert.Single(TradingCalendarMonthlyPnl.From(second)).Total);
        }

        // The optional civil-day comparison is explicit. Dashboard follows the default session.
        var civilDay = await days.GetAsync(TradingCalendarDayQuery.ForNewYorkCalendarDate(date, account));
        Assert.Equal(new[] { after.Id, at.Id, before.Id }, civilDay.Trades.Select(t => t.Id));
        var dashboard = await db.ServiceProvider.GetRequiredService<IDashboardAnalyticsReader>()
            .GetAsync(new(account, closedFromNewYork: date, closedThroughNewYork: date));
        var dashboardDay = Assert.Single(Assert.Single(dashboard.Currencies).Days);
        Assert.Equal(date, dashboardDay.NewYorkDate);
        var session = await days.GetAsync(new(date, account));
        Assert.Equal(before.Id, Assert.Single(session.Trades).Id);
        Assert.Equal(Assert.Single(session.Currencies).Metrics, dashboardDay.Metrics);
        Assert.Equal(1m, dashboardDay.Metrics.EffectiveNet.Total);
    }

    private static TradingCalendarDay Cell(TradingCalendarMonth month, DateOnly date) =>
        Assert.Single(Assert.Single(month.Currencies).Weeks.SelectMany(w => w.Days), d => d.Date == date);

    private static async Task<Guid> AddAccount(ReaderTestDatabase db, string name)
    {
        var account = new TradingAccount(name, TradingAccountType.Personal, null, null, "USD", 0m, Audit);
        await db.ServiceProvider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        return account.Id;
    }

    private static async Task<Guid> AddInstrument(ReaderTestDatabase db)
    {
        var instrument = new Instrument("CAL", "Calendar", AssetClass.Futures, "CME", "USD", .25m, .25m, Audit);
        await db.ServiceProvider.GetRequiredService<IInstrumentStore>().AddAsync(instrument);
        return instrument.Id;
    }

    private static Trade Closed(Guid account, Guid instrument, DateTimeOffset closed, decimal gross,
        decimal? costs = 0m, string currency = "USD")
    {
        Guid id = Guid.NewGuid();
        return Trade.Rehydrate(id, account, instrument, new(1m, currency), null,
            [new TradeExecution(id, 1, closed.AddMinutes(-1), ExecutionSide.Buy, 1m, 100m, 0m, 0m, null, null, null),
             new TradeExecution(id, 2, closed, ExecutionSide.Sell, 1m, 100m + gross, costs, 0m, null, null, null)],
            Audit, Audit);
    }

    private static Trade Open(Guid account, Guid instrument, DateTimeOffset opened)
    {
        Guid id = Guid.NewGuid();
        return Trade.Rehydrate(id, account, instrument, new(1m, "USD"), null,
            [new TradeExecution(id, 1, opened, ExecutionSide.Buy, 1m, 100m, 0m, 0m, null, null, null)], Audit, Audit);
    }

    private static async Task Add(ReaderTestDatabase db, params Trade[] trades)
    {
        await using JournalDbContext context = await db.ContextFactory.CreateDbContextAsync();
        context.Trades.AddRange(trades.Select(TradePersistenceMapper.ToRecord));
        context.TradeExecutions.AddRange(trades.SelectMany(t => t.Executions).Select(TradeExecutionPersistenceMapper.ToRecord));
        context.TradeBrowse.AddRange(trades.Select(TradeBrowsePersistenceMapper.ToRecord));
        await context.SaveChangesAsync();
    }
}
