namespace PersonalTradingJournal.Application.Setups;

// IsActive is retained only for legacy persistence/export/snapshot compatibility.
public sealed record TradingSetupListItem(Guid Id, string Name, string? Description,
    bool IsActive, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);
