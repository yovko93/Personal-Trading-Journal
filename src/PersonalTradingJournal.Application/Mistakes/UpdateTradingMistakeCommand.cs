namespace PersonalTradingJournal.Application.Mistakes;

public sealed record UpdateTradingMistakeCommand(
    Guid TradingMistakeId,
    string Name,
    string? Description,
    TradingMistakeDetails? Expected = null);

public sealed class MistakeConflictException() : Exception("The mistake changed after it was opened.");
