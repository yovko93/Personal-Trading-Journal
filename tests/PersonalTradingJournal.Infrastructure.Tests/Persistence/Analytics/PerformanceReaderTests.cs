using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Infrastructure.Analytics;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Analytics;

// Reuse the migrated database, authoritative Trade builders and read-observer fixture.
public sealed partial class BreakdownAnalyticsReaderTests
{
    [Fact]
    public async Task PerformanceReadsBothPeriodsWithDashboardRiskAndReconcilesSetupBreakdown()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var (account, instrument) = await References(db);
        var (otherAccount, otherInstrument) = await References(db);
        var setup = await Setup(db, "Pullback", true);
        DateOnly date = new(2026, 11, 1);
        var query = new PerformanceQuery("JPY", PerformancePreset.Custom, date, date, true, account, instrument);
        var at = query.Current.ClosedFromUtc!.Value;
        var current = TradeFact(account, instrument, 12, at, costs: 2, currency: "JPY", setup: setup.Id);
        var prior = TradeFact(account, instrument, -1, at.AddTicks(-1), currency: "JPY");
        await Add(db, current, prior, TradeFact(account, instrument, 5, at, costs: null, currency: "JPY"),
            TradeFact(account, instrument, 30, at), TradeFact(account, otherInstrument, 30, at, currency: "JPY"),
            TradeFact(otherAccount, instrument, 30, at, currency: "JPY"));
        await using (var context = await db.ContextFactory.CreateDbContextAsync())
        {
            foreach (var trade in await context.Trades.ToListAsync()) trade.InitialRisk = 5;
            await context.SaveChangesAsync();
        }
        var report = await new PerformanceReader(db.ContextFactory).GetAsync(query);
        var dashboard = new DashboardAnalyticsReader(db.ContextFactory);
        Assert.Equal(2m, report.Current.AverageR);
        Assert.Equal(15m, report.Current.Metrics.Total);
        Assert.Equal(-.2m, report.Previous!.AverageR);
        foreach (bool previous in new[] { false, true })
        {
            var period = previous ? report.Previous : report.Current;
            var breakdown = await Reader(db).GetAsync(report.SetupBreakdown(previous));
            Assert.Equal(period.Metrics.Total, breakdown.Summary.Selected.Total);
            Assert.Equal(period.AverageR, breakdown.Summary.AverageR);
            Assert.Equal(period.AverageRTradeCount, breakdown.Summary.AverageRTradeCount);
            Assert.Equal(period.AverageRTradeCount, breakdown.Groups.Sum(g => g.Metrics.AverageRTradeCount));
            Assert.Equal(period.AverageR, Assert.Single(breakdown.Groups, g => g.Metrics.AverageR.HasValue).Metrics.AverageR);
            Assert.Equal(period.Cohort.TradeIds.Order(), breakdown.Summary.TradeIds.Order());
            var currency = (await dashboard.GetAsync(period.Range)).Currencies.Single(c => c.Currency == query.Currency);
            Assert.Equal(currency.AverageR, period.AverageR);
            Assert.Equal(currency.AverageRTradeCount, period.AverageRTradeCount);
        }
        await Add(db, TradeFact(account, instrument, 3, at, currency: "JPY"));
        Assert.Equal(18m, (await Reader(db).GetAsync(report.SetupBreakdown(false))).Summary.Selected.Total);
        Assert.Equal(2, report.Current.Cohort.TradeIds.Count);

        // One Setup trade at 2R and two unclassified trades at 0.6R and 0.4R.
        // The unclassified trade without verified Net contributes to neither R count nor mean.
        await Add(db, TradeFact(account, instrument, 2, at, currency: "JPY"));
        await using (var context = await db.ContextFactory.CreateDbContextAsync())
        {
            foreach (var trade in await context.Trades.Where(t => t.InitialRisk == null).ToListAsync()) trade.InitialRisk = 5;
            await context.SaveChangesAsync();
        }
        var updated = await new PerformanceReader(db.ContextFactory).GetAsync(query);
        var regrouped = await Reader(db).GetAsync(updated.SetupBreakdown(false));
        Assert.Equal(3, regrouped.Summary.AverageRTradeCount);
        Assert.Equal(1m, regrouped.Summary.AverageR);
        Assert.Equal(updated.Current.AverageR, regrouped.Summary.AverageR);
        Assert.Equal(new[] { 1, 2 }, regrouped.Groups.Select(g => g.Metrics.AverageRTradeCount).Order());
    }

    [Fact]
    public async Task PerformanceReadsBothPeriodsWithDenseClosesAndAnOngoingDecline()
    {
        bool measure = Environment.GetEnvironmentVariable("PTJ_PERFORMANCE_TIMINGS") == "1";
        int count = measure ? 50_000 : 100;
        await using var db = await ReaderTestDatabase.CreateAsync();
        var (account, instrument) = await References(db);
        var observer = new ReadObserver();
        var (_, factory) = await Observed(db, observer);
        var reader = new PerformanceReader(factory);
        // October alone, then two equally busy months. Leave December empty before January.
        foreach (var date in new[] { new DateOnly(2026, 10, 1), new(2026, 11, 1), new(2027, 1, 1) })
        {
            var query = new PerformanceQuery("USD", PerformancePreset.Month, date);
            var start = query.Current.ClosedFromUtc!.Value.AddHours(9);
            foreach (var chunk in Enumerable.Range(0, count).Chunk(1000))
                await Add(db, chunk.Select(n => TradeFact(account, instrument,
                    date.Month == 1 || n % 2 == 0 ? -1 : 1, start.AddSeconds(n))).ToArray());

            for (int run = 0; run < (measure ? 4 : 1); run++)
            {
                var report = await reader.GetAsync(query);
                Assert.Equal(count, report.Current.Observations.Count);
                Assert.Equal(date.Month == 11 ? count : 0, report.Previous!.Observations.Count);
                Assert.Equal(date.Month == 1 ? 1 : count / 2, report.Current.Episodes.Count);
                if (run > 0) System.IO.File.AppendAllText(System.IO.Path.Combine(AppContext.BaseDirectory,
                    "performance-sqlite.log"), $"{date:yyyy-MM} {observer.ReadDuration.TotalMilliseconds:F2} ms\n");
            }
        }
        AssertReleased(factory);
    }

    [Fact]
    public async Task PerformanceReadsBothPeriodsAndAllMatchingTradesInOneReadOnlyStatement()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var (a, i) = await References(db);
        var (b, j) = await References(db);
        DateOnly date = new(2026, 3, 8);
        var query = new PerformanceQuery("USD", PerformancePreset.Custom, date, date, true, a, i);
        var from = query.Current.ClosedFromUtc!.Value;
        var end = query.Current.ClosedBeforeUtc!.Value;
        var current = Enumerable.Range(0, 257).Select(n => TradeFact(a, i, 2, from.AddMinutes(n), costs: 1)).ToArray();
        var previous = TradeFact(a, i, 8, from.AddTicks(-1), costs: null);
        await Add(db, [.. current, previous, TradeFact(a, i, 4, end.AddTicks(-1), costs: 4),
            TradeFact(a, i, 9, end), TradeFact(a, j, 9), TradeFact(b, i, 9), TradeFact(a, i, 9, currency: "EUR"),
            TradeFact(a, i, 9, exitQuantity: 1), TradeFact(a, i, 9, exitQuantity: 0)]);
        await using (var context = await db.ContextFactory.CreateDbContextAsync())
        {
            (await context.TradingAccounts.SingleAsync(x => x.Id == a)).IsActive = false;
            (await context.Instruments.SingleAsync(x => x.Id == i)).IsActive = false;
            await context.SaveChangesAsync();
        }
        var observer = new ReadObserver();
        var (_, factory) = await Observed(db, observer);
        var reader = new PerformanceReader(factory);
        var report = await reader.GetAsync(query);
        Assert.Equal(258, report.Current.Cohort.TradeIds.Count);
        Assert.Equal(257m, report.Current.Metrics.Total);
        Assert.Equal(2, report.ExcludedOpenCount);
        Assert.Equal(previous.Id, Assert.Single(report.Previous!.Cohort.TradeIds));
        Assert.Equal(PerformanceBasis.Gross, report.Previous.Basis);
        var sql = Assert.Single(observer.Sql);
        Assert.DoesNotContain("LIMIT", sql);
        Assert.DoesNotContain("TradeExecutions", sql);
        Assert.DoesNotContain("TradeScreenshots", sql);
        Assert.False(observer.Tracked);
        AssertReleased(factory);

        using var owner = new CancellationTokenSource();
        observer.BeforeExecute = owner.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.GetAsync(query, owner.Token));
        AssertReleased(factory);
        var active = db.ServiceProvider.GetRequiredService<IPerformanceReader>();
        var aggregate = await active.GetAsync(new("USD", PerformancePreset.Custom, date, date, true, instrumentId: i));
        Assert.Single(aggregate.Current.Cohort.TradeIds);
        Assert.Equal(9m, aggregate.Current.Metrics.Total);
        Assert.Empty(aggregate.Previous!.Cohort.TradeIds);
        Assert.Equal(0, aggregate.ExcludedOpenCount);
        await Add(db, TradeFact(a, i, -3));
        var refreshed = await active.GetAsync(new("USD", PerformancePreset.Custom, date, date, false, a, i));
        Assert.Null(refreshed.Previous);
        Assert.Equal(254m, refreshed.Current.Metrics.Total);
    }
}
