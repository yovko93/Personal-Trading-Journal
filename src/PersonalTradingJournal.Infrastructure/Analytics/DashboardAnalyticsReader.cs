using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Trades;

namespace PersonalTradingJournal.Infrastructure.Analytics;

public sealed class DashboardAnalyticsReader(IDbContextFactory<JournalDbContext> contextFactory)
    : IDashboardAnalyticsReader
{
    public async Task<DashboardAnalyticsSnapshot> GetAsync(
        DashboardAnalyticsQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        await using JournalDbContext context = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Production writes maintain this Domain-derived projection transactionally. Currency and
        // classification belong to the Trade, not today's Instrument/Account reference economics.
        var rows = from trade in context.Trades.AsNoTracking()
                   join browse in context.TradeBrowse.AsNoTracking() on trade.Id equals browse.TradeId
                   join setup in context.TradingSetups.AsNoTracking() on trade.TradingSetupId equals setup.Id into setups
                   from setup in setups.DefaultIfEmpty()
                   join instrument in context.Instruments.AsNoTracking() on trade.InstrumentId equals instrument.Id into instruments
                   from instrument in instruments.DefaultIfEmpty()
                   where browse.Status == TradeStatus.Closed && browse.ClosedAtUtc != null
                   select new { Trade = trade, Browse = browse, Setup = setup, Instrument = instrument };
        if (query.TradingAccountId is { } accountId)
            rows = rows.Where(row => row.Trade.TradingAccountId == accountId);
        if (query.InstrumentId is { } instrumentId)
            rows = rows.Where(row => row.Trade.InstrumentId == instrumentId);
        if (query.ClosedFromUtc is { } start)
            rows = rows.Where(row => row.Browse.ClosedAtUtc >= start);
        if (query.ClosedBeforeUtc is { } end)
            rows = rows.Where(row => row.Browse.ClosedAtUtc < end);

        // Keep the ranked facts and their fill-derived sizes in the same read snapshot.
        await context.Database.OpenConnectionAsync(cancellationToken);
        await using var snapshot = query.IncludeRankedTradeDetails
            ? ((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(deferred: true) : null;
        await using var enlisted = snapshot is null ? null : await context.Database.UseTransactionAsync(snapshot, cancellationToken);

        var selected = await rows.Select(row => new
        {
            Fact = new TradeAnalyticsFact(row.Trade.Id, row.Browse.Status, row.Browse.OpenedAtUtc, row.Browse.ClosedAtUtc,
                row.Trade.PricingCurrency, row.Trade.TradingSetupId, row.Browse.GrossPnL,
                row.Browse.TotalCosts, row.Browse.NetPnL)
            {
                InstrumentSymbol = row.Instrument == null ? null : row.Instrument.Symbol,
                InitialRisk = row.Trade.InitialRisk,
                Direction = row.Browse.Direction,
                AverageEntryPrice = row.Browse.AverageEntryPrice,
                AverageExitPrice = row.Browse.AverageExitPrice
            },
            Setup = row.Setup == null ? null : new TradingSetupAnalyticsReference(
                row.Setup.Id, row.Setup.Name, row.Setup.IsActive)
        }).ToListAsync(cancellationToken);
        // Metadata and facts come from the same SQL snapshot; no per-Setup or per-point queries.
        TradingSetupAnalyticsReference[] references = selected.Where(row => row.Setup is not null)
            .Select(row => row.Setup!).DistinctBy(setup => setup.TradingSetupId).ToArray();
        var report = DashboardMetricCalculator.Calculate(selected.Select(row => row.Fact), references, cancellationToken, query.GetCloseDate);
        if (!query.IncludeRankedTradeDetails) return report;
        var rankedIds = report.Currencies.SelectMany(currency => new[] { currency.BestTrade, currency.WorstTrade })
            .OfType<TradeAnalyticsFact>().Select(trade => trade.TradeId).Distinct().ToArray();
        if (rankedIds.Length == 0) return report;

        var sizes = await TradePositionSizeReader.GetAsync(context, rankedIds, cancellationToken);
        TradeAnalyticsFact? WithSize(TradeAnalyticsFact? trade) =>
            trade is not null && sizes.TryGetValue(trade.TradeId, out var size) ? trade with { Size = size } : trade;
        return report with
        {
            Currencies = Array.AsReadOnly(report.Currencies.Select(currency => currency with
            {
                BestTrade = WithSize(currency.BestTrade),
                WorstTrade = WithSize(currency.WorstTrade)
            }).ToArray())
        };
    }
}
