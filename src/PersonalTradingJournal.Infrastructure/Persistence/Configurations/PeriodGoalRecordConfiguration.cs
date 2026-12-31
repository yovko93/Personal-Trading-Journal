using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Persistence.Configurations;

public sealed class PeriodGoalRecordConfiguration : IEntityTypeConfiguration<PeriodGoalRecord>
{
    public void Configure(EntityTypeBuilder<PeriodGoalRecord> builder)
    {
        builder.ToTable("PeriodGoals", table =>
        {
            table.HasCheckConstraint("CK_PeriodGoals_Kind", "Kind IN (0,1)");
            table.HasCheckConstraint("CK_PeriodGoals_Revision", "Revision >= 1");
            table.HasCheckConstraint("CK_PeriodGoals_Text", $"length(Text) <= {PeriodGoal.MaxLength}");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Text).IsRequired().HasMaxLength(PeriodGoal.MaxLength);
        builder.Property(r => r.Revision).IsConcurrencyToken();
        // SQLite considers NULLs distinct. The aggregate scope needs its own unique index.
        builder.HasIndex(r => new { r.Kind, r.FirstDate, r.AccountId }).IsUnique()
            .HasFilter("\"AccountId\" IS NOT NULL");
        builder.HasIndex(r => new { r.Kind, r.FirstDate }).IsUnique()
            .HasFilter("\"AccountId\" IS NULL");
    }
}
