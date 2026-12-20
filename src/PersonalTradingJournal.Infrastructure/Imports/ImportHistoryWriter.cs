using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Imports;

internal sealed record ImportSource(string Provider, string Mode, string SourceSha256,
    string? FillsSha256 = null, string? CashSha256 = null)
{
    // Tradovate accepts prepared data, including callers without a file. Hash source facts
    // before acquiring the write lock, without serializing paths, account snapshots or catalog IDs.
    public static async Task<ImportSource> TradovateAsync(TradovateImportRequest request, CancellationToken token)
    {
        var executions = request.Preparation.PreparedCandidates.Select(c => c.OrderedExecutions.Select(e => new
        {
            e.BrokerSymbol, e.Side, e.ExternalFillId, e.Quantity, e.Price, e.SourceLocalTimestamp,
            e.AllocationIndex, e.SourceFillQuantity, e.SourceRecordIndices
        }));
        var source = await DigestAsync(new { Executions = executions, request.MatchedPairs }, token);
        return request.CostSources is { } costs
            ? new("Tradovate", "Verified costs", source,
                await DigestAsync(costs.Fills, token), await DigestAsync(costs.Cash, token))
            : new("Tradovate", "Performance", source);
    }

    private static async Task<string> DigestAsync<T>(T facts, CancellationToken token)
    {
        using var sha = SHA256.Create();
        await using var stream = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
        await JsonSerializer.SerializeAsync(stream, facts, cancellationToken: token);
        await stream.FlushFinalBlockAsync(token);
        return Convert.ToHexStringLower(sha.Hash!);
    }
}

internal static class ImportHistoryWriter
{
    // Called inside the provider's transaction. No additional tracker graph for large imports.
    public static async Task SaveAsync(JournalDbContext db, Guid accountId, DateTimeOffset at, ImportSource source,
        ImportImpact impact, IReadOnlyList<Guid> imported, int instruments, CancellationToken token)
    {
        var updated = impact.Rows.Where(c => c.Action == ImportAction.Enrich).Select(c => c.TradeId!.Value).ToArray();
        var batch = new ImportBatchRecord
        {
            Id = Guid.NewGuid(), TradingAccountId = accountId, ImportedAtUtc = at,
            Provider = source.Provider, Mode = source.Mode, SourceSha256 = source.SourceSha256,
            FillsSha256 = source.FillsSha256, CashSha256 = source.CashSha256,
            Status = updated.Length == 0 ? "Imported" : imported.Count == 0 ? "Costs updated" : "Imported and updated",
            Imported = imported.Count, Updated = updated.Length, CreatedInstruments = instruments,
            Skipped = impact.Rows.Count(c => c.Action == ImportAction.Duplicate)
        };
        db.ImportBatches.Add(batch);
        await db.SaveChangesAsync(token);
        await InsertLinksAsync(imported, 0, "Imported");
        await InsertLinksAsync(updated, imported.Count, "Costs updated");

        async Task InsertLinksAsync(IReadOnlyList<Guid> ids, int start, string action)
        {
            if (ids.Count == 0) return;
            token.ThrowIfCancellationRequested();
            // SQLite stores Guid keys as uppercase text. json_each supplies zero-based array indices.
            string json = JsonSerializer.Serialize(ids);
            int inserted = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO ImportBatchTrades (BatchId, Position, TradeId, Action)
                SELECT {batch.Id}, {start} + key + 1, upper(value), {action} FROM json_each({json})
                """, token);
            if (inserted != ids.Count) throw new InvalidOperationException("Incomplete import history.");
        }
    }
}
