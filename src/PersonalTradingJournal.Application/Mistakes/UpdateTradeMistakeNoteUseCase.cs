using PersonalTradingJournal.Domain.Mistakes;

namespace PersonalTradingJournal.Application.Mistakes;

public sealed class UpdateTradeMistakeNoteUseCase(ITradeMistakeStore store, TimeProvider timeProvider)
{
    public async Task ExecuteAsync(Guid tradeId, TradeMistakeListItem original, string? note,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        TradeMistake? assignment = await store.GetByIdAsync(original.Id, token);
        if (assignment is null || tradeId != assignment.TradeId || !original.Matches(assignment))
            throw new MistakeConflictException();

        if (assignment.UpdateNote(note, timeProvider.GetUtcNow()))
            await store.UpdateNoteAsync(assignment, original, token);
    }
}
