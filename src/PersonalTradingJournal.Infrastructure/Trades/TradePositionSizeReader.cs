using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Trades;

/// <summary>Batched peak exposure for the requested Trade IDs.</summary>
internal static class TradePositionSizeReader
{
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
