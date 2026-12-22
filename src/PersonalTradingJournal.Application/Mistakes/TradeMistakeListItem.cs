namespace PersonalTradingJournal.Application.Mistakes;

// Legacy active flags are retained for persistence/review compatibility; they do not restrict use.
public sealed record TradeMistakeListItem(
    Guid Id,
    Guid TradeId,
    Guid TradingMistakeId,
    string TradingMistakeName,
    bool IsTradingMistakeActive,
    string? Note,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public bool Matches(Domain.Mistakes.TradeMistake assignment) =>
        Id == assignment.Id && TradeId == assignment.TradeId && TradingMistakeId == assignment.TradingMistakeId &&
        Note == assignment.Note && UpdatedAtUtc == assignment.UpdatedAtUtc;
}
