namespace PersonalTradingJournal.Application.Mistakes;

// Legacy active flags are retained for persistence/review compatibility; they do not restrict use.
public sealed record TradingMistakeListItem(Guid Id, string Name, string? Description,
    bool IsActive, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);
