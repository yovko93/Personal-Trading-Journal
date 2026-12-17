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
        var persisted = await ReadIdentitiesAsync(context, accountId, cancellationToken);
        return ClassifyCandidates(preparation.PreparedCandidates, persisted, accountId, verifiedTimes: true).ConflictMessage;
    }

    private static Task<TradovateImportedExecutionRecord[]> ReadIdentitiesAsync(
        JournalDbContext context, Guid accountId, CancellationToken cancellationToken) =>
        context.TradovateImportedExecutions.AsNoTracking()
            .Where(record => record.TradingAccountIdAtImport == accountId)
            .ToArrayAsync(cancellationToken);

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

        var persistedIdentities = await ReadIdentitiesAsync(context, accountId, cancellationToken);

        Classification classification = ClassifyCandidates(
            request.Preparation.PreparedCandidates,
            persistedIdentities,
            accountId, verifiedTimes: request.CostSources is not null);
        if (classification.ConflictMessage is not null)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return TradovateImportResult.Blocked(
                TradovateImportConflictCodes.DeduplicationConflict,
                classification.ConflictMessage);
        }

        TradovateVerifiedCosts? costs = null;
        int updatedCostTrades = 0;
        if (request.CostSources is not null)
        {
            try
            {
                costs = TradovateCostReconciler.Reconcile(request.Preparation, request.MatchedPairs ?? [], request.CostSources);
                updatedCostTrades = await UpdateExistingCostsAsync(context, request, classification.DuplicateTradeIds,
                    persistedIdentities, costs, cancellationToken);
            }
            catch (TradovateCostSourceException error)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return TradovateImportResult.Blocked("COST_RECONCILIATION_BLOCKED", error.Message);
            }
        }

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

            instrumentByCanonical.Add(candidate.CanonicalSymbol, resolution.Record!);
            if (resolution.WasCreated)
            {
                newInstrumentRecords.Add(resolution.Record!);
            }
        }

        var reported = request.MatchedPairs?.ToDictionary(p => p.SourceRecordIndex, p => p.SourceReportedPnL);
        var importedTradeIds = new List<Guid>();
        var tradeRecords = new List<TradeRecord>();
        var executionRecords = new List<TradeExecutionRecord>();
        var browseRecords = new List<TradeBrowseRecord>();
        var identityRecords = new List<TradovateImportedExecutionRecord>();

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
            tradeRecords.Add(TradePersistenceMapper.ToRecord(trade));
            browseRecords.Add(TradeBrowsePersistenceMapper.ToRecord(trade));
            foreach (TradeExecution execution in trade.Executions)
            {
                TradovatePreparedExecution allocation = candidate.OrderedExecutions
                    .Single(item => item.ExternalFillId == execution.ExternalExecutionId &&
                        item.Side == execution.Side && item.BrokerSymbol == execution.BrokerSymbol);
                executionRecords.Add(TradeExecutionPersistenceMapper.ToRecord(execution));
                identityRecords.Add(new TradovateImportedExecutionRecord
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
        }

        context.Instruments.AddRange(newInstrumentRecords);
        context.Trades.AddRange(tradeRecords);
        context.TradeExecutions.AddRange(executionRecords);
        context.TradeBrowse.AddRange(browseRecords);
        context.TradovateImportedExecutions.AddRange(identityRecords);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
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

    private static Classification ClassifyCandidates(
        IReadOnlyList<TradovatePreparedTradeCandidate> candidates,
        IReadOnlyList<TradovateImportedExecutionRecord> persisted,
        Guid accountId, bool verifiedTimes)
    {
        string? allocationConflict = ValidateAllocations(candidates, persisted, accountId, verifiedTimes);
        if (allocationConflict is not null)
        {
            return Classification.Conflict(allocationConflict);
        }

        var newCandidates = new List<TradovatePreparedTradeCandidate>();
        var duplicateTradeIds = new List<Guid>();
        // Keep every historical match. Colliding case variants must block, never
        // select an arbitrary winner or rewrite older source evidence.
        var byIdentity = persisted.ToLookup(ExecutionIdentity.From);
        var byTrade = persisted.ToLookup(r => r.TradeId, ExecutionIdentity.From);
        var incomingOwners = new Dictionary<ExecutionIdentity, int>();

        for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
        {
            TradovatePreparedTradeCandidate candidate = candidates[candidateIndex];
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
                return Classification.Conflict(
                    "An external execution identity appears in more than one import candidate.");
            }

            foreach (ExecutionIdentity key in keys)
            {
                incomingOwners[key] = candidateIndex;
            }

            var matches = keys.SelectMany(key => byIdentity[key]).ToArray();
            if (matches.Length == 0)
            {
                newCandidates.Add(candidate);
                continue;
            }

            if (matches.Length != keys.Length ||
                matches.Select(record => record.TradeId).Distinct().Count() != 1)
            {
                return Classification.Conflict(
                    "The import overlaps an incomplete or cross-Trade execution identity set.");
            }

            Guid tradeId = matches[0].TradeId;
            var persistedTradeKeys = byTrade[tradeId].ToArray();
            if (persistedTradeKeys.Length != keys.Length ||
                !persistedTradeKeys.ToHashSet().SetEquals(keys))
            {
                return Classification.Conflict(
                    "The persisted Trade identity set does not exactly match the import candidate.");
            }

            duplicateTradeIds.Add(tradeId);
        }

        return new Classification(
            newCandidates,
            duplicateTradeIds.Distinct().ToArray(),
            null);
    }

    private static string? ValidateAllocations(
        IReadOnlyList<TradovatePreparedTradeCandidate> candidates,
        IReadOnlyList<TradovateImportedExecutionRecord> persisted,
        Guid accountId, bool verifiedTimes)
    {
        if (candidates.Any(candidate => candidate.TradingAccountId != accountId))
        {
            return "An import candidate belongs to a different Trading Account.";
        }

        var byFill = persisted.ToLookup(record =>
            (record.BrokerSymbol.ToUpperInvariant(), record.Side, record.ExternalExecutionId));
        var allocations = candidates.SelectMany((candidate, owner) =>
            candidate.OrderedExecutions.Select((execution, index) =>
                new { Candidate = candidate, Owner = owner, Index = index, Execution = execution }));
        foreach (var group in allocations.GroupBy(item =>
                     (item.Execution.BrokerSymbol.ToUpperInvariant(), item.Execution.Side, item.Execution.ExternalFillId)))
        {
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
                return "Broker fill allocations do not conserve one source fill or form a closing/opening reversal pair.";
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
                return "The import overlaps a partial or changed broker fill allocation set. Reuse the complete original source.";
            }

            if (verifiedTimes && existing.Any(record => record.SourceFillExecutedAtUtc is null))
                return "An existing Trade lacks original fill timestamp evidence. Review its executions separately before importing verified costs.";
            if (existing.Any(record => record.SourceFillQuantity is not null &&
                !MatchesRecordedTime(record.SourceFillExecutedAtUtc, source.ExecutedAtUtc, verifiedTimes)))
                return verifiedTimes
                    ? "An existing Trade was imported with a different timestamp for the same fill ID. Review the saved Trade against Fills UTC before importing. The importer preserves the saved Trade."
                    : "The import overlaps a partial or changed broker fill allocation set. Reuse the complete original source.";
        }

        return null;
    }

    private static bool MatchesRecordedTime(DateTimeOffset? recorded, DateTimeOffset incoming, bool verifiedTimes)
    {
        // Performance exports recorded whole seconds. A verified cost update may use that
        // same second, while keeping the original persisted timestamp and precision intact.
        return recorded == incoming || (verifiedTimes &&
            recorded == incoming.AddTicks(-(incoming.Ticks % TimeSpan.TicksPerSecond)));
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

    private sealed record Classification(
        IReadOnlyList<TradovatePreparedTradeCandidate> NewCandidates,
        IReadOnlyList<Guid> DuplicateTradeIds,
        string? ConflictMessage)
    {
        public static Classification Conflict(string message) => new([], [], message);
    }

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
