using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Infrastructure.Imports.Tradovate;

public sealed class TradovateExecutionReconstructor : ITradovateExecutionReconstructor
{
    public TradovateExecutionReconstructionResult Reconstruct(
        TradovateCsvParseResult parseResult,
        CancellationToken cancellationToken = default,
        IReadOnlyList<TradovateCostFill>? fills = null)
    {
        ArgumentNullException.ThrowIfNull(parseResult);
        cancellationToken.ThrowIfCancellationRequested();

        if (!parseResult.IsCompleteInputValid)
        {
            return BlockedByParser(parseResult);
        }

        if (parseResult.SourceRecordCount == 0)
        {
            return BlockedByEmptySource();
        }

        // Keep the original rows intact. Use the first spelling of each full contract
        // throughout reconstruction so mixed-case rows share a single position.
        var symbols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rows = parseResult.Rows.Select(row =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            symbols.TryAdd(row.BrokerSymbol, row.BrokerSymbol);
            string symbol = symbols[row.BrokerSymbol];
            return row.BrokerSymbol == symbol ? row : row with { BrokerSymbol = symbol };
        }).ToArray();
        var diagnostics = new List<TradovateReconstructionDiagnostic>
        {
            new(
                TradovateReconstructionDiagnosticSeverity.Warning,
                TradovateReconstructionDiagnosticCodes.SourceCompletenessUnverified,
                brokerSymbol: null,
                sourceRecordIndices: [],
                externalFillIds: [],
                "The matched-fills export cannot independently prove complete account execution history."),
        };
        var blockedSymbols = new HashSet<string>(StringComparer.Ordinal);
        var ambiguousSymbols = new HashSet<string>(StringComparer.Ordinal);

        DetectDuplicateMatchedRows(rows, ambiguousSymbols, diagnostics, cancellationToken);
        DetectCrossSymbolFillCollisions(rows, blockedSymbols, diagnostics, cancellationToken);

        List<TradovateReconstructedExecution> executions = ReconstructExecutions(
            rows,
            blockedSymbols,
            diagnostics,
            cancellationToken);
        List<TradovateSymbolReconciliation> reconciliations = ReconcileSymbols(
            rows,
            executions,
            blockedSymbols,
            diagnostics,
            cancellationToken);

        var exactFills = fills is null ? null : TradovateCostReconciler.ValidateReconstructionFills(executions, fills);
        var candidates = new List<TradovateTradeCandidate>();
        foreach (IGrouping<string, TradovateMatchedFillRow> symbolRows in rows
                     .GroupBy(row => row.BrokerSymbol, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            TradovateReconstructedExecution[] symbolExecutions = executions
                .Where(execution => string.Equals(
                    execution.BrokerSymbol,
                    symbolRows.Key,
                    StringComparison.Ordinal))
                .ToArray();

            if (blockedSymbols.Contains(symbolRows.Key))
            {
                AddUnsafeCandidate(
                    candidates,
                    symbolRows,
                    symbolExecutions,
                    TradovateReconstructionStatus.Blocked,
                    diagnostics);
            }
            else if (ambiguousSymbols.Contains(symbolRows.Key))
            {
                AddUnsafeCandidate(
                    candidates,
                    symbolRows,
                    symbolExecutions,
                    TradovateReconstructionStatus.Ambiguous,
                    diagnostics);
            }
            else
            {
                candidates.AddRange(GroupFlatToFlat(
                    symbolRows.Key,
                    symbolExecutions,
                    symbolRows.ToArray(),
                    diagnostics,
                    cancellationToken, exactFills));
            }
        }

        TradovateReconstructionStatus status = DetermineOverallStatus(
            blockedSymbols,
            ambiguousSymbols,
            candidates);
        if (status == TradovateReconstructionStatus.Reconstructed)
        {
            // A reversal can split a fill, never an individual matched pair.
            var owners = new Dictionary<int, int>();
            var conflicts = new SortedSet<int>();
            for (int i = 0; i < candidates.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (int index in candidates[i].SourceRecordIndices)
                    if (!owners.TryAdd(index, i)) conflicts.Add(index);
            }
            foreach (var row in rows)
                if (!owners.ContainsKey(row.SourceRecordIndex)) conflicts.Add(row.SourceRecordIndex);

            if (conflicts.Count > 0)
            {
                status = TradovateReconstructionStatus.Blocked;
                diagnostics.Add(new(TradovateReconstructionDiagnosticSeverity.Error,
                    TradovateReconstructionDiagnosticCodes.MatchedPairConflict, null, conflicts, [],
                    $"Matched pairs must belong to exactly one Trade. Review Performance records {string.Join(", ", conflicts.Take(10))}" +
                    (conflicts.Count > 10 ? $" and {conflicts.Count - 10} more." : ".")));
            }
        }

        TradovateMatchedPairEvidence[] matchedPairs = rows
            .OrderBy(row => row.SourceRecordIndex)
            .Select(row => new TradovateMatchedPairEvidence(
                row.SourceRecordIndex,
                row.SourceLineNumber,
                row.BrokerSymbol,
                row.BuyFillId,
                row.SellFillId,
                row.MatchedQuantity,
                row.SourceReportedPnL))
            .ToArray();

        return new TradovateExecutionReconstructionResult(
            executions
                .OrderBy(execution => execution.BrokerSymbol, StringComparer.Ordinal)
                .ThenBy(execution => exactFills is null ? execution.SourceLocalTimestamp :
                    exactFills[execution.ExternalFillId].UtcTimestamp.UtcDateTime)
                .ThenBy(execution => execution.Side)
                .ThenBy(execution => execution.ExternalFillId, StringComparer.Ordinal),
            candidates,
            matchedPairs,
            reconciliations,
            diagnostics,
            parseResult.SourceRecordCount,
            status);
    }

    private static TradovateExecutionReconstructionResult BlockedByParser(
        TradovateCsvParseResult parseResult)
    {
        var diagnostic = new TradovateReconstructionDiagnostic(
            TradovateReconstructionDiagnosticSeverity.Error,
            TradovateReconstructionDiagnosticCodes.ParserInputIncomplete,
            brokerSymbol: null,
            sourceRecordIndices: parseResult.Rows.Select(row => row.SourceRecordIndex),
            externalFillIds: [],
            "Execution reconstruction requires a complete parser result with a usable header and no rejected records.");

        return new TradovateExecutionReconstructionResult(
            [],
            [],
            [],
            [],
            [diagnostic],
            parseResult.SourceRecordCount,
            TradovateReconstructionStatus.Blocked);
    }

    private static TradovateExecutionReconstructionResult BlockedByEmptySource()
    {
        var diagnostic = new TradovateReconstructionDiagnostic(
            TradovateReconstructionDiagnosticSeverity.Error,
            TradovateReconstructionDiagnosticCodes.EmptySourceData,
            brokerSymbol: null,
            sourceRecordIndices: [],
            externalFillIds: [],
            "The source contains no matched-fill data records to reconstruct.");

        return new TradovateExecutionReconstructionResult(
            [],
            [],
            [],
            [],
            [diagnostic],
            sourceRecordCount: 0,
            TradovateReconstructionStatus.Blocked);
    }

    private static IEnumerable<TradovateMatchedFillRow> ObserveCancellation(
        IEnumerable<TradovateMatchedFillRow> rows, CancellationToken token)
    {
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    private static void DetectDuplicateMatchedRows(
        IReadOnlyList<TradovateMatchedFillRow> rows,
        ISet<string> ambiguousSymbols,
        List<TradovateReconstructionDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        foreach (IGrouping<MatchedRowSignature, TradovateMatchedFillRow> duplicate in ObserveCancellation(rows, cancellationToken)
                     .GroupBy(row => new MatchedRowSignature(
                         row.BrokerSymbol,
                         row.BuyFillId,
                         row.SellFillId,
                         row.MatchedQuantity,
                         row.BuyPrice,
                         row.SellPrice,
                         row.BoughtLocalTimestamp,
                         row.SoldLocalTimestamp))
                     .Where(group => group.Count() > 1))
        {
            cancellationToken.ThrowIfCancellationRequested();
            TradovateMatchedFillRow first = duplicate.First();
            ambiguousSymbols.Add(first.BrokerSymbol);
            diagnostics.Add(new TradovateReconstructionDiagnostic(
                TradovateReconstructionDiagnosticSeverity.Error,
                TradovateReconstructionDiagnosticCodes.DuplicateMatchedRow,
                first.BrokerSymbol,
                duplicate.Select(row => row.SourceRecordIndex),
                [first.BuyFillId, first.SellFillId],
                "Identical matched rows cannot be distinguished as duplicate export data or separate match events."));
        }
    }

    private static void DetectCrossSymbolFillCollisions(
        IReadOnlyList<TradovateMatchedFillRow> rows,
        ISet<string> blockedSymbols,
        List<TradovateReconstructionDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var observations = ObserveCancellation(rows, cancellationToken).SelectMany(row => new[]
        {
            new FillObservation(
                row.BrokerSymbol,
                ExecutionSide.Buy,
                row.BuyFillId,
                row.MatchedQuantity,
                row.BuyPrice,
                row.BoughtLocalTimestamp,
                row.TickSize,
                row.SourceRecordIndex,
                row.SourceLineNumber),
            new FillObservation(
                row.BrokerSymbol,
                ExecutionSide.Sell,
                row.SellFillId,
                row.MatchedQuantity,
                row.SellPrice,
                row.SoldLocalTimestamp,
                row.TickSize,
                row.SourceRecordIndex,
                row.SourceLineNumber),
        });

        foreach (IGrouping<SideFillIdentity, FillObservation> collision in observations
                     .GroupBy(observation => new SideFillIdentity(
                         observation.Side,
                         observation.ExternalFillId))
                     .Where(group => group
                         .Select(observation => observation.BrokerSymbol)
                         .Distinct(StringComparer.Ordinal)
                         .Skip(1)
                         .Any()))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string[] symbols = collision
                .Select(observation => observation.BrokerSymbol)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            foreach (string symbol in symbols)
            {
                blockedSymbols.Add(symbol);
            }

            diagnostics.Add(new TradovateReconstructionDiagnostic(
                TradovateReconstructionDiagnosticSeverity.Error,
                TradovateReconstructionDiagnosticCodes.ConflictingFillSymbol,
                brokerSymbol: null,
                collision.Select(observation => observation.SourceRecordIndex),
                [collision.Key.ExternalFillId],
                "The same side and external fill identifier appears under multiple broker symbols."));
        }
    }

    private static List<TradovateReconstructedExecution> ReconstructExecutions(
        IReadOnlyList<TradovateMatchedFillRow> rows,
        ISet<string> blockedSymbols,
        List<TradovateReconstructionDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        IEnumerable<FillObservation> observations = rows.SelectMany(row => new[]
        {
            new FillObservation(
                row.BrokerSymbol,
                ExecutionSide.Buy,
                row.BuyFillId,
                row.MatchedQuantity,
                row.BuyPrice,
                row.BoughtLocalTimestamp,
                row.TickSize,
                row.SourceRecordIndex,
                row.SourceLineNumber),
            new FillObservation(
                row.BrokerSymbol,
                ExecutionSide.Sell,
                row.SellFillId,
                row.MatchedQuantity,
                row.SellPrice,
                row.SoldLocalTimestamp,
                row.TickSize,
                row.SourceRecordIndex,
                row.SourceLineNumber),
        });
        var result = new List<TradovateReconstructedExecution>();

        foreach (IGrouping<FillIdentity, FillObservation> fillGroup in observations
                     .GroupBy(observation => new FillIdentity(
                         observation.BrokerSymbol,
                         observation.Side,
                         observation.ExternalFillId))
                     .OrderBy(group => group.Key.BrokerSymbol, StringComparer.Ordinal)
                     .ThenBy(group => group.Key.Side)
                     .ThenBy(group => group.Key.ExternalFillId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            FillObservation[] fillObservations = fillGroup.ToArray();
            bool consistent = true;
            consistent &= ReportConflict(
                fillObservations,
                observation => observation.Price,
                TradovateReconstructionDiagnosticCodes.ConflictingFillPrice,
                "Rows for the same fill report conflicting execution prices.",
                diagnostics);
            consistent &= ReportConflict(
                fillObservations,
                observation => observation.SourceLocalTimestamp,
                TradovateReconstructionDiagnosticCodes.ConflictingFillTimestamp,
                "Rows for the same fill report conflicting source timestamps.",
                diagnostics);
            consistent &= ReportConflict(
                fillObservations,
                observation => observation.TickSize,
                TradovateReconstructionDiagnosticCodes.ConflictingFillTickSize,
                "Rows for the same fill report conflicting tick-size metadata.",
                diagnostics);

            if (!consistent)
            {
                blockedSymbols.Add(fillGroup.Key.BrokerSymbol);
                continue;
            }

            if (!TryCheckedSum(
                    fillObservations.Select(observation => observation.MatchedQuantity),
                    out decimal quantity))
            {
                blockedSymbols.Add(fillGroup.Key.BrokerSymbol);
                diagnostics.Add(new TradovateReconstructionDiagnostic(
                    TradovateReconstructionDiagnosticSeverity.Error,
                    TradovateReconstructionDiagnosticCodes.QuantityOverflow,
                    fillGroup.Key.BrokerSymbol,
                    fillObservations.Select(observation => observation.SourceRecordIndex),
                    [fillGroup.Key.ExternalFillId],
                    "Matched quantity overflowed while reconstructing a broker fill."));
                continue;
            }

            FillObservation first = fillObservations[0];
            result.Add(new TradovateReconstructedExecution(
                first.BrokerSymbol,
                first.Side,
                first.ExternalFillId,
                quantity,
                first.Price,
                first.SourceLocalTimestamp,
                first.TickSize,
                fillObservations.Select(observation => observation.SourceRecordIndex),
                fillObservations
                    .Where(observation => observation.SourceLineNumber.HasValue)
                    .Select(observation => observation.SourceLineNumber!.Value)));
        }

        return result;
    }

    private static bool ReportConflict<T>(
        IReadOnlyList<FillObservation> observations,
        Func<FillObservation, T> selector,
        string code,
        string message,
        List<TradovateReconstructionDiagnostic> diagnostics)
    {
        if (observations.Select(selector).Distinct().Skip(1).Any())
        {
            FillObservation first = observations[0];
            diagnostics.Add(new TradovateReconstructionDiagnostic(
                TradovateReconstructionDiagnosticSeverity.Error,
                code,
                first.BrokerSymbol,
                observations.Select(observation => observation.SourceRecordIndex),
                [first.ExternalFillId],
                message));
            return false;
        }

        return true;
    }

    private static List<TradovateSymbolReconciliation> ReconcileSymbols(
        IReadOnlyList<TradovateMatchedFillRow> rows,
        IReadOnlyList<TradovateReconstructedExecution> executions,
        ISet<string> blockedSymbols,
        List<TradovateReconstructionDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var result = new List<TradovateSymbolReconciliation>();
        foreach (IGrouping<string, TradovateMatchedFillRow> symbolRows in rows
                     .GroupBy(row => row.BrokerSymbol, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            TradovateMatchedFillRow[] materializedRows = symbolRows.ToArray();
            TradovateReconstructedExecution[] symbolExecutions = executions
                .Where(execution => string.Equals(
                    execution.BrokerSymbol,
                    symbolRows.Key,
                    StringComparison.Ordinal))
                .ToArray();
            bool matchedSuccess = TryCheckedSum(
                materializedRows.Select(row => row.MatchedQuantity),
                out decimal matchedQuantity);
            bool buySuccess = TryCheckedSum(
                symbolExecutions
                    .Where(execution => execution.Side == ExecutionSide.Buy)
                    .Select(execution => execution.Quantity),
                out decimal buyQuantity);
            bool sellSuccess = TryCheckedSum(
                symbolExecutions
                    .Where(execution => execution.Side == ExecutionSide.Sell)
                    .Select(execution => execution.Quantity),
                out decimal sellQuantity);
            bool reconciled = matchedSuccess && buySuccess && sellSuccess &&
                              matchedQuantity == buyQuantity &&
                              matchedQuantity == sellQuantity;

            if (!matchedSuccess || !buySuccess || !sellSuccess)
            {
                blockedSymbols.Add(symbolRows.Key);
                diagnostics.Add(new TradovateReconstructionDiagnostic(
                    TradovateReconstructionDiagnosticSeverity.Error,
                    TradovateReconstructionDiagnosticCodes.QuantityOverflow,
                    symbolRows.Key,
                    materializedRows.Select(row => row.SourceRecordIndex),
                    [],
                    "Quantity overflowed while reconciling the broker-symbol stream."));
            }
            else if (!reconciled)
            {
                blockedSymbols.Add(symbolRows.Key);
                diagnostics.Add(new TradovateReconstructionDiagnostic(
                    TradovateReconstructionDiagnosticSeverity.Error,
                    TradovateReconstructionDiagnosticCodes.QuantityReconciliationFailed,
                    symbolRows.Key,
                    materializedRows.Select(row => row.SourceRecordIndex),
                    [],
                    "Reconstructed buy and sell quantities do not conserve every matched source quantity."));
            }

            result.Add(new TradovateSymbolReconciliation(
                symbolRows.Key,
                materializedRows.Length,
                matchedQuantity,
                buyQuantity,
                sellQuantity,
                reconciled));
        }

        return result;
    }

    private static IReadOnlyList<TradovateTradeCandidate> GroupFlatToFlat(
        string brokerSymbol,
        IReadOnlyList<TradovateReconstructedExecution> executions,
        IReadOnlyList<TradovateMatchedFillRow> sourceRows,
        List<TradovateReconstructionDiagnostic> diagnostics,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, TradovateCostFill>? exactFills)
    {
        var candidates = new List<TradovateTradeCandidate>();
        var current = new List<TradovateReconstructedExecution>();
        decimal signedPosition = 0m;
        TradeDirection? direction = null;
        // Keep all fills within a second together so the allocation search checks
        // their exact sequence against the closing and opening roles of matched lots.
        static DateTime UtcSecond(DateTimeOffset utc) =>
            utc.UtcDateTime.AddTicks(-(utc.Ticks % TimeSpan.TicksPerSecond));
        var byRecord = sourceRows.ToDictionary(row => row.SourceRecordIndex);
        // Verified fills can span the repeated hour. Local display time is not an ordering key.
        List<IGrouping<DateTime, TradovateReconstructedExecution>> timestampGroups = executions
            .GroupBy(execution => exactFills is null ? execution.SourceLocalTimestamp :
                UtcSecond(exactFills[execution.ExternalFillId].UtcTimestamp))
            .OrderBy(group => group.Key)
            .ToList();

        for (int groupIndex = 0; groupIndex < timestampGroups.Count; groupIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TradovateReconstructedExecution[] timestampGroup = timestampGroups[groupIndex].ToArray();
            TradovateTimestampOrderResolver.Result resolved = TradovateTimestampOrderResolver.Resolve(
                timestampGroup, signedPosition, byRecord, cancellationToken, exactFills);
            if (resolved.Order is null)
            {
                int[] affectedRecords = timestampGroup
                    .SelectMany(execution => execution.SourceRecordIndices)
                    .Distinct()
                    .Order()
                    .ToArray();
                diagnostics.Add(new TradovateReconstructionDiagnostic(
                    TradovateReconstructionDiagnosticSeverity.Error,
                    TradovateReconstructionDiagnosticCodes.TimestampOrderAmbiguous,
                    brokerSymbol,
                    affectedRecords,
                    timestampGroup.Select(execution => execution.ExternalFillId),
                    $"Symbol {brokerSymbol}, source timestamp {timestampGroup[0].SourceLocalTimestamp:yyyy-MM-dd HH:mm:ss}; " +
                    $"affected fills: {string.Join(", ", timestampGroup.Select(fill => $"{fill.Side} {fill.ExternalFillId}"))}. {resolved.Reason}"));

                current.AddRange(OrderForPresentation(timestampGroup));
                current.AddRange(timestampGroups
                    .Skip(groupIndex + 1)
                    .SelectMany(group => OrderForPresentation(group)));
                decimal ambiguousEndPosition = CalculateSignedPosition(current);
                candidates.Add(CreateCandidate(
                    brokerSymbol,
                    direction,
                    current,
                    closingLocalTimestamp: null,
                    ambiguousEndPosition,
                    TradovateReconstructionStatus.Ambiguous,
                    [TradovateReconstructionDiagnosticCodes.TimestampOrderAmbiguous]));
                return candidates;
            }

            var earlierInGroup = new List<TradovateReconstructedExecution>();
            foreach (TradovateReconstructedExecution execution in resolved.Order)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (current.Count == 0)
                {
                    direction = execution.Side == ExecutionSide.Buy
                        ? TradeDirection.Long
                        : TradeDirection.Short;
                }

                decimal nextPosition = checked(signedPosition + SignedQuantity(execution));
                if (CrossesThroughZero(signedPosition, nextPosition))
                {
                    // Matched rows must corroborate both portions. Keep the original broker
                    // identity and partition evidence, so source P&L is not counted twice.
                    TradovateMatchedFillRow[] fillRows = execution.SourceRecordIndices.Select(index => byRecord[index]).ToArray();
                    TradovateMatchedFillRow[] closingRows = fillRows
                        .Where(row => TradovateTimestampOrderResolver.IsClosingRow(execution, row, earlierInGroup, exactFills)).ToArray();
                    TradovateMatchedFillRow[] openingRows = fillRows.Except(closingRows).ToArray();
                    decimal closingQuantity = Math.Abs(signedPosition);
                    decimal openingQuantity = Math.Abs(nextPosition);
                    if (closingRows.Length + openingRows.Length != fillRows.Length ||
                        CheckedSum(closingRows.Select(row => row.MatchedQuantity)) != closingQuantity ||
                        CheckedSum(openingRows.Select(row => row.MatchedQuantity)) != openingQuantity)
                    {
                        diagnostics.Add(new TradovateReconstructionDiagnostic(
                            TradovateReconstructionDiagnosticSeverity.Error,
                            TradovateReconstructionDiagnosticCodes.ReversalAllocationConflict,
                            brokerSymbol, execution.SourceRecordIndices, [execution.ExternalFillId],
                            "Matched-fill evidence does not unambiguously reconcile the closing and opening quantities of a reversal."));
                        current.Add(execution);
                        candidates.Add(CreateCandidate(brokerSymbol, direction, current, null,
                            nextPosition, TradovateReconstructionStatus.Blocked,
                            [TradovateReconstructionDiagnosticCodes.ReversalAllocationConflict]));
                        return candidates;
                    }

                    TradovateReconstructedExecution Allocate(
                        decimal quantity, int index, TradovateMatchedFillRow[] rows) =>
                        execution.Allocate(quantity, index,
                            rows.Select(row => row.SourceRecordIndex),
                            rows.Where(row => row.SourceLineNumber.HasValue)
                                .Select(row => row.SourceLineNumber!.Value));
                    current.Add(Allocate(closingQuantity, 0, closingRows));
                    candidates.Add(CreateCandidate(
                        brokerSymbol, direction, current, execution.SourceLocalTimestamp,
                        0m, TradovateReconstructionStatus.Reconstructed, []));
                    current = [Allocate(openingQuantity, 1, openingRows)];
                    direction = nextPosition > 0m ? TradeDirection.Long : TradeDirection.Short;
                    signedPosition = nextPosition;
                    earlierInGroup.Add(execution);
                    continue;
                }

                current.Add(execution);
                earlierInGroup.Add(execution);
                signedPosition = nextPosition;
                if (signedPosition == 0m)
                {
                    candidates.Add(CreateCandidate(
                        brokerSymbol,
                        direction,
                        current,
                        execution.SourceLocalTimestamp,
                        signedPosition,
                        TradovateReconstructionStatus.Reconstructed,
                        []));
                    current = [];
                    direction = null;
                }
            }
        }

        if (current.Count > 0)
        {
            diagnostics.Add(new TradovateReconstructionDiagnostic(
                TradovateReconstructionDiagnosticSeverity.Error,
                TradovateReconstructionDiagnosticCodes.IncompleteLifecycle,
                brokerSymbol,
                current.SelectMany(execution => execution.SourceRecordIndices),
                current.Select(execution => execution.ExternalFillId),
                "The source stream ends with a nonzero position and cannot form a complete flat-to-flat Trade."));
            candidates.Add(CreateCandidate(
                brokerSymbol,
                direction,
                current,
                closingLocalTimestamp: null,
                signedPosition,
                TradovateReconstructionStatus.Incomplete,
                [TradovateReconstructionDiagnosticCodes.IncompleteLifecycle]));
        }

        return candidates;
    }

    private static void AddUnsafeCandidate(
        ICollection<TradovateTradeCandidate> candidates,
        IEnumerable<TradovateMatchedFillRow> symbolRows,
        IReadOnlyList<TradovateReconstructedExecution> symbolExecutions,
        TradovateReconstructionStatus status,
        IReadOnlyList<TradovateReconstructionDiagnostic> diagnostics)
    {
        if (symbolExecutions.Count == 0)
        {
            return;
        }

        TradovateMatchedFillRow[] rows = symbolRows.ToArray();
        List<TradovateReconstructedExecution> ordered = OrderForPresentation(symbolExecutions).ToList();
        DateTime firstTimestamp = ordered[0].SourceLocalTimestamp;
        ExecutionSide[] firstSides = ordered
            .Where(execution => execution.SourceLocalTimestamp == firstTimestamp)
            .Select(execution => execution.Side)
            .Distinct()
            .ToArray();
        TradeDirection? direction = firstSides.Length == 1
            ? firstSides[0] == ExecutionSide.Buy
                ? TradeDirection.Long
                : TradeDirection.Short
            : null;
        HashSet<int> sourceRecords = rows.Select(row => row.SourceRecordIndex).ToHashSet();
        string[] codes = diagnostics
            .Where(diagnostic =>
                string.Equals(diagnostic.BrokerSymbol, rows[0].BrokerSymbol, StringComparison.Ordinal) ||
                diagnostic.SourceRecordIndices.Any(sourceRecords.Contains))
            .Select(diagnostic => diagnostic.Code)
            .ToArray();
        if (!TryCalculateSignedPosition(ordered, out decimal signedPosition))
        {
            return;
        }

        candidates.Add(CreateCandidate(
            rows[0].BrokerSymbol,
            direction,
            ordered,
            closingLocalTimestamp: null,
            signedPosition,
            status,
            codes,
            sourceRecords));
    }

    private static TradovateTradeCandidate CreateCandidate(
        string brokerSymbol,
        TradeDirection? direction,
        IReadOnlyList<TradovateReconstructedExecution> executions,
        DateTime? closingLocalTimestamp,
        decimal signedPositionAtEnd,
        TradovateReconstructionStatus status,
        IEnumerable<string> diagnosticCodes,
        IEnumerable<int>? sourceRecordIndices = null)
    {
        decimal? openingQuantity = null;
        decimal? closingQuantity = null;
        if (direction.HasValue)
        {
            ExecutionSide openingSide = direction == TradeDirection.Long
                ? ExecutionSide.Buy
                : ExecutionSide.Sell;
            openingQuantity = CheckedSum(executions
                .Where(execution => execution.Side == openingSide)
                .Select(execution => execution.Quantity));
            closingQuantity = CheckedSum(executions
                .Where(execution => execution.Side != openingSide)
                .Select(execution => execution.Quantity));
        }

        return new TradovateTradeCandidate(
            brokerSymbol,
            direction,
            executions,
            executions[0].SourceLocalTimestamp,
            closingLocalTimestamp,
            openingQuantity,
            closingQuantity,
            signedPositionAtEnd,
            status,
            sourceRecordIndices ?? executions.SelectMany(execution => execution.SourceRecordIndices),
            diagnosticCodes);
    }

    private static IEnumerable<TradovateReconstructedExecution> OrderForPresentation(
        IEnumerable<TradovateReconstructedExecution> executions) =>
        executions
            .OrderBy(execution => execution.SourceLocalTimestamp)
            .ThenBy(execution => execution.Side)
            .ThenBy(execution => execution.ExternalFillId, StringComparer.Ordinal);

    private static bool CrossesThroughZero(decimal current, decimal next) =>
        current > 0m && next < 0m || current < 0m && next > 0m;

    private static decimal SignedQuantity(TradovateReconstructedExecution execution) =>
        execution.Side == ExecutionSide.Buy
            ? execution.Quantity
            : -execution.Quantity;

    private static decimal CalculateSignedPosition(
        IEnumerable<TradovateReconstructedExecution> executions)
    {
        decimal total = 0m;
        foreach (TradovateReconstructedExecution execution in executions)
        {
            total = checked(total + SignedQuantity(execution));
        }

        return total;
    }

    private static bool TryCalculateSignedPosition(
        IEnumerable<TradovateReconstructedExecution> executions,
        out decimal signedPosition)
    {
        try
        {
            signedPosition = CalculateSignedPosition(executions);
            return true;
        }
        catch (OverflowException)
        {
            signedPosition = 0m;
            return false;
        }
    }

    private static bool TryCheckedSum(IEnumerable<decimal> values, out decimal total)
    {
        total = 0m;
        try
        {
            foreach (decimal value in values)
            {
                total = checked(total + value);
            }

            return true;
        }
        catch (OverflowException)
        {
            total = 0m;
            return false;
        }
    }

    private static decimal CheckedSum(IEnumerable<decimal> values)
    {
        decimal total = 0m;
        foreach (decimal value in values)
        {
            total = checked(total + value);
        }

        return total;
    }

    private static TradovateReconstructionStatus DetermineOverallStatus(
        IReadOnlyCollection<string> blockedSymbols,
        IReadOnlyCollection<string> ambiguousSymbols,
        IReadOnlyCollection<TradovateTradeCandidate> candidates)
    {
        if (blockedSymbols.Count > 0 ||
            candidates.Any(candidate => candidate.Status == TradovateReconstructionStatus.Blocked))
        {
            return TradovateReconstructionStatus.Blocked;
        }

        if (ambiguousSymbols.Count > 0 ||
            candidates.Any(candidate => candidate.Status == TradovateReconstructionStatus.Ambiguous))
        {
            return TradovateReconstructionStatus.Ambiguous;
        }

        return candidates.Any(candidate =>
            candidate.Status == TradovateReconstructionStatus.Incomplete)
            ? TradovateReconstructionStatus.Incomplete
            : TradovateReconstructionStatus.Reconstructed;
    }

    private sealed record FillIdentity(
        string BrokerSymbol,
        ExecutionSide Side,
        string ExternalFillId);

    private sealed record SideFillIdentity(
        ExecutionSide Side,
        string ExternalFillId);

    private sealed record FillObservation(
        string BrokerSymbol,
        ExecutionSide Side,
        string ExternalFillId,
        decimal MatchedQuantity,
        decimal Price,
        DateTime SourceLocalTimestamp,
        decimal TickSize,
        int SourceRecordIndex,
        int? SourceLineNumber);

    private sealed record MatchedRowSignature(
        string BrokerSymbol,
        string BuyFillId,
        string SellFillId,
        decimal MatchedQuantity,
        decimal BuyPrice,
        decimal SellPrice,
        DateTime BoughtLocalTimestamp,
        DateTime SoldLocalTimestamp);
}
