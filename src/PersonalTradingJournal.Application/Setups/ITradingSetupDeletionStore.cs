namespace PersonalTradingJournal.Application.Setups;

public interface ITradingSetupDeletionStore
{
    Task<bool> HasReferencesAsync(
        Guid setupId,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        Guid setupId,
        CancellationToken cancellationToken = default);
}
