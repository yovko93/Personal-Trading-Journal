namespace PersonalTradingJournal.Application.Mistakes;

// Legacy active flags are retained for persistence/review compatibility; they do not restrict use.
public sealed record TradingMistakeListItem(Guid Id, string Name, string? Description,
    bool IsActive, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc)
{
    public int TradeCount { get; init; }
    public bool HasNameCollision { get; init; }
    public string DisplayName => HasNameCollision ? $"{Name} · {Id:D}" : Name;
    public string Usage => TradeCount == 1 ? "1 trade" : $"{TradeCount} trades";
    public string DeleteHint => TradeCount == 0 ? "Delete this mistake" : $"Used by {Usage}. Remove the assignments before deleting.";

    public TradingMistakeDetails ToDetails() =>
        new(Id, Name, Description, IsActive, CreatedAtUtc, UpdatedAtUtc) { TradeCount = TradeCount };
}
