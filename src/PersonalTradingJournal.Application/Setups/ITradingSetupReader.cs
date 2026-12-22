namespace PersonalTradingJournal.Application.Setups;

public interface ITradingSetupReader
{
    Task<IReadOnlyList<TradingSetupListItem>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TradingSetupListItem>> GetCatalogAsync(CancellationToken cancellationToken = default)
        => GetAllAsync(cancellationToken);

    Task<TradingSetupDetails?> GetByIdAsync(
        Guid setupId,
        CancellationToken cancellationToken = default);
}
