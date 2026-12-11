using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Infrastructure.Analytics;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Analytics;

// Reuse the migrated database, authoritative Trade builders and read-observer fixture.
public sealed partial class BreakdownAnalyticsReaderTests
{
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
        await Add(db, TradeFact(a, i, -3));
        var refreshed = await active.GetAsync(new("USD", PerformancePreset.Custom, date, date, false, a, i));
        Assert.Null(refreshed.Previous);
        Assert.Equal(254m, refreshed.Current.Metrics.Total);
    }
}
