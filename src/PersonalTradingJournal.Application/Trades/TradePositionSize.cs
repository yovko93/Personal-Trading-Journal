using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Trades;

public static class TradePositionSize
{
    /// <summary>Peak absolute open quantity across one Trade's executions in sequence order.</summary>
    public static decimal Calculate(IEnumerable<(ExecutionSide Side, decimal Quantity)> orderedExecutions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderedExecutions);
        cancellationToken.ThrowIfCancellationRequested();
        decimal position = 0m;
        decimal peak = 0m;
        foreach (var (side, quantity) in orderedExecutions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            position = checked(position + (side == ExecutionSide.Buy ? quantity : -quantity));
            peak = Math.Max(peak, Math.Abs(position));
        }
        return peak;
    }
}
