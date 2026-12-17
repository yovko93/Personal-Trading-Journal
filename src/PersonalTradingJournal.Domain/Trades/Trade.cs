using PersonalTradingJournal.Domain.Common;

namespace PersonalTradingJournal.Domain.Trades;

/// <summary>
/// Represents one directional, flat-to-flat position lifecycle.
/// </summary>
public sealed class Trade : AuditableEntity
{
    private readonly List<TradeExecution> _executions;
    private readonly IReadOnlyList<TradeExecution> _readOnlyExecutions;

    private Trade(
        Guid id,
        Guid tradingAccountId,
        Guid instrumentId,
        TradePricingSnapshot pricing,
        Guid? tradingSetupId,
        IEnumerable<TradeExecution> executions,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
        : base(id, createdAtUtc, updatedAtUtc)
    {
        TradingAccountId = ValidateIdentifier(
            tradingAccountId,
            nameof(tradingAccountId),
            "A trading account identifier cannot be empty.");
        InstrumentId = ValidateIdentifier(
            instrumentId,
            nameof(instrumentId),
            "An instrument identifier cannot be empty.");
        ArgumentNullException.ThrowIfNull(pricing);
        Pricing = pricing;
        TradingSetupId = ValidateOptionalIdentifier(
            tradingSetupId,
            nameof(tradingSetupId));

        _executions = OrderAndValidateExecutions(id, executions);
        _readOnlyExecutions = _executions.AsReadOnly();
    }

    public Guid TradingAccountId { get; private set; }

    public Guid InstrumentId { get; private set; }

    public TradePricingSnapshot Pricing { get; private set; }

    public Guid? TradingSetupId { get; private set; }

    public string? Description { get; private set; }

    public decimal? InitialRisk { get; private set; }

    public bool IsImported { get; private init; }

    public void SetInitialRisk(decimal? amount)
    {
        ValidateInitialRisk(amount);
        InitialRisk = amount;
    }

    public static void ValidateInitialRisk(decimal? amount)
    {
        if (amount is <= 0m)
            throw new ArgumentOutOfRangeException(nameof(amount), "Initial Risk must be greater than zero.");
    }

    public bool SetDescription(string? description, DateTimeOffset updatedAtUtc)
    {
        description = NormalizeDescription(description);
        if (Description == description) return false;
        SetUpdatedAtUtc(updatedAtUtc);
        Description = description;
        return true;
    }

    public static string? NormalizeDescription(string? description)
    {
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description?.Length > 10000) throw new ArgumentException("Trade description must not exceed 10,000 characters.", nameof(description));
        return description;
    }

    public TradeDirection Direction =>
        _executions[0].Side == ExecutionSide.Buy
            ? TradeDirection.Long
            : TradeDirection.Short;

    public TradeStatus Status =>
        OpenQuantity > 0m
            ? TradeStatus.Open
            : TradeStatus.Closed;

    public decimal OpenQuantity => CalculateOpenQuantity(_executions, Direction);

    public DateTimeOffset OpenedAtUtc => _executions[0].ExecutedAtUtc;

    public DateTimeOffset? ClosedAtUtc =>
        Status == TradeStatus.Closed
            ? _executions[^1].ExecutedAtUtc
            : null;

    public IReadOnlyList<TradeExecution> Executions => _readOnlyExecutions;

    public decimal? TotalCosts
    {
        get
        {
            decimal total = 0m;
            foreach (TradeExecution execution in _executions)
            {
                if (!execution.TotalCosts.HasValue)
                {
                    return null;
                }

                total = checked(total + execution.TotalCosts.Value);
            }

            return total;
        }
    }

    public decimal AverageEntryPrice =>
        CalculateAveragePrice(GetOpeningSide(Direction))
        ?? throw new InvalidOperationException(
            "A trade must contain at least one opening-side execution.");

    public decimal? AverageExitPrice =>
        CalculateAveragePrice(GetOppositeSide(GetOpeningSide(Direction)));

    public decimal? GrossPnL =>
        Status == TradeStatus.Closed
            ? CalculateGrossPnL()
            : null;

    public decimal? NetPnL
    {
        get
        {
            decimal? grossPnL = GrossPnL;
            decimal? totalCosts = TotalCosts;
            return grossPnL.HasValue && totalCosts.HasValue
                ? checked(grossPnL.Value - totalCosts.Value)
                : null;
        }
    }

    public static Trade Start(
        Guid tradingAccountId,
        Guid instrumentId,
        TradePricingSnapshot pricing,
        TradeExecution openingExecution,
        DateTimeOffset createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(pricing);
        ArgumentNullException.ThrowIfNull(openingExecution);

        return new Trade(
            openingExecution.TradeId,
            tradingAccountId,
            instrumentId,
            pricing,
            null,
            [openingExecution],
            createdAtUtc,
            createdAtUtc);
    }

    public static Trade Rehydrate(
        Guid id,
        Guid tradingAccountId,
        Guid instrumentId,
        TradePricingSnapshot pricing,
        Guid? tradingSetupId,
        IEnumerable<TradeExecution> executions,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        string? description = null,
        bool isImported = false,
        decimal? initialRisk = null)
    {
        ArgumentNullException.ThrowIfNull(pricing);
        ArgumentNullException.ThrowIfNull(executions);

        ValidateInitialRisk(initialRisk);
        return new Trade(
            id,
            tradingAccountId,
            instrumentId,
            pricing,
            tradingSetupId,
            executions,
            createdAtUtc,
            updatedAtUtc) { Description = description, IsImported = isImported, InitialRisk = initialRisk };
    }

    public void SetTradingSetup(
        Guid? tradingSetupId,
        DateTimeOffset updatedAtUtc)
    {
        Guid? validatedTradingSetupId = ValidateOptionalIdentifier(
            tradingSetupId,
            nameof(tradingSetupId));

        if (TradingSetupId == validatedTradingSetupId)
        {
            return;
        }

        SetUpdatedAtUtc(updatedAtUtc);
        TradingSetupId = validatedTradingSetupId;
    }

    /// <summary>
    /// Atomically corrects the authoritative references and immutable execution facts.
    /// </summary>
    /// <returns><see langword="true"/> when the canonical Trade state changed.</returns>
    public bool CorrectDetails(
        Guid tradingAccountId,
        Guid instrumentId,
        TradePricingSnapshot pricing,
        Guid? tradingSetupId,
        IEnumerable<TradeExecution> executions,
        DateTimeOffset updatedAtUtc)
    {
        Guid validatedTradingAccountId = ValidateIdentifier(
            tradingAccountId,
            nameof(tradingAccountId),
            "A trading account identifier cannot be empty.");
        Guid validatedInstrumentId = ValidateIdentifier(
            instrumentId,
            nameof(instrumentId),
            "An instrument identifier cannot be empty.");
        ArgumentNullException.ThrowIfNull(pricing);
        Guid? validatedTradingSetupId = ValidateOptionalIdentifier(
            tradingSetupId,
            nameof(tradingSetupId));

        // Materialize and validate the complete candidate lifecycle before mutating
        // any aggregate state. This preserves failure atomicity.
        List<TradeExecution> validatedExecutions =
            OrderAndValidateExecutions(Id, executions);

        if (TradingAccountId == validatedTradingAccountId &&
            InstrumentId == validatedInstrumentId &&
            PricingEquals(Pricing, pricing) &&
            TradingSetupId == validatedTradingSetupId &&
            ExecutionsEqual(_executions, validatedExecutions))
        {
            return false;
        }

        // Timestamp validation can still fail, so perform it before assigning the
        // candidate state.
        SetUpdatedAtUtc(updatedAtUtc);
        TradingAccountId = validatedTradingAccountId;
        InstrumentId = validatedInstrumentId;
        Pricing = pricing;
        TradingSetupId = validatedTradingSetupId;
        _executions.Clear();
        _executions.AddRange(validatedExecutions);

        return true;
    }

    public void AddExecution(
        TradeExecution execution,
        DateTimeOffset updatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(execution);

        if (Status == TradeStatus.Closed)
        {
            throw new InvalidOperationException(
                "An execution cannot be added after the trade is closed.");
        }

        if (execution.TradeId != Id)
        {
            throw new ArgumentException(
                "The execution must belong to this trade.",
                nameof(execution));
        }

        if (_executions.Any(existing => existing.Id == execution.Id))
        {
            throw new ArgumentException(
                "The execution identifier is already present in this trade.",
                nameof(execution));
        }

        int expectedSequence = checked(_executions[^1].Sequence + 1);
        if (execution.Sequence != expectedSequence)
        {
            throw new ArgumentException(
                $"The execution sequence must be {expectedSequence}.",
                nameof(execution));
        }

        if (execution.ExecutedAtUtc < _executions[^1].ExecutedAtUtc)
        {
            throw new ArgumentException(
                "The execution timestamp cannot precede the previous execution.",
                nameof(execution));
        }

        decimal resultingOpenQuantity = IsOpeningSide(execution.Side)
            ? checked(OpenQuantity + execution.Quantity)
            : OpenQuantity - execution.Quantity;

        if (resultingOpenQuantity < 0m)
        {
            throw new InvalidOperationException(
                "An execution cannot reduce the position below zero.");
        }

        SetUpdatedAtUtc(updatedAtUtc);
        _executions.Add(execution);
    }

    private bool IsOpeningSide(ExecutionSide side)
    {
        return side == GetOpeningSide(Direction);
    }

    private decimal? CalculateAveragePrice(ExecutionSide side)
    {
        decimal weightedPrice = 0m;
        decimal totalQuantity = 0m;

        foreach (TradeExecution execution in _executions.Where(x => x.Side == side))
        {
            weightedPrice = checked(
                weightedPrice + checked(execution.Price * execution.Quantity));
            totalQuantity = checked(totalQuantity + execution.Quantity);
        }

        return totalQuantity == 0m
            ? null
            : weightedPrice / totalQuantity;
    }

    private decimal CalculateGrossPnL() => CalculateClosedGross(
        _executions.Select(e => (e.Side, e.Price, e.Quantity)), Pricing.PointValue);

    public static decimal CalculateClosedGross(
        IEnumerable<(ExecutionSide Side, decimal Price, decimal Quantity)> executions, decimal pointValue)
    {
        decimal buyQuantity = 0m;
        decimal sellQuantity = 0m;
        decimal buyNotional = 0m;
        decimal sellNotional = 0m;

        foreach (var execution in executions)
        {
            decimal executionNotional = checked(execution.Price * execution.Quantity);

            if (execution.Side == ExecutionSide.Buy)
            {
                buyQuantity = checked(buyQuantity + execution.Quantity);
                buyNotional = checked(buyNotional + executionNotional);
            }
            else
            {
                sellQuantity = checked(sellQuantity + execution.Quantity);
                sellNotional = checked(sellNotional + executionNotional);
            }
        }

        if (buyQuantity != sellQuantity)
        {
            throw new InvalidOperationException(
                "Final trade P&L can only be calculated for a flat position.");
        }

        return checked(checked(sellNotional - buyNotional) * pointValue);
    }

    private static ExecutionSide GetOpeningSide(TradeDirection direction)
    {
        return direction switch
        {
            TradeDirection.Long => ExecutionSide.Buy,
            TradeDirection.Short => ExecutionSide.Sell,
            _ => throw new InvalidOperationException("The trade direction is invalid.")
        };
    }

    private static ExecutionSide GetOppositeSide(ExecutionSide side)
    {
        return side switch
        {
            ExecutionSide.Buy => ExecutionSide.Sell,
            ExecutionSide.Sell => ExecutionSide.Buy,
            _ => throw new InvalidOperationException("The execution side is invalid.")
        };
    }

    private static Guid ValidateIdentifier(
        Guid id,
        string parameterName,
        string message)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(message, parameterName);
        }

        return id;
    }

    private static Guid? ValidateOptionalIdentifier(Guid? id, string parameterName)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "A classification identifier cannot be empty.",
                parameterName);
        }

        return id;
    }

    private static List<TradeExecution> OrderAndValidateExecutions(
        Guid tradeId,
        IEnumerable<TradeExecution> executions)
    {
        ArgumentNullException.ThrowIfNull(executions);

        List<TradeExecution> materialized = executions.ToList();
        if (materialized.Count == 0)
        {
            throw new ArgumentException(
                "A trade must contain at least one execution.",
                nameof(executions));
        }

        if (materialized.Any(execution => execution is null))
        {
            throw new ArgumentException(
                "The execution collection cannot contain null values.",
                nameof(executions));
        }

        List<TradeExecution> ordered = materialized
            .OrderBy(execution => execution.Sequence)
            .ToList();

        var executionIds = new HashSet<Guid>();
        var sequences = new HashSet<int>();
        ExecutionSide openingSide = ordered[0].Side;
        decimal openQuantity = 0m;
        bool positionWasFlattened = false;

        for (int index = 0; index < ordered.Count; index++)
        {
            TradeExecution execution = ordered[index];

            if (execution.TradeId != tradeId)
            {
                throw new ArgumentException(
                    "Every execution must belong to the rehydrated trade.",
                    nameof(executions));
            }

            if (!executionIds.Add(execution.Id))
            {
                throw new ArgumentException(
                    "Execution identifiers must be unique within a trade.",
                    nameof(executions));
            }

            if (!sequences.Add(execution.Sequence))
            {
                throw new ArgumentException(
                    "Execution sequences must be unique within a trade.",
                    nameof(executions));
            }

            int expectedSequence = index + 1;
            if (execution.Sequence != expectedSequence)
            {
                throw new ArgumentException(
                    "Execution sequences must be contiguous and start at one.",
                    nameof(executions));
            }

            if (index > 0 && execution.ExecutedAtUtc < ordered[index - 1].ExecutedAtUtc)
            {
                throw new ArgumentException(
                    "Execution timestamps cannot move backwards.",
                    nameof(executions));
            }

            if (positionWasFlattened)
            {
                throw new ArgumentException(
                    "A trade cannot contain executions after becoming flat.",
                    nameof(executions));
            }

            bool isOpeningSide = execution.Side == openingSide;
            openQuantity = isOpeningSide
                ? checked(openQuantity + execution.Quantity)
                : openQuantity - execution.Quantity;

            if (openQuantity < 0m)
            {
                throw new ArgumentException(
                    "The execution lifecycle cannot cross through zero.",
                    nameof(executions));
            }

            positionWasFlattened = openQuantity == 0m;
        }

        return ordered;
    }

    private static decimal CalculateOpenQuantity(
        IEnumerable<TradeExecution> executions,
        TradeDirection direction)
    {
        ExecutionSide openingSide = direction == TradeDirection.Long
            ? ExecutionSide.Buy
            : ExecutionSide.Sell;

        decimal openQuantity = 0m;

        foreach (TradeExecution execution in executions)
        {
            openQuantity = execution.Side == openingSide
                ? checked(openQuantity + execution.Quantity)
                : openQuantity - execution.Quantity;
        }

        return openQuantity;
    }

    private static bool PricingEquals(
        TradePricingSnapshot left,
        TradePricingSnapshot right) =>
        left.PointValue == right.PointValue &&
        string.Equals(left.Currency, right.Currency, StringComparison.Ordinal);

    private static bool ExecutionsEqual(
        IReadOnlyList<TradeExecution> current,
        IReadOnlyList<TradeExecution> candidate)
    {
        if (current.Count != candidate.Count)
        {
            return false;
        }

        for (int index = 0; index < current.Count; index++)
        {
            TradeExecution left = current[index];
            TradeExecution right = candidate[index];
            if (left.Id != right.Id ||
                left.TradeId != right.TradeId ||
                left.Sequence != right.Sequence ||
                left.ExecutedAtUtc != right.ExecutedAtUtc ||
                left.Side != right.Side ||
                left.Quantity != right.Quantity ||
                left.Price != right.Price ||
                left.Commission != right.Commission ||
                left.Fees != right.Fees ||
                !string.Equals(
                    left.ExternalExecutionId,
                    right.ExternalExecutionId,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    left.ExternalOrderId,
                    right.ExternalOrderId,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    left.BrokerSymbol,
                    right.BrokerSymbol,
                    StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
