using PersonalTradingJournal.Domain.Setups;

namespace PersonalTradingJournal.Application.Setups;

// IsActive is retained only for legacy persistence/export/snapshot compatibility.
public sealed record TradingSetupDetails(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public int TradeCount { get; init; }

    public bool Matches(TradingSetup setup) =>
        Id == setup.Id && Name == setup.Name && Description == setup.Description && UpdatedAtUtc == setup.UpdatedAtUtc;

    internal static TradingSetupDetails FromDomain(TradingSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return new TradingSetupDetails(
            setup.Id,
            setup.Name,
            setup.Description,
            setup.IsActive,
            setup.CreatedAtUtc,
            setup.UpdatedAtUtc);
    }
}
