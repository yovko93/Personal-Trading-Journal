namespace PersonalTradingJournal.Application.Mistakes;

public sealed class DeleteTradingMistakeUseCase
{
    private readonly ITradingMistakeStore _store;
    private readonly ITradingMistakeDeletionStore _deletionStore;

    public DeleteTradingMistakeUseCase(
        ITradingMistakeStore store,
        ITradingMistakeDeletionStore deletionStore)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(deletionStore);
        _store = store;
        _deletionStore = deletionStore;
    }

    public async Task<DeleteTradingMistakeResult> ExecuteAsync(
        Guid mistakeId,
        CancellationToken cancellationToken = default,
        TradingMistakeDetails? expected = null)
    {
        if (mistakeId == Guid.Empty)
        {
            throw new ArgumentException(
                "A trading mistake identifier is required.",
                nameof(mistakeId));
        }

        var current = await _store.GetByIdAsync(mistakeId, cancellationToken);
        if (current is null)
        {
            throw new KeyNotFoundException(
                $"Trading mistake '{mistakeId}' was not found.");
        }

        expected ??= TradingMistakeDetails.FromDomain(current);
        if (!expected.Matches(current)) throw new MistakeConflictException();

        if (await _deletionStore.HasTradeMistakesAsync(
                mistakeId,
                cancellationToken))
        {
            return DeleteTradingMistakeResult.Referenced;
        }

        try
        {
            await _deletionStore.DeleteAsync(mistakeId, cancellationToken, expected);
            return DeleteTradingMistakeResult.Deleted;
        }
        catch (TradingMistakeDeleteBlockedException)
        {
            return DeleteTradingMistakeResult.Referenced;
        }
    }
}
