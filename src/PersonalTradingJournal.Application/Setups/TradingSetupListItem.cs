namespace PersonalTradingJournal.Application.Setups;

// IsActive is retained only for legacy persistence/export/snapshot compatibility.
public sealed record TradingSetupListItem(Guid Id, string Name, string? Description,
    bool IsActive, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc)
{
    public int TradeCount { get; init; }
    public bool HasNameCollision { get; init; }
    public string NamePreview => DisplayName.ReplaceLineEndings(" ");
    public string? DescriptionPreview => Description?.ReplaceLineEndings(" ");
    public string DisplayName => HasNameCollision ? $"{Name} · {Id:D}" : Name;
}
