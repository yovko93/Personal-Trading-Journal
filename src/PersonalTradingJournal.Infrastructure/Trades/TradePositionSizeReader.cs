using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Sorting;

namespace PersonalTradingJournal.Infrastructure.Trades;

/// <summary>Batched peak exposure for the requested Trade IDs.</summary>
internal static class TradePositionSizeReader
{
    internal sealed record SizeSortKey(Guid TradeId, string SortKey);

    public static IQueryable<SizeSortKey> SortKeys(JournalDbContext context)
    {
        // SQLite SUM would convert fractional quantities to floating point. Use the same
        // decimal accumulator as the displayed Size and a numeric-order text key.
        var connection = (SqliteConnection)context.Database.GetDbConnection();
        connection.CreateAggregate<int, decimal, TradePositionSize.Accumulator, string>(
            "ptj_size_key", new TradePositionSize.Accumulator(),
            static (state, side, quantity) => state.Add((ExecutionSide)side, quantity),
            static state => DecimalSortKey.Encode(state.Peak));

        // Correlate by Trade so the (TradeId, Sequence) index supplies ordered fills
        // only for candidates remaining after the list filters.
        return context.Database.SqlQuery<SizeSortKey>($"""
            SELECT t.Id AS TradeId,
                   (SELECT ptj_size_key(Side, Quantity)
                    FROM (SELECT Side, Quantity FROM TradeExecutions
                          WHERE TradeId = t.Id ORDER BY Sequence)) AS SortKey
            FROM Trades AS t
            """);
    }

    public static async Task<Dictionary<Guid, decimal>> GetAsync(JournalDbContext context,
        Guid[] tradeIds, CancellationToken cancellationToken)
    {
        if (tradeIds.Length == 0) return [];
        var executions = await context.TradeExecutions.AsNoTracking()
            .Where(execution => tradeIds.Contains(execution.TradeId))
            .OrderBy(execution => execution.Sequence)
            .Select(execution => new { execution.TradeId, execution.Side, execution.Quantity })
            .ToListAsync(cancellationToken);
        var sizes = new Dictionary<Guid, decimal>();
        foreach (var group in executions.GroupBy(execution => execution.TradeId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            sizes.Add(group.Key, TradePositionSize.Calculate(group.Select(execution => (execution.Side, execution.Quantity)), cancellationToken));
        }
        return sizes;
    }
}
