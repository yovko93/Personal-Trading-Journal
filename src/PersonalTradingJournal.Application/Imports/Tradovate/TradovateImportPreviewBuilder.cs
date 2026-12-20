using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Imports.Tradovate;

/// <summary>
/// Builds a deterministic, side-effect-free representation of a prepared Tradovate import.
/// </summary>
public sealed class TradovateImportPreviewBuilder
{
    public TradovateImportPreview Build(
        string fileName,
        TradovateCsvParseResult parseResult,
        TradovateExecutionReconstructionResult reconstruction,
        TradovateImportPreparationResult preparation,
        TradovateCostSources? sources = null, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(parseResult);
        ArgumentNullException.ThrowIfNull(reconstruction);
        ArgumentNullException.ThrowIfNull(preparation);

        var verified = sources is not null && preparation.IsReadyForPreview
            ? TradovateCostReconciler.Reconcile(preparation, reconstruction.MatchedPairs, sources)
            : null;
        var diagnostics = BuildDiagnostics(parseResult, reconstruction, preparation, verified is not null).ToList();
        var rowsByRecord = parseResult.Rows.ToDictionary(row => row.SourceRecordIndex);
        TradovateImportPreviewInstrumentItem[] instruments = preparation.InstrumentResolution
            .CanonicalInstrumentResolutions
            .OrderBy(item => item.CanonicalSymbol, StringComparer.Ordinal)
            .Select(ToInstrumentItem)
            .ToArray();
        if (reconstruction.MatchedPairs.Count != parseResult.Rows.Count ||
            reconstruction.MatchedPairs.Any(pair => !rowsByRecord.TryGetValue(pair.SourceRecordIndex, out var row) ||
                !string.Equals(row.BrokerSymbol, pair.BrokerSymbol, StringComparison.OrdinalIgnoreCase) ||
                row.BuyFillId != pair.BuyFillId || row.SellFillId != pair.SellFillId ||
                row.MatchedQuantity != pair.MatchedQuantity || row.SourceReportedPnL != pair.SourceReportedPnL))
            diagnostics.Add(new(TradovateImportPreviewDiagnosticStage.Preview,
                TradovateReconstructionDiagnosticSeverity.Error, "SOURCE_EVIDENCE_CHANGED",
                "Performance rows differ from the reconstruction. Reselect the file."));

        var pricing = instruments.ToDictionary(i => i.CanonicalSymbol, StringComparer.Ordinal);
        TradovateImportPreviewTradeItem[] trades = preparation.PreparedCandidates
            .OrderBy(candidate => candidate.OpenedAtUtc)
            .ThenBy(candidate => candidate.SourceRecordIndices.DefaultIfEmpty(int.MaxValue).Min())
            .ThenBy(candidate => candidate.BrokerSymbol, StringComparer.Ordinal)
            .Select((candidate, index) =>
            {
                token.ThrowIfCancellationRequested();
                return ToTradeItem(index + 1, candidate, rowsByRecord,
                    preparation.AccountSnapshot!, pricing[candidate.CanonicalSymbol], verified);
            })
            .ToArray();

        if (preparation.IsReadyForPreview)
        {
            foreach (var trade in trades)
            {
                if (trade.CalculatedGross is null || trade.SourceReportedPnL is null)
                    diagnostics.Add(new(TradovateImportPreviewDiagnosticStage.Preview,
                        TradovateReconstructionDiagnosticSeverity.Error, "GROSS_UNAVAILABLE",
                        "Source P&L or calculated Gross is missing.", $"Trade {trade.CandidateIndex}"));
                else if (trade.GrossDifference is null)
                    diagnostics.Add(new(TradovateImportPreviewDiagnosticStage.Preview,
                        TradovateReconstructionDiagnosticSeverity.Warning, "PNL_CURRENCY_UNVERIFIED",
                        "The dollar amount cannot be compared to this Instrument currency. No FX conversion is applied.",
                        $"Trade {trade.CandidateIndex}"));
                else if (trade.GrossDifference != 0m)
                    diagnostics.Add(new(TradovateImportPreviewDiagnosticStage.Preview,
                        TradovateReconstructionDiagnosticSeverity.Error, "SOURCE_GROSS_MISMATCH",
                        "Source P&L differs from calculated Gross. Check the export and Instrument specifications.",
                        $"Trade {trade.CandidateIndex}"));
            }
        }

        DateTimeOffset? periodStart = trades.Length == 0
            ? null
            : trades.Min(item => item.OpenedAtNewYork);
        DateTimeOffset? periodEnd = trades.Length == 0
            ? null
            : preparation.PreparedCandidates.Max(candidate =>
                candidate.ClosedAtNewYork ??
                candidate.OrderedExecutions.Select(ToNewYorkTimestamp).Max());
        TradovateImportAccountSnapshot? account = preparation.AccountSnapshot;
        var summary = new TradovateImportPreviewSummary(
            fileName,
            account?.Name ?? "No account selected",
            account?.Currency ?? "—",
            account?.IsActive ?? false,
            preparation.SourceTimeZoneId,
            "UTC",
            TradingTimePolicy.TradingTimeZoneId,
            parseResult.SourceRecordCount,
            parseResult.ValidRecordCount,
            parseResult.RejectedRecordCount,
            reconstruction.UniqueBuyFillCount,
            reconstruction.UniqueSellFillCount,
            reconstruction.Candidates.Count,
            instruments.Length,
            instruments.Count(item =>
                item.Status == TradovateInstrumentResolutionStatus.ExistingInstrument),
            instruments.Count(item =>
                item.Status == TradovateInstrumentResolutionStatus.ProposedCreation),
            diagnostics.Count(item =>
                item.Severity == TradovateReconstructionDiagnosticSeverity.Warning),
            diagnostics.Count(item =>
                item.Severity == TradovateReconstructionDiagnosticSeverity.Error),
            periodStart,
            periodEnd);

        bool structurallyReady = preparation.IsReadyForPreview && parseResult.IsCompleteInputValid &&
            reconstruction.IsEligibleForAutomaticImport && trades.Length > 0;
        bool ready = structurallyReady && summary.ErrorCount == 0;
        return new TradovateImportPreview(
            summary,
            instruments,
            trades,
            diagnostics.AsReadOnly(),
            structurallyReady,
            ready)
        {
            VerifiedCosts = verified,
            Review = ready ? new(reconstruction, preparation.InstrumentResolution, account!, sources) : null,
        };
    }

    private static TradovateImportPreviewInstrumentItem ToInstrumentItem(
        TradovateCanonicalInstrumentResolution resolution)
    {
        TradovateInstrumentCreationProposal? proposal = resolution.CreationProposal;
        TradovateExistingInstrumentSnapshot? existing = resolution.ExistingInstrument;
        return new TradovateImportPreviewInstrumentItem(
            resolution.CanonicalSymbol,
            resolution.SourceBrokerSymbols,
            resolution.Status,
            resolution.ExistingInstrumentId,
            resolution.IsExistingInstrumentActive,
            existing?.DisplayName ?? proposal?.DisplayName,
            (existing?.AssetClass ?? proposal?.AssetClass)?.ToString(),
            existing?.Exchange ?? proposal?.Exchange,
            existing?.Currency ?? proposal?.Currency ?? resolution.ResolvedCurrency,
            existing?.TickSize ?? proposal?.TickSize ?? resolution.SourceTickSize,
            existing?.TickValue ?? proposal?.TickValue,
            proposal?.MetadataSource);
    }

    private static TradovateImportPreviewTradeItem ToTradeItem(
        int candidateIndex,
        TradovatePreparedTradeCandidate candidate,
        IReadOnlyDictionary<int, TradovateMatchedFillRow> rowsByRecord,
        TradovateImportAccountSnapshot account,
        TradovateImportPreviewInstrumentItem instrument,
        TradovateVerifiedCosts? verified)
    {
        ExecutionSide openingSide = candidate.ProvisionalDirection == TradeDirection.Long
            ? ExecutionSide.Buy
            : ExecutionSide.Sell;
        TradovatePreparedExecution[] entryExecutions = candidate.OrderedExecutions
            .Where(execution => execution.Side == openingSide)
            .ToArray();
        TradovatePreparedExecution[] exitExecutions = candidate.OrderedExecutions
            .Where(execution => execution.Side != openingSide)
            .ToArray();
        decimal openingQuantity = entryExecutions.Sum(execution => execution.Quantity);

        decimal? source = SumSourcePnL(candidate.SourceRecordIndices, rowsByRecord);
        decimal? gross = candidate.ClosedAtUtc.HasValue && instrument.TickSize is > 0 && instrument.TickValue is > 0
            ? Trade.CalculateClosedGross(candidate.OrderedExecutions.Select(e => (e.Side, e.Price, e.Quantity)),
                instrument.TickValue.Value / instrument.TickSize.Value)
            : null;
        decimal? costs = verified is null ? null : candidate.OrderedExecutions.Sum(verified.For);
        return new TradovateImportPreviewTradeItem(
            candidateIndex,
            candidate.BrokerSymbol,
            candidate.CanonicalSymbol,
            account.Name,
            candidate.ProvisionalDirection,
            candidate.OpenedAtNewYork,
            candidate.ClosedAtNewYork,
            candidate.OrderedExecutions.Count,
            openingQuantity,
            WeightedAverage(entryExecutions),
            exitExecutions.Length == 0 ? null : WeightedAverage(exitExecutions),
            source, gross, instrument.Currency, costs, gross - costs,
            string.Equals(instrument.Currency, "USD", StringComparison.OrdinalIgnoreCase) ? gross - source : null,
            candidate.ExistingInstrumentId.HasValue
                ? TradovateInstrumentResolutionStatus.ExistingInstrument
                : TradovateInstrumentResolutionStatus.ProposedCreation)
        {
            Records = candidate.SourceRecordIndices,
            Executions = candidate.OrderedExecutions
        };
    }

    private static decimal WeightedAverage(
        IReadOnlyCollection<TradovatePreparedExecution> executions)
    {
        decimal quantity = 0m;
        decimal weightedPrice = 0m;
        checked
        {
            foreach (TradovatePreparedExecution execution in executions)
            {
                quantity += execution.Quantity;
                weightedPrice += execution.Price * execution.Quantity;
            }
        }

        return weightedPrice / quantity;
    }

    private static decimal? SumSourcePnL(
        IReadOnlyCollection<int> sourceRecordIndices,
        IReadOnlyDictionary<int, TradovateMatchedFillRow> rowsByRecord)
    {
        int[] uniqueIndices = sourceRecordIndices.Distinct().ToArray();
        if (uniqueIndices.Any(index => !rowsByRecord.ContainsKey(index)))
        {
            return null;
        }

        decimal total = 0m;
        checked
        {
            foreach (int index in uniqueIndices)
            {
                total += rowsByRecord[index].SourceReportedPnL;
            }
        }

        return total;
    }

    private static DateTimeOffset ToNewYorkTimestamp(TradovatePreparedExecution execution) =>
        new(execution.TradingLocalTimestamp, execution.TradingUtcOffset);

    private static IReadOnlyList<TradovateImportPreviewDiagnostic> BuildDiagnostics(
        TradovateCsvParseResult parseResult,
        TradovateExecutionReconstructionResult reconstruction,
        TradovateImportPreparationResult preparation,
        bool verified)
    {
        var diagnostics = new List<TradovateImportPreviewDiagnostic>();
        diagnostics.AddRange(parseResult.Diagnostics.Select(diagnostic => new TradovateImportPreviewDiagnostic(
            TradovateImportPreviewDiagnosticStage.Csv,
            diagnostic.Severity == TradovateCsvDiagnosticSeverity.Error
                ? TradovateReconstructionDiagnosticSeverity.Error
                : TradovateReconstructionDiagnosticSeverity.Warning,
            diagnostic.Code,
            diagnostic.Message,
            BuildCsvContext(diagnostic))));
        diagnostics.AddRange(reconstruction.Diagnostics.Select(diagnostic =>
            new TradovateImportPreviewDiagnostic(
                TradovateImportPreviewDiagnosticStage.Reconstruction,
                diagnostic.Severity,
                diagnostic.Code,
                diagnostic.Message,
                diagnostic.BrokerSymbol)));
        diagnostics.AddRange(preparation.InstrumentResolution.Diagnostics.Select(diagnostic =>
            new TradovateImportPreviewDiagnostic(
                TradovateImportPreviewDiagnosticStage.Instrument,
                diagnostic.Severity,
                diagnostic.Code,
                diagnostic.Message,
                diagnostic.CanonicalSymbol ?? string.Join(", ", diagnostic.SourceBrokerSymbols))));
        diagnostics.AddRange(preparation.Diagnostics.Select(diagnostic =>
            new TradovateImportPreviewDiagnostic(
                TradovateImportPreviewDiagnosticStage.Preparation,
                diagnostic.Severity,
                diagnostic.Code,
                diagnostic.Message,
                diagnostic.BrokerSymbol)));

        if (!reconstruction.IsSourceCompletenessIndependentlyVerified &&
            !diagnostics.Any(item => item.Code ==
                TradovateReconstructionDiagnosticCodes.SourceCompletenessUnverified))
        {
            diagnostics.Add(new TradovateImportPreviewDiagnostic(
                TradovateImportPreviewDiagnosticStage.Preview,
                TradovateReconstructionDiagnosticSeverity.Warning,
                TradovateReconstructionDiagnosticCodes.SourceCompletenessUnverified,
                "The matched-fill export cannot prove that the source selection is complete."));
        }

        if (!verified)
        {
            diagnostics.Add(new TradovateImportPreviewDiagnostic(
                TradovateImportPreviewDiagnosticStage.Preview,
                TradovateReconstructionDiagnosticSeverity.Warning,
                "COSTS_UNAVAILABLE",
                "Commission and fee data is unavailable from this source and will be stored as unknown."));
        }

        return diagnostics
            .DistinctBy(item => new
            {
                item.Stage,
                item.Severity,
                item.Code,
                item.Message,
                item.Context,
            })
            .OrderBy(item => item.Stage)
            .ThenByDescending(item => item.Severity)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ThenBy(item => item.Context, StringComparer.Ordinal)
            .ToArray();
    }

    private static string? BuildCsvContext(TradovateCsvDiagnostic diagnostic)
    {
        var parts = new List<string>();
        if (diagnostic.SourceRecordIndex.HasValue)
        {
            parts.Add($"Record {diagnostic.SourceRecordIndex.Value}");
        }

        if (diagnostic.SourceLineNumber.HasValue)
        {
            parts.Add($"line {diagnostic.SourceLineNumber.Value}");
        }

        if (!string.IsNullOrWhiteSpace(diagnostic.FieldName))
        {
            parts.Add(diagnostic.FieldName);
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}
