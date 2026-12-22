using PersonalTradingJournal.Domain.Mistakes;

namespace PersonalTradingJournal.Application.Mistakes;

// Legacy active flags are retained for persistence/review compatibility; they do not restrict use.
public sealed record TradingMistakeDetails(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public int TradeCount { get; init; }

    public bool Matches(TradingMistake mistake) => Id == mistake.Id && Name == mistake.Name &&
        Description == mistake.Description && IsActive == mistake.IsActive &&
        CreatedAtUtc == mistake.CreatedAtUtc && UpdatedAtUtc == mistake.UpdatedAtUtc;

    internal static TradingMistakeDetails FromDomain(TradingMistake mistake)
    {
        ArgumentNullException.ThrowIfNull(mistake);
        return new TradingMistakeDetails(
            mistake.Id,
            mistake.Name,
            mistake.Description,
            mistake.IsActive,
            mistake.CreatedAtUtc,
            mistake.UpdatedAtUtc);
    }
}
