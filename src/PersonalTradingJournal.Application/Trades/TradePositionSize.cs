using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Trades;

public static class TradePositionSize
{
    /// <summary>Running position and peak for a single Trade in execution sequence order.</summary>
    public readonly record struct Accumulator(decimal Position, decimal Peak)
    {
        public Accumulator Add(ExecutionSide side, decimal quantity)
        {
            decimal position = checked(Position + (side == ExecutionSide.Buy ? quantity : -quantity));
            return new(position, Math.Max(Peak, Math.Abs(position)));
        }
    }

    /// <summary>Peak absolute open quantity across one Trade's executions in sequence order.</summary>
    public static decimal Calculate(IEnumerable<(ExecutionSide Side, decimal Quantity)> orderedExecutions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderedExecutions);
        cancellationToken.ThrowIfCancellationRequested();
        var state = new Accumulator();
        foreach (var (side, quantity) in orderedExecutions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state = state.Add(side, quantity);
        }
        return state.Peak;
    }
}
