using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Trades;

public sealed class TradeListReader : ITradeListReader
{
    private readonly IDbContextFactory<JournalDbContext> _contextFactory;

    public TradeListReader(IDbContextFactory<JournalDbContext> contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);

        _contextFactory = contextFactory;
    }

    public async Task<TradeListPage> GetPageAsync(
        TradeListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Database.OpenConnectionAsync(cancellationToken);
        await using var snapshot = ((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(deferred: true);
        await using var enlisted = await context.Database.UseTransactionAsync(snapshot, cancellationToken);

        // One JSON parameter, not one SQLite variable per ID. Empty JSON means no rows.
        // SQLite Guid storage uses the canonical uppercase representation.
        IQueryable<TradeRecord> trades = context.Trades;
        if (query.Cohort is { } cohort)
        {
            string ids = JsonSerializer.Serialize(cohort.TradeIds.Select(id => id.ToString().ToUpperInvariant()));
            trades = context.Trades.FromSqlInterpolated($"SELECT * FROM Trades WHERE Id IN (SELECT value FROM json_each({ids}))");
        }

        var rows =
            from tradeRecord in trades.AsNoTracking()
            join browseRecord in context.TradeBrowse.AsNoTracking()
                on tradeRecord.Id equals browseRecord.TradeId
            join accountRecord in context.TradingAccounts.AsNoTracking()
                on tradeRecord.TradingAccountId equals accountRecord.Id
            join instrumentRecord in context.Instruments.AsNoTracking()
                on tradeRecord.InstrumentId equals instrumentRecord.Id
            select new
            {
                Trade = tradeRecord,
                Browse = browseRecord,
                AccountName = accountRecord.Name,
                InstrumentSymbol = instrumentRecord.Symbol,
            };

        if (query.TradingAccountId is { } accountId)
            rows = rows.Where(row => row.Trade.TradingAccountId == accountId);

        if (query.InstrumentId is { } instrumentId)
            rows = rows.Where(row => row.Trade.InstrumentId == instrumentId);
        if (query.Setup is { } setup)
            rows = rows.Where(row => row.Trade.TradingSetupId == setup.SetupId);
        if (query.ClosurePeriod is { } period)
            rows = rows.Where(row => row.Browse.Status == TradeStatus.Closed &&
                row.Browse.ClosedAtUtc >= period.FromUtc && row.Browse.ClosedAtUtc < period.BeforeUtc);
        if (query.Outcome != TradeOutcomeFilter.All)
        {
            // SQL equivalent of EffectiveNetPnL.Resolve. Missing Net and Gross never qualify.
            rows = rows.Where(row => row.Browse.Status == TradeStatus.Closed);
            rows = query.Outcome switch
            {
                TradeOutcomeFilter.Profit => rows.Where(row => (row.Browse.NetPnL ?? row.Browse.GrossPnL) > 0m),
                TradeOutcomeFilter.Loss => rows.Where(row => (row.Browse.NetPnL ?? row.Browse.GrossPnL) < 0m),
                TradeOutcomeFilter.Breakeven => rows.Where(row => (row.Browse.NetPnL ?? row.Browse.GrossPnL) == 0m),
                _ => throw new ArgumentOutOfRangeException(nameof(query)),
            };
        }

        int totalCount = await rows.CountAsync(cancellationToken);

        var orderedRows = (query.SortColumn, query.SortDirection) switch
        {
            (TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Ascending) =>
                rows.OrderBy(row => row.Browse.OpenedAtUtc)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Descending) =>
                rows.OrderByDescending(row => row.Browse.OpenedAtUtc)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.Instrument, TradeListSortDirection.Ascending) =>
                rows.OrderBy(row => row.InstrumentSymbol)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.Instrument, TradeListSortDirection.Descending) =>
                rows.OrderByDescending(row => row.InstrumentSymbol)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.Account, TradeListSortDirection.Ascending) =>
                rows.OrderBy(row => row.AccountName)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.Account, TradeListSortDirection.Descending) =>
                rows.OrderByDescending(row => row.AccountName)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.AverageEntryPrice, TradeListSortDirection.Ascending) =>
                rows.OrderBy(row => row.Browse.AverageEntryPriceSortKey)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.AverageEntryPrice, TradeListSortDirection.Descending) =>
                rows.OrderByDescending(row => row.Browse.AverageEntryPriceSortKey)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.OpenQuantity, TradeListSortDirection.Ascending) =>
                rows.OrderBy(row => row.Browse.OpenQuantitySortKey)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.OpenQuantity, TradeListSortDirection.Descending) =>
                rows.OrderByDescending(row => row.Browse.OpenQuantitySortKey)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.NetPnL, TradeListSortDirection.Ascending) =>
                rows.OrderBy(row => row.Browse.NetPnLSortKey == null)
                    .ThenBy(row => row.Browse.NetPnLSortKey)
                    .ThenBy(row => row.Trade.Id),
            (TradeListSortColumn.NetPnL, TradeListSortDirection.Descending) =>
                rows.OrderBy(row => row.Browse.NetPnLSortKey == null)
                    .ThenByDescending(row => row.Browse.NetPnLSortKey)
                    .ThenBy(row => row.Trade.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(query)),
        };

        int skip = checked((query.PageNumber - 1) * query.PageSize);
        var pageRows = await orderedRows
            .Skip(skip)
            .Take(query.PageSize)
            .Select(row => new
            {
                row.Trade.Id,
                row.Trade.TradingAccountId,
                row.AccountName,
                row.Trade.InstrumentId,
                row.InstrumentSymbol,
                row.Browse.Direction,
                row.Browse.Status,
                row.Browse.OpenedAtUtc,
                row.Browse.ClosedAtUtc,
                row.Browse.OpenQuantity,
                row.Browse.AverageEntryPrice,
                row.Browse.AverageExitPrice,
                row.Browse.TotalCosts,
                row.Browse.GrossPnL,
                row.Browse.NetPnL,
                row.Trade.PricingCurrency,
            })
            .ToListAsync(cancellationToken);

        // Keep paging in SQL; fetch only the execution facts for this page in one batch.
        // Trade executions already contain the allocated quantities of reversal fills.
        Guid[] tradeIds = pageRows.Select(row => row.Id).ToArray();
        Dictionary<Guid, decimal> sizes = await TradePositionSizeReader.GetAsync(context, tradeIds, cancellationToken);
        TradeListItem[] items = pageRows.Select(row => new TradeListItem(
            row.Id, row.TradingAccountId, row.AccountName, row.InstrumentId,
            row.InstrumentSymbol, row.Direction, row.Status, row.OpenedAtUtc,
            row.ClosedAtUtc, row.OpenQuantity, row.AverageEntryPrice, row.AverageExitPrice,
            row.TotalCosts, row.GrossPnL, row.NetPnL, row.PricingCurrency, sizes[row.Id]))
            .ToArray();

        return new TradeListPage(
            items,
            query.PageNumber,
            query.PageSize,
            totalCount);
    }
}
