using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Infrastructure.Persistence.Converters;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Persistence.Configurations;

internal static class ImportHistoryConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        var batch = model.Entity<ImportBatchRecord>();
        batch.ToTable("ImportBatches");
        batch.HasKey(b => b.Id);
        batch.Property(b => b.Id).ValueGeneratedNever();
        batch.Property(b => b.ImportedAtUtc).HasConversion<SqliteUtcDateTimeOffsetConverter>();
        batch.HasIndex(b => new { b.ImportedAtUtc, b.Id });
        batch.HasOne<TradingAccountRecord>().WithMany().HasForeignKey(b => b.TradingAccountId)
            .OnDelete(DeleteBehavior.Cascade);
        batch.Property(b => b.SourceSha256).HasMaxLength(64);
        batch.Property(b => b.FillsSha256).HasMaxLength(64);
        batch.Property(b => b.CashSha256).HasMaxLength(64);

        var link = model.Entity<ImportBatchTradeRecord>();
        link.ToTable("ImportBatchTrades");
        link.HasKey(t => new { t.BatchId, t.Position });
        link.HasOne<ImportBatchRecord>().WithMany().HasForeignKey(t => t.BatchId).OnDelete(DeleteBehavior.Cascade);
        // Keep the original result, even if a Trade is deleted and the same source later imported again.
        link.HasOne<TradeRecord>().WithMany().HasForeignKey(t => t.TradeId).OnDelete(DeleteBehavior.SetNull);
    }
}
