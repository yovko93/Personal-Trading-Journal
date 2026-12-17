using PersonalTradingJournal.Application.Imports;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Mapping;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Imports.Tradovate;

public sealed partial class TradovateImportStore
{
    private static async Task EvaluateCostsAsync(JournalDbContext context, TradovateImportRequest request,
        ImportChange[] changes, TradovateImportedExecutionRecord[] ledger, TradovateVerifiedCosts costs,
        bool apply, CancellationToken token)
    {
        var byTrade = ledger.ToLookup(e => e.TradeId);
        var reported = request.MatchedPairs!.ToDictionary(p => p.SourceRecordIndex, p => p.SourceReportedPnL);
        var account = request.Preparation.AccountSnapshot!;
        var duplicates = Enumerable.Range(0, changes.Length).Where(i => changes[i].Action == ImportAction.Duplicate);
        foreach (var batch in duplicates.Chunk(400))
        {
            token.ThrowIfCancellationRequested();
            Guid[] ids = batch.Select(i => changes[i].TradeId!.Value).ToArray();
            var records = await context.Trades.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, token);
            var savedExecutions = (await context.TradeExecutions.Where(e => ids.Contains(e.TradeId))
                .ToArrayAsync(token)).ToLookup(e => e.TradeId);
            var projections = await context.TradeBrowse.Where(t => ids.Contains(t.TradeId))
                .ToDictionaryAsync(t => t.TradeId, token);
            foreach (int i in batch)
            {
                token.ThrowIfCancellationRequested();
                Guid id = changes[i].TradeId!.Value;
                var candidate = request.Preparation.PreparedCandidates[i];
                var identities = byTrade[id].ToDictionary(e => e.TradeExecutionId);
                var executions = savedExecutions[id].ToArray();
                try
                {
                    if (!records.TryGetValue(id, out var record) || !projections.TryGetValue(id, out var browse) ||
                        record.TradingAccountId != account.TradingAccountId || record.PricingCurrency != account.Currency ||
                        executions.Length != identities.Count || executions.Any(e =>
                            !identities.TryGetValue(e.Id, out var source) || source.SourceFillPrice != e.Price ||
                            source.AllocatedQuantity != e.Quantity || source.SourceFillExecutedAtUtc != e.ExecutedAtUtc ||
                            source.Side != e.Side || source.BrokerSymbol != e.BrokerSymbol || source.ExternalExecutionId != e.ExternalExecutionId))
                        throw new TradovateCostSourceException("Previously imported executions or Account were edited, or immutable source facts are missing. Costs were not changed.");

                    var original = TradePersistenceMapper.ToDomain(record, executions);
                    if (original.GrossPnL != candidate.SourceRecordIndices.Sum(index => reported[index]))
                        throw new TradovateCostSourceException("Existing Trade Gross differs from verified source Gross. Economics were not changed.");

                    bool changed = false;
                    decimal additional = 0m;
                    foreach (var execution in executions)
                    {
                        var identity = identities[execution.Id];
                        decimal commission = costs.For(identity.ExternalExecutionId, identity.AllocationIndex);
                        if (execution.Commission == commission && execution.Fees == 0m) continue;
                        if (execution.Commission.HasValue || execution.Fees.HasValue)
                            throw new TradovateCostSourceException("Existing known or manually edited costs differ from the source. No costs were overwritten.");
                        if (record.UpdatedAtUtc != identity.ImportedAtUtc)
                            throw new TradovateCostSourceException("This previously imported Trade was edited after import. Unknown costs require separate review and were not changed.");
                        changed = true;
                        additional += commission;
                        if (!apply) continue;
                        execution.Commission = commission;
                        execution.Fees = 0m;
                    }
                    if (!changed) continue;
                    changes[i] = changes[i] with { Action = ImportAction.Enrich, AdditionalCosts = additional };
                    if (!apply) continue;
                    record.UpdatedAtUtc = request.ImportedAtUtc;
                    var updated = TradePersistenceMapper.ToDomain(record, executions);
                    context.Entry(browse).CurrentValues.SetValues(TradeBrowsePersistenceMapper.ToRecord(updated));
                }
                catch (TradovateCostSourceException error)
                {
                    changes[i] = changes[i] with { Action = ImportAction.Conflict, Conflict = error.Message };
                }
            }
            if (!apply) context.ChangeTracker.Clear();
        }
    }
}
