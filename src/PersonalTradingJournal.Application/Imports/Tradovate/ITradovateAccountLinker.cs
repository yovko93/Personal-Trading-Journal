namespace PersonalTradingJournal.Application.Imports.Tradovate;

/// <summary>Links a confirmed destination to the shared broker ID without importing any trades.</summary>
public interface ITradovateAccountLinker
{
    Task<bool> TryLinkAsync(TradovateImportAccountSnapshot destination, TradovateCostSources sources,
        CancellationToken cancellationToken);
}
