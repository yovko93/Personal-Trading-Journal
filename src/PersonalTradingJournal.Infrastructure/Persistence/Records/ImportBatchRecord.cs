namespace PersonalTradingJournal.Infrastructure.Persistence.Records;

public sealed class ImportBatchRecord
{
    public Guid Id { get; set; }
    public Guid TradingAccountId { get; set; }
    public DateTimeOffset ImportedAtUtc { get; set; }
    public required string Provider { get; set; }
    public required string Mode { get; set; }
    public required string Status { get; set; }
    public int Imported { get; set; }
    public int Updated { get; set; }
    public int Skipped { get; set; }
    public int CreatedInstruments { get; set; }
    public required string SourceSha256 { get; set; }
    public string? FillsSha256 { get; set; }
    public string? CashSha256 { get; set; }
}

public sealed class ImportBatchTradeRecord
{
    public Guid BatchId { get; set; }
    public int Position { get; set; }
    public Guid? TradeId { get; set; }
    public required string Action { get; set; }
}
