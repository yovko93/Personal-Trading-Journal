using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Trades;

public sealed record TradeMistakeFilter(bool HasMistake, Guid? MistakeId = null);

/// <summary>A supplied filter matches the exact Setup ID, including null for unassigned Trades.</summary>
public sealed record TradeSetupFilter(Guid? SetupId);

public sealed record TradeListQuery
{
    public TradeListQuery(
        int pageNumber,
        int pageSize,
        TradeListSortColumn sortColumn,
        TradeListSortDirection sortDirection,
        Guid? tradingAccountId = null,
        TradeIdCohort? cohort = null,
        Guid? instrumentId = null,
        TradeClosurePeriod? closurePeriod = null,
        TradeOutcomeFilter outcome = TradeOutcomeFilter.All,
        TradeSetupFilter? setup = null,
        TradeDirection? direction = null,
        TradeStatus? status = null,
        TradeMistakeFilter? mistake = null)
    {
        if (pageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageNumber),
                pageNumber,
                "The Trade page number must be at least one.");
        }

        if (pageSize <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                pageSize,
                "The Trade page size must be greater than zero.");
        }

        if (!Enum.IsDefined(sortColumn))
        {
            throw new ArgumentOutOfRangeException(
                nameof(sortColumn),
                sortColumn,
                "The Trade sort column is invalid.");
        }

        if (!Enum.IsDefined(sortDirection))
        {
            throw new ArgumentOutOfRangeException(
                nameof(sortDirection),
                sortDirection,
                "The Trade sort direction is invalid.");
        }

        if (tradingAccountId == Guid.Empty)
            throw new ArgumentException("Select a valid Account ID or omit the Account filter.", nameof(tradingAccountId));

        if (instrumentId == Guid.Empty)
            throw new ArgumentException("Select a valid Instrument ID or omit the Instrument filter.", nameof(instrumentId));
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));

        if (setup?.SetupId == Guid.Empty)
            throw new ArgumentException("Select a valid Setup ID.", nameof(setup));

        if (direction.HasValue && !Enum.IsDefined(direction.Value)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (status.HasValue && !Enum.IsDefined(status.Value)) throw new ArgumentOutOfRangeException(nameof(status));
        if (mistake?.MistakeId == Guid.Empty || mistake is { HasMistake: false, MistakeId: not null })
            throw new ArgumentException("Select a valid Mistake filter.", nameof(mistake));

        Direction = direction;
        Status = status;
        Mistake = mistake;
        Setup = setup;
        InstrumentId = instrumentId;
        ClosurePeriod = closurePeriod;
        Outcome = outcome;
        TradingAccountId = tradingAccountId;
        Cohort = cohort;
        PageNumber = pageNumber;
        PageSize = pageSize;
        SortColumn = sortColumn;
        SortDirection = sortDirection;
    }

    public TradeDirection? Direction { get; }
    public TradeStatus? Status { get; }
    public TradeMistakeFilter? Mistake { get; }
    public TradeSetupFilter? Setup { get; }
    public Guid? InstrumentId { get; }
    public TradeClosurePeriod? ClosurePeriod { get; }
    public TradeOutcomeFilter Outcome { get; }
    public int PageNumber { get; }
    public Guid? TradingAccountId { get; }
    /// <summary>For aggregate statistics such as Dashboard recent trades. Ordinary browsing keeps full history.</summary>
    public bool ExcludeInactiveAccounts { get; init; }
    public TradeIdCohort? Cohort { get; }

    public int PageSize { get; }

    public TradeListSortColumn SortColumn { get; }

    public TradeListSortDirection SortDirection { get; }
}
