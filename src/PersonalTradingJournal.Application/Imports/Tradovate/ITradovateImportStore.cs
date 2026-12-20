namespace PersonalTradingJournal.Application.Imports.Tradovate;

public interface ITradovateImportStore
{
    Task<ImportImpact> InspectAsync(TradovateImportRequest request, CancellationToken token = default) =>
        Task.FromResult(ImportImpact.New(request.Preparation.PreparedCandidates.Select(c => c.SourceRecordIndices.Min())));

    Task<string?> FindVerifiedImportConflictAsync(
        TradovateImportPreparationResult preparation,
        CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    Task<TradovateImportResult> ImportAsync(
        TradovateImportRequest request,
        CancellationToken cancellationToken = default);
}
