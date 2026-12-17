using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Imports;

internal sealed class ImportHistory(IDbContextFactory<JournalDbContext> factory) : IImportHistory
{
    public async Task<IReadOnlyList<ImportBatch>> ReadAsync(int offset, int limit, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await (from b in db.ImportBatches
                      join account in db.TradingAccounts on b.TradingAccountId equals account.Id
                      orderby b.ImportedAtUtc descending, b.Id descending
                      select new ImportBatch(b.Id, b.TradingAccountId, account.Name, b.ImportedAtUtc,
                          b.Provider, b.Mode, b.Status, b.Imported, b.Updated, b.Skipped, b.CreatedInstruments,
                          b.SourceSha256, b.FillsSha256, b.CashSha256))
            .Skip(offset).Take(limit).ToArrayAsync(token);
    }

    public async Task<IReadOnlyList<ImportTradeLink>> ReadTradesAsync(Guid batchId, int offset, int limit,
        CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.ImportBatchTrades.Where(t => t.BatchId == batchId).OrderBy(t => t.Position)
            .Skip(offset).Take(limit).Select(t => new ImportTradeLink(t.Position, t.TradeId, t.Action))
            .ToArrayAsync(token);
    }

    public async Task ForgetAsync(Guid batchId, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await db.ImportBatches.Where(b => b.Id == batchId).ExecuteDeleteAsync(token);
    }
}
