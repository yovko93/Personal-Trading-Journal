using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Imports.Tradovate;

public sealed record TradovateCostFill(string Id, string Account, string Symbol,
    ExecutionSide Side, decimal Quantity, decimal Price, DateTime LocalTimestamp,
    DateTimeOffset UtcTimestamp, DateOnly TradingDate, decimal Commission);

public sealed record TradovateCashEntry(string Id, string Account, string Currency,
    string Symbol, DateTime LocalTimestamp, DateOnly TradingDate, string Type,
    decimal Delta, decimal Balance)
{
    public bool IsFunding => Type == "Fund Transaction";
    public bool IsManualAdjustment => Type == "Manual Adjustment";

    public void ValidateMovement()
    {
        switch (Type)
        {
            case "Commission":
            case "Trade Paired":
                if (string.IsNullOrWhiteSpace(Symbol))
                    throw new TradovateCostSourceException($"Cash History {Type} requires a Contract.");
                break;
            case "Fund Transaction":
                if (!string.IsNullOrEmpty(Symbol) || Delta <= 0m || Delta != decimal.Round(Delta, 2))
                    throw new TradovateCostSourceException("Cash History Fund Transaction requires an empty Contract and a positive whole-cent Delta.");
                break;
            case "Manual Adjustment":
                if (!string.IsNullOrEmpty(Symbol) || Delta != decimal.Round(Delta, 2))
                    throw new TradovateCostSourceException("Cash History Manual Adjustment requires an empty Contract and a whole-cent Delta.");
                break;
            default:
                string label = new(Type.Take(64).Where(c => !char.IsControl(c)).ToArray());
                throw new TradovateCostSourceException($"Unsupported Cash History movement '{label}'. Supported types are Commission, Trade Paired, Manual Adjustment and validated opening Fund Transaction.");
        }
    }
}

public sealed class TradovateCostSources
{
    public TradovateCostSources(IEnumerable<TradovateCostFill> fills, IEnumerable<TradovateCashEntry> cash)
    {
        Fills = Array.AsReadOnly(fills.ToArray());
        Cash = Array.AsReadOnly(cash.ToArray());
        string? id = Fills.FirstOrDefault()?.Account;
        if (!string.IsNullOrWhiteSpace(id) && Cash.Count > 0 &&
            Fills.All(f => f.Account == id) && Cash.All(c => c.Account == id))
            SharedAccountId = id;
        HasUsdCash = Cash.Count > 0 && Cash.All(c => c.Currency == "USD");
    }

    public IReadOnlyList<TradovateCostFill> Fills { get; }
    public IReadOnlyList<TradovateCashEntry> Cash { get; }
    public string? SharedAccountId { get; }
    public bool HasUsdCash { get; }
}

public interface ITradovateCostCsvParser
{
    Task<IReadOnlyList<TradovateCostFill>> ParseFillsAsync(Stream source, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TradovateCashEntry>> ParseCashAsync(Stream source, CancellationToken cancellationToken = default);
}

public sealed class TradovateCostSourceException(string message) : Exception(message);

public sealed record TradovateCostAllocation(int CandidateIndex, string FillId, int AllocationIndex, decimal Commission);
public sealed record TradovateExcludedFillsDay(DateOnly Date, int Count, decimal Commission);

public sealed record TradovateVerifiedCosts(decimal Gross, decimal Costs, DateOnly Start, DateOnly End,
    IReadOnlyList<TradovateCostAllocation> Allocations, int ManualAdjustmentCount, decimal ManualAdjustmentTotal,
    bool UsesFixedOffsetDisplay, IReadOnlyList<TradovateExcludedFillsDay> ExcludedFills,
    decimal FundingTotal = 0m, string? FundingTransactionId = null, DateTime? FundingTimestamp = null, decimal? EndingCashBalance = null)
{
    public decimal Net => Gross - Costs;
    public decimal TotalCashMovement => Net + ManualAdjustmentTotal + FundingTotal;
    private readonly IReadOnlyDictionary<(string, int), decimal> _byIdentity = Allocations.ToDictionary(
        a => (a.FillId, a.AllocationIndex), a => a.Commission);
    public decimal For(TradovatePreparedExecution execution) => For(execution.ExternalFillId, execution.AllocationIndex);
    public decimal For(string fillId, int allocationIndex) => _byIdentity[(fillId, allocationIndex)];
}
