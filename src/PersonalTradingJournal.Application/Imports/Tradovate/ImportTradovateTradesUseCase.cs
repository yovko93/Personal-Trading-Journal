namespace PersonalTradingJournal.Application.Imports.Tradovate;

/// <summary>
/// Re-prepares an approved reconstruction against current read data immediately
/// before delegating the atomic persistence boundary.
/// </summary>
public sealed class ImportTradovateTradesUseCase
{
    private readonly TradovateImportPreparationService _preparationService;
    private readonly ITradovateImportStore _store;
    private readonly TimeProvider _timeProvider;

    public ImportTradovateTradesUseCase(
        TradovateImportPreparationService preparationService,
        ITradovateImportStore store,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(preparationService);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _preparationService = preparationService;
        _store = store;
        _timeProvider = timeProvider;
    }

    public async Task<TradovateImportPreview> ReviewAsync(TradovateImportPreview preview,
        TradovateImportPreparationResult preparation, CancellationToken token = default)
    {
        if (preview.Review is not { } review) return preview;
        var request = new TradovateImportRequest(preparation, _timeProvider.GetUtcNow(), review.Sources, review.Reconstruction.MatchedPairs);
        return preview with { Impact = await _store.InspectAsync(request, token) };
    }

    public async Task<TradovateImportResult> ImportAsync(
        TradovateImportPreview preview,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        cancellationToken.ThrowIfCancellationRequested();
        if (!preview.IsReadyForConfirmation || preview.Review is not { } review)
            return TradovateImportResult.Blocked(TradovateImportConflictCodes.PreparationBlocked,
                "Rebuild and approve a valid Tradovate preview.");

        TradovateImportPreparationResult preparation;
        try
        {
            preparation = await _preparationService.PrepareAsync(
                review.Reconstruction, review.Instruments, review.Account.TradingAccountId, cancellationToken, review.Sources);
        }
        catch (TradovateCostSourceException error)
        {
            return TradovateImportResult.Blocked("COST_RECONCILIATION_BLOCKED", error.Message);
        }

        if (!preparation.IsReadyForPreview)
        {
            TradovateImportPreparationDiagnostic? error = preparation.Diagnostics
                .FirstOrDefault(item =>
                    item.Severity == TradovateReconstructionDiagnosticSeverity.Error);
            return TradovateImportResult.Blocked(
                error?.Code ?? TradovateImportConflictCodes.PreparationBlocked,
                error?.Message ?? "Tradovate import preparation is not ready.");
        }

        if (preparation.AccountSnapshot != review.Account)
            return TradovateImportResult.Blocked(TradovateImportConflictCodes.ReferenceDataChanged,
                "The Account changed after preview. Refresh Accounts and review it again.");

        DateTimeOffset importedAtUtc = _timeProvider.GetUtcNow();
        return await _store.ImportAsync(
            new TradovateImportRequest(preparation, importedAtUtc, review.Sources, review.Reconstruction.MatchedPairs, preview.Impact),
            cancellationToken);
    }
}
