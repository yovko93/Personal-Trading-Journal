using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Analytics;

public sealed class PerformanceReader(IDbContextFactory<JournalDbContext> factory) : IPerformanceReader
{
    public async Task<PerformanceReport> GetAsync(PerformanceQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        List<TradeAnalyticsFact> facts;
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            // Both periods and the scoped open count share one statement snapshot. Catalog
            // membership, current pricing and execution multiplicity cannot affect this join.
            var rows = from trade in db.Trades.AsNoTracking()
                       join b in db.TradeBrowse.AsNoTracking() on trade.Id equals b.TradeId
                       where trade.PricingCurrency == query.Currency
                       select new { Trade = trade, Browse = b };
            var current = query.Current;
            if (current.TradingAccountId is { } account)
                rows = rows.Where(r => r.Trade.TradingAccountId == account);
            if (current.InstrumentId is { } instrument)
                rows = rows.Where(r => r.Trade.InstrumentId == instrument);
            var prior = query.Previous;
            var priorFrom = prior?.ClosedFromUtc;
            var priorEnd = prior?.ClosedBeforeUtc;
            facts = await rows.Where(r => r.Browse.Status == TradeStatus.Open ||
                (r.Browse.Status == TradeStatus.Closed &&
                ((r.Browse.ClosedAtUtc >= current.ClosedFromUtc && r.Browse.ClosedAtUtc < current.ClosedBeforeUtc) ||
                 (r.Browse.ClosedAtUtc >= priorFrom && r.Browse.ClosedAtUtc < priorEnd))))
                .Select(r => new TradeAnalyticsFact(r.Trade.Id, r.Browse.Status, r.Browse.OpenedAtUtc,
                    r.Browse.ClosedAtUtc, r.Trade.PricingCurrency, r.Trade.TradingSetupId, r.Browse.GrossPnL,
                    r.Browse.TotalCosts, r.Browse.NetPnL) { InitialRisk = r.Trade.InitialRisk })
                .ToListAsync(cancellationToken);
        }
        return PerformanceCalculator.Calculate(query, facts, cancellationToken);
    }
}
