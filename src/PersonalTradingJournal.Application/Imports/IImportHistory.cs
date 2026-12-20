namespace PersonalTradingJournal.Application.Imports;

public sealed record ImportBatch(Guid Id, Guid TradingAccountId, string AccountName, DateTimeOffset ImportedAtUtc,
    string Provider, string Mode, string Status, int Imported, int Updated, int Skipped, int CreatedInstruments,
    string SourceSha256, string? FillsSha256, string? CashSha256);

public sealed record ImportBatchPage(IReadOnlyList<ImportBatch> Items, int TotalCount);

public sealed record ImportTradeLink(int Position, Guid? TradeId, string Action);

public interface IImportHistory
{
    Task<ImportBatchPage> ReadAsync(int offset, int limit, CancellationToken token = default);
    Task<IReadOnlyList<ImportTradeLink>> ReadTradesAsync(Guid batchId, int offset, int limit, CancellationToken token = default);
    Task ForgetAsync(Guid batchId, CancellationToken token = default);
}
