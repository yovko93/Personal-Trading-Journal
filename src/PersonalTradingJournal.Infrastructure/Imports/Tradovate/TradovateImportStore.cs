using PersonalTradingJournal.Application.Imports;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Mapping;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Imports.Tradovate;

public sealed partial class TradovateImportStore : ITradovateImportStore
{
    private readonly IDbContextFactory<JournalDbContext> _contextFactory;

    public TradovateImportStore(IDbContextFactory<JournalDbContext> contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<string?> FindVerifiedImportConflictAsync(
        TradovateImportPreparationResult preparation, CancellationToken cancellationToken = default)
    {
        Guid accountId = preparation.AccountSnapshot!.TradingAccountId;
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var persisted = await ReadIdentitiesAsync(context, preparation, cancellationToken);
        return ClassifyCandidates(preparation.PreparedCandidates, persisted, accountId, verifiedTimes: true, cancellationToken)
            .FirstOrDefault(c => c.Conflict is not null)?.Conflict;
    }

    public async Task<ImportImpact> InspectAsync(TradovateImportRequest request, CancellationToken token = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(token);
        var costs = request.CostSources is null ? null :
            TradovateCostReconciler.Reconcile(request.Preparation, request.MatchedPairs ?? [], request.CostSources);
        return (await EvaluateAsync(db, request, costs, false, token)).Impact;
    }

    private static async Task<Classification> EvaluateAsync(JournalDbContext db, TradovateImportRequest request,
        TradovateVerifiedCosts? costs, bool apply, CancellationToken token)
    {
        var preparation = request.Preparation;
        Guid accountId = preparation.AccountSnapshot!.TradingAccountId;
        var persisted = await ReadIdentitiesAsync(db, preparation, token);
        var changes = ClassifyCandidates(preparation.PreparedCandidates, persisted, accountId, costs is not null, token);
        if (costs is not null)
            await EvaluateCostsAsync(db, request, changes, persisted, costs, apply, token);
        var other = await db.TopstepImportedRows.AnyAsync(r => r.TradingAccountIdAtImport == accountId, token);
        return new Classification(new ImportImpact(changes, other),
            preparation.PreparedCandidates.Where((_, i) => changes[i].Action == ImportAction.New).ToArray(),
            changes.Where(c => c.Action is ImportAction.Duplicate or ImportAction.Enrich).Select(c => c.TradeId!.Value).ToArray());
    }

    private static Task<TradovateImportedExecutionRecord[]> ReadIdentitiesAsync(
        JournalDbContext context, TradovateImportPreparationResult preparation, CancellationToken cancellationToken)
    {
        Guid accountId = preparation.AccountSnapshot!.TradingAccountId;
        // Match a superset on fill ID and fetch the complete stored Trade, including allocations
        // absent from the source. A single bound JSON array avoids SQLite's parameter limit.
        var ids = System.Text.Json.JsonSerializer.Serialize(preparation.PreparedCandidates.SelectMany(c => c.OrderedExecutions)
            .Select(e => e.ExternalFillId).Distinct(StringComparer.Ordinal));
        return context.TradovateImportedExecutions.FromSql($"""
            SELECT * FROM TradovateImportedExecutions
            WHERE TradingAccountIdAtImport = {accountId} AND TradeId IN (
                SELECT TradeId FROM TradovateImportedExecutions
                WHERE TradingAccountIdAtImport = {accountId}
                  AND ExternalExecutionId IN (SELECT value FROM json_each({ids})))
            """).AsNoTracking().ToArrayAsync(cancellationToken);
    }

    public async Task<TradovateImportResult> ImportAsync(
        TradovateImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Preparation);

        if (!request.Preparation.IsReadyForPreview ||
            request.Preparation.AccountSnapshot is null)
        {
            return TradovateImportResult.Blocked(
                TradovateImportConflictCodes.PreparationBlocked,
                "Tradovate import preparation is not ready.");
        }

        var source = await ImportSource.TradovateAsync(request, cancellationToken);
        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction =
            await context.Database.BeginTransactionAsync(cancellationToken);

        Guid accountId = request.Preparation.AccountSnapshot.TradingAccountId;
        var currentAccount = await context.TradingAccounts.AsNoTracking()
            .SingleOrDefaultAsync(record => record.Id == accountId, cancellationToken);
        if (currentAccount is null)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return TradovateImportResult.Blocked(
                TradovateImportConflictCodes.TradingAccountNotFound,
                $"Trading Account '{accountId}' no longer exists.");
        }

        var currentSnapshot = new TradovateImportAccountSnapshot(accountId, currentAccount.Name,
            currentAccount.AccountType, currentAccount.ProviderName, currentAccount.ExternalAccountId,
            currentAccount.Currency, currentAccount.IsActive);
        if (currentSnapshot != request.Preparation.AccountSnapshot)
            return TradovateImportResult.Blocked(TradovateImportConflictCodes.ReferenceDataChanged,
                "The selected Account changed. Refresh Accounts and rebuild the preview.");

        TradovateVerifiedCosts? costs;
        Classification classification;
        try
        {
            costs = request.CostSources is null ? null :
                TradovateCostReconciler.Reconcile(request.Preparation, request.MatchedPairs ?? [], request.CostSources);
            classification = await EvaluateAsync(context, request, costs, true, cancellationToken);
        }
        catch (TradovateCostSourceException error)
        {
            return TradovateImportResult.Blocked("COST_RECONCILIATION_BLOCKED", error.Message);
        }
        var impact = classification.Impact;
        if (impact.Rows.FirstOrDefault(c => c.Action == ImportAction.Conflict) is { } conflict)
            return TradovateImportResult.Blocked(conflict.TradeId.HasValue ? "COST_RECONCILIATION_BLOCKED" :
                TradovateImportConflictCodes.DeduplicationConflict, conflict.Conflict!);
        if (request.ReviewedImpact is { } reviewed && !reviewed.Matches(impact))
            return TradovateImportResult.Blocked(TradovateImportConflictCodes.ReferenceDataChanged,
                "The import effect changed. Rebuild the preview.");
        int updatedCostTrades = impact.Rows.Count(c => c.Action == ImportAction.Enrich);

        if (classification.NewCandidates.Count == 0 && updatedCostTrades == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return new TradovateImportResult(
                TradovateImportStatus.NoChanges,
                0,
                classification.DuplicateTradeIds.Count,
                0,
                [],
                [],
                classification.DuplicateTradeIds);
        }

        InstrumentRecord[] currentInstruments = await context.Instruments
            .AsNoTracking()
            .ToArrayAsync(cancellationToken);
        var instrumentByCanonical = new Dictionary<string, InstrumentRecord>(
            StringComparer.OrdinalIgnoreCase);
        var newInstrumentRecords = new List<InstrumentRecord>();

        foreach (TradovatePreparedTradeCandidate candidate in
                 classification.NewCandidates)
        {
            if (instrumentByCanonical.ContainsKey(candidate.CanonicalSymbol))
            {
                continue;
            }

            InstrumentResolution resolution = ResolveInstrument(
                candidate,
                request.Preparation,
                currentInstruments,
                request.ImportedAtUtc);
            if (resolution.ConflictMessage is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return TradovateImportResult.Blocked(
                    TradovateImportConflictCodes.ReferenceDataChanged,
                    resolution.ConflictMessage);
            }

            if (request.ReviewedImpact is not null && candidate.InstrumentCreationProposal is not null && !resolution.WasCreated)
                return TradovateImportResult.Blocked(TradovateImportConflictCodes.ReferenceDataChanged,
                    "An Instrument proposed in the preview now exists. Review the current catalog before importing.");

            instrumentByCanonical.Add(candidate.CanonicalSymbol, resolution.Record!);
            if (resolution.WasCreated)
            {
                newInstrumentRecords.Add(resolution.Record!);
            }
        }

        var reported = request.MatchedPairs?.ToDictionary(p => p.SourceRecordIndex, p => p.SourceReportedPnL);
        var importedTradeIds = new List<Guid>();
        context.Instruments.AddRange(newInstrumentRecords);
        foreach (TradovatePreparedTradeCandidate candidate in
                 classification.NewCandidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            InstrumentRecord instrument = instrumentByCanonical[candidate.CanonicalSymbol];
            Trade trade = CreateTrade(
                candidate,
                accountId,
                instrument,
                request.ImportedAtUtc, costs);

            if (reported is not null && string.Equals(instrument.Currency, "USD", StringComparison.OrdinalIgnoreCase) &&
                (candidate.SourceRecordIndices.Any(index => !reported.ContainsKey(index)) ||
                 trade.GrossPnL != candidate.SourceRecordIndices.Sum(index => reported[index])))
                return TradovateImportResult.Blocked("SOURCE_GROSS_MISMATCH",
                    "Current Instrument economics differ from the Performance Gross. Rebuild the preview.");
            importedTradeIds.Add(trade.Id);
            context.Trades.Add(TradePersistenceMapper.ToRecord(trade));
            context.TradeBrowse.Add(TradeBrowsePersistenceMapper.ToRecord(trade));
            foreach (TradeExecution execution in trade.Executions)
            {
                // CreateTrade assigns the one-based sequence in the same allocation order.
                TradovatePreparedExecution allocation = candidate.OrderedExecutions[execution.Sequence - 1];
                context.TradeExecutions.Add(TradeExecutionPersistenceMapper.ToRecord(execution));
                context.TradovateImportedExecutions.Add(new TradovateImportedExecutionRecord
                {
                    TradeExecutionId = execution.Id,
                    TradeId = trade.Id,
                    TradingAccountIdAtImport = accountId,
                    BrokerSymbol = execution.BrokerSymbol!,
                    Side = execution.Side,
                    ExternalExecutionId = execution.ExternalExecutionId!,
                    AllocationIndex = allocation.AllocationIndex,
                    SourceFillQuantity = allocation.SourceFillQuantity ?? allocation.Quantity,
                    AllocatedQuantity = allocation.Quantity,
                    SourceFillPrice = allocation.Price,
                    SourceFillExecutedAtUtc = allocation.ExecutedAtUtc,
                    ImportedAtUtc = request.ImportedAtUtc,
                });
            }
            if (importedTradeIds.Count % 500 == 0)
            {
                await context.SaveChangesAsync(cancellationToken);
                context.ChangeTracker.Clear();
            }
        }

        try
        {
            await ImportHistoryWriter.SaveAsync(context, accountId, request.ImportedAtUtc, source, impact,
                importedTradeIds, newInstrumentRecords.Count, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }

        return new TradovateImportResult(
            TradovateImportStatus.Imported,
            importedTradeIds.Count,
            classification.DuplicateTradeIds.Count - updatedCostTrades,
            newInstrumentRecords.Count,
            importedTradeIds,
            newInstrumentRecords.Select(record => record.Id).ToArray(),
            classification.DuplicateTradeIds, UpdatedCostTradeCount: updatedCostTrades);
    }

    private static ImportChange[] ClassifyCandidates(
        IReadOnlyList<TradovatePreparedTradeCandidate> candidates,
        IReadOnlyList<TradovateImportedExecutionRecord> persisted,
        Guid accountId, bool verifiedTimes, CancellationToken token)
    {
        var conflicts = ValidateAllocations(candidates, persisted, accountId, verifiedTimes, token);
        var changes = new ImportChange[candidates.Count];
        // Keep every historical match. Colliding case variants must block, never
        // select an arbitrary winner or rewrite older source evidence.
        var byIdentity = persisted.ToLookup(ExecutionIdentity.From);
        var byTrade = persisted.ToLookup(r => r.TradeId, ExecutionIdentity.From);
        var incomingOwners = new Dictionary<ExecutionIdentity, int>();

        for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
        {
            TradovatePreparedTradeCandidate candidate = candidates[candidateIndex];
            token.ThrowIfCancellationRequested();
            int recordIndex = candidate.SourceRecordIndices.Min();
            ImportChange Conflict(string reason) => new(recordIndex, ImportAction.Conflict, Conflict: reason);
            if (conflicts.TryGetValue(candidateIndex, out string? reason))
            {
                changes[candidateIndex] = Conflict(reason);
                continue;
            }
            ExecutionIdentity[] keys = candidate.OrderedExecutions
                .Select(execution => new ExecutionIdentity(
                    candidate.TradingAccountId,
                    execution.BrokerSymbol.ToUpperInvariant(),
                    execution.Side,
                    execution.ExternalFillId,
                    execution.AllocationIndex))
                .ToArray();
            if (keys.Distinct().Count() != keys.Length || keys.Any(key =>
                    incomingOwners.TryGetValue(key, out int owner) && owner != candidateIndex))
            {
                changes[candidateIndex] = Conflict("An external execution identity appears in more than one import candidate.");
                continue;
            }

            foreach (ExecutionIdentity key in keys)
            {
                incomingOwners[key] = candidateIndex;
            }

            var matches = keys.SelectMany(key => byIdentity[key]).ToArray();
            if (matches.Length == 0)
            {
                changes[candidateIndex] = new(recordIndex, ImportAction.New);
                continue;
            }

            if (matches.Length != keys.Length ||
                matches.Select(record => record.TradeId).Distinct().Count() != 1)
            {
                changes[candidateIndex] = Conflict("The import overlaps an incomplete or cross-Trade execution identity set.");
                continue;
            }

            Guid tradeId = matches[0].TradeId;
            var persistedTradeKeys = byTrade[tradeId].ToArray();
            if (persistedTradeKeys.Length != keys.Length ||
                !persistedTradeKeys.ToHashSet().SetEquals(keys))
            {
                changes[candidateIndex] = Conflict("The persisted Trade identity set does not exactly match the import candidate.");
                continue;
            }

            changes[candidateIndex] = new(recordIndex, ImportAction.Duplicate, tradeId);
        }

        return changes;
    }

    private static Dictionary<int, string> ValidateAllocations(
        IReadOnlyList<TradovatePreparedTradeCandidate> candidates,
        IReadOnlyList<TradovateImportedExecutionRecord> persisted,
        Guid accountId, bool verifiedTimes, CancellationToken token)
    {
        var conflicts = new Dictionary<int, string>();
        for (int i = 0; i < candidates.Count; i++)
            if (candidates[i].TradingAccountId != accountId)
                conflicts[i] = "An import candidate belongs to a different Trading Account.";

        var byFill = persisted.ToLookup(record =>
            (record.BrokerSymbol.ToUpperInvariant(), record.Side, record.ExternalExecutionId));
        var allocations = candidates.SelectMany((candidate, owner) =>
            candidate.OrderedExecutions.Select((execution, index) =>
                new { Candidate = candidate, Owner = owner, Index = index, Execution = execution }));
        foreach (var group in allocations.GroupBy(item =>
                     (item.Execution.BrokerSymbol.ToUpperInvariant(), item.Execution.Side, item.Execution.ExternalFillId)))
        {
            token.ThrowIfCancellationRequested();
            void Block(string reason)
            {
                foreach (var item in group) conflicts.TryAdd(item.Owner, reason);
            }
            var parts = group.OrderBy(item => item.Execution.AllocationIndex).ToArray();
            TradovatePreparedExecution source = parts[0].Execution;
            decimal sourceQuantity = source.SourceFillQuantity ?? source.Quantity;
            bool whole = parts.Length == 1 && source.AllocationIndex == 0;
            bool reversal = parts.Length == 2 && source.AllocationIndex == 0 &&
                parts[1].Execution.AllocationIndex == 1 && parts[0].Owner != parts[1].Owner &&
                parts[0].Index == parts[0].Candidate.OrderedExecutions.Count - 1 &&
                parts[1].Index == 0 &&
                parts[0].Candidate.ProvisionalDirection != parts[1].Candidate.ProvisionalDirection;
            if ((!whole && !reversal) || sourceQuantity <= 0m ||
                parts.Any(item => item.Execution.Quantity <= 0m ||
                    (item.Execution.SourceFillQuantity ?? item.Execution.Quantity) != sourceQuantity ||
                    item.Execution.Price != source.Price ||
                    item.Execution.ExecutedAtUtc != source.ExecutedAtUtc) ||
                parts.Sum(item => item.Execution.Quantity) != sourceQuantity)
            {
                Block("Broker fill allocations do not conserve one source fill or form a closing/opening reversal pair.");
                continue;
            }

            var existing = byFill[group.Key].ToArray();
            if (existing.Length == 0)
            {
                continue;
            }

            if (existing.Length != parts.Length || parts.Any(part => !existing.Any(record =>
                    record.AllocationIndex == part.Execution.AllocationIndex &&
                    (record.SourceFillQuantity is null ||
                        (record.SourceFillQuantity == sourceQuantity &&
                         record.AllocatedQuantity == part.Execution.Quantity &&
                         record.SourceFillPrice == source.Price)))))
            {
                Block("The import overlaps a partial or changed broker fill allocation set. Check the complete original source and both trades of any partially deleted reversal. Restore missing history from backup before retrying.");
                continue;
            }

            if (verifiedTimes && existing.Any(record => record.SourceFillExecutedAtUtc is null))
                Block("An existing Trade lacks original fill timestamp evidence. Review its executions separately before importing verified costs.");
            if (existing.Any(record => record.SourceFillQuantity is not null &&
                !MatchesRecordedTime(record.SourceFillExecutedAtUtc, source.ExecutedAtUtc, verifiedTimes)))
                Block(verifiedTimes
                    ? "An existing Trade was imported with a different timestamp for the same fill ID. Review the saved Trade against Fills UTC before importing. The importer preserves the saved Trade."
                    : "The import overlaps a partial or changed broker fill allocation set. Check the complete original source and both trades of any partially deleted reversal. Restore missing history from backup before retrying.");
        }

        return conflicts;
    }

    private static bool MatchesRecordedTime(DateTimeOffset? recorded, DateTimeOffset incoming, bool verifiedTimes)
    {
        // Performance has whole seconds. Allow the more precise Fills instant on either
        // side of a replay, but never round two precise instants into a match.
        if (recorded is not { } saved) return false;
        if (saved == incoming) return true;
        var performance = verifiedTimes ? saved : incoming;
        return performance.UtcTicks % TimeSpan.TicksPerSecond == 0 &&
            saved.ToUnixTimeSeconds() == incoming.ToUnixTimeSeconds();
    }

    private static InstrumentResolution ResolveInstrument(
        TradovatePreparedTradeCandidate candidate,
        TradovateImportPreparationResult preparation,
        IReadOnlyList<InstrumentRecord> currentInstruments,
        DateTimeOffset importedAtUtc)
    {
        TradovateCanonicalInstrumentResolution expected = preparation
            .InstrumentResolution.CanonicalInstrumentResolutions
            .Single(resolution => string.Equals(
                resolution.CanonicalSymbol,
                candidate.CanonicalSymbol,
                StringComparison.Ordinal));

        InstrumentRecord[] matches = currentInstruments
            .Where(record => string.Equals(
                record.Symbol,
                candidate.CanonicalSymbol,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (candidate.ExistingInstrumentId.HasValue)
        {
            if (matches.Length != 1 ||
                matches[0].Id != candidate.ExistingInstrumentId.Value ||
                expected.ExistingInstrument is null ||
                !MateriallyMatches(
                    matches[0],
                    candidate.CanonicalSymbol,
                    expected.ExistingInstrument))
            {
                return InstrumentResolution.Conflict(
                    $"Instrument '{candidate.CanonicalSymbol}' changed after preview.");
            }

            return new InstrumentResolution(matches[0], false, null);
        }

        TradovateInstrumentCreationProposal proposal =
            candidate.InstrumentCreationProposal!;
        if (matches.Length > 1)
        {
            return InstrumentResolution.Conflict(
                $"Instrument '{candidate.CanonicalSymbol}' is no longer uniquely resolved.");
        }

        if (matches.Length == 1)
        {
            if (!MateriallyMatches(matches[0], proposal))
            {
                return InstrumentResolution.Conflict(
                    $"Instrument '{candidate.CanonicalSymbol}' has conflicting economics.");
            }

            return new InstrumentResolution(matches[0], false, null);
        }

        var instrument = new Instrument(
            proposal.CanonicalSymbol,
            proposal.DisplayName,
            proposal.AssetClass,
            proposal.Exchange,
            proposal.Currency,
            proposal.TickSize,
            proposal.TickValue,
            importedAtUtc);
        return new InstrumentResolution(
            InstrumentPersistenceMapper.ToRecord(instrument),
            true,
            null);
    }

    private static bool MateriallyMatches(
        InstrumentRecord current,
        string canonicalSymbol,
        TradovateExistingInstrumentSnapshot expected) =>
        string.Equals(current.Symbol, canonicalSymbol, StringComparison.OrdinalIgnoreCase) &&
        current.AssetClass == expected.AssetClass &&
        string.Equals(current.Currency, expected.Currency, StringComparison.OrdinalIgnoreCase) &&
        current.TickSize == expected.TickSize &&
        current.TickValue == expected.TickValue;

    private static bool MateriallyMatches(
        InstrumentRecord current,
        TradovateInstrumentCreationProposal expected) =>
        string.Equals(current.Symbol, expected.CanonicalSymbol, StringComparison.OrdinalIgnoreCase) &&
        current.AssetClass == expected.AssetClass &&
        string.Equals(current.Currency, expected.Currency, StringComparison.OrdinalIgnoreCase) &&
        current.TickSize == expected.TickSize &&
        current.TickValue == expected.TickValue;

    private static Trade CreateTrade(
        TradovatePreparedTradeCandidate candidate,
        Guid accountId,
        InstrumentRecord instrument,
        DateTimeOffset importedAtUtc, TradovateVerifiedCosts? costs = null)
    {
        Guid tradeId = Guid.NewGuid();
        TradeExecution[] executions = candidate.OrderedExecutions
            .Select((execution, index) => new TradeExecution(
                tradeId,
                index + 1,
                execution.ExecutedAtUtc,
                execution.Side,
                execution.Quantity,
                execution.Price,
                commission: costs?.For(execution),
                fees: costs is null ? null : 0m,
                execution.ExternalFillId,
                externalOrderId: null,
                execution.BrokerSymbol))
            .ToArray();
        var pricing = new TradePricingSnapshot(
            instrument.TickValue / instrument.TickSize,
            instrument.Currency);
        Trade trade = Trade.Start(
            accountId,
            instrument.Id,
            pricing,
            executions[0],
            importedAtUtc);
        foreach (TradeExecution execution in executions.Skip(1))
        {
            trade.AddExecution(execution, importedAtUtc);
        }

        return trade;
    }

    private sealed record Classification(ImportImpact Impact,
        IReadOnlyList<TradovatePreparedTradeCandidate> NewCandidates, IReadOnlyList<Guid> DuplicateTradeIds);

    private sealed record InstrumentResolution(
        InstrumentRecord? Record,
        bool WasCreated,
        string? ConflictMessage)
    {
        public static InstrumentResolution Conflict(string message) =>
            new(null, false, message);
    }

    private readonly record struct ExecutionIdentity(
        Guid TradingAccountId,
        string BrokerSymbol,
        ExecutionSide Side,
        string ExternalExecutionId,
        int AllocationIndex)
    {
        public static ExecutionIdentity From(TradovateImportedExecutionRecord record) =>
            new(
                record.TradingAccountIdAtImport,
                record.BrokerSymbol.ToUpperInvariant(),
                record.Side,
                record.ExternalExecutionId,
                record.AllocationIndex);
    }
}
