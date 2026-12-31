using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Infrastructure.Persistence.Configurations;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Persistence;

public sealed class JournalDbContext : DbContext
{
    public JournalDbContext(DbContextOptions<JournalDbContext> options)
        : base(options)
    {
    }

    public DbSet<RuleTitleRecord> RuleTitles => Set<RuleTitleRecord>();
    public DbSet<DailyTradingPrincipleRecord> DailyTradingPrinciples => Set<DailyTradingPrincipleRecord>();
    public DbSet<NotebookNoteRecord> NotebookNotes => Set<NotebookNoteRecord>();
    public DbSet<NotebookRecoveryRecord> NotebookRecoveryDrafts => Set<NotebookRecoveryRecord>();
    public DbSet<NotebookOwnedImageRecord> NotebookOwnedImageFiles => Set<NotebookOwnedImageRecord>();
    public DbSet<NotebookFolderRecord> NotebookFolders => Set<NotebookFolderRecord>();
    public DbSet<NotebookTagRecord> NotebookTags => Set<NotebookTagRecord>();
    public DbSet<NotebookTagAssignmentRecord> NotebookTagAssignments => Set<NotebookTagAssignmentRecord>();
    public DbSet<NotebookLinkRecord> NotebookLinks => Set<NotebookLinkRecord>();
    public DbSet<NotebookImageRecord> NotebookImages => Set<NotebookImageRecord>();
    public DbSet<DailyTradingPrincipleStateRecord> DailyTradingPrincipleState => Set<DailyTradingPrincipleStateRecord>();

    public DbSet<InstrumentRecord> Instruments => Set<InstrumentRecord>();
    public DbSet<TradingPlanRecord> TradingPlans => Set<TradingPlanRecord>();
    public DbSet<TradingPlanReadyRecord> TradingPlanReadyRevisions => Set<TradingPlanReadyRecord>();
    public DbSet<TradingPlanAssetRecord> TradingPlanAssets => Set<TradingPlanAssetRecord>();

    public DbSet<TradingAccountRecord> TradingAccounts => Set<TradingAccountRecord>();

    public DbSet<TradingRuleRevisionRecord> TradingRuleRevisions => Set<TradingRuleRevisionRecord>();
    public DbSet<TradingRulePositionRecord> TradingRulePositions => Set<TradingRulePositionRecord>();
    public DbSet<TradingRuleCatalogStateRecord> TradingRuleCatalogState => Set<TradingRuleCatalogStateRecord>();
    public DbSet<TradingRuleAssessmentRecord> TradingRuleAssessments => Set<TradingRuleAssessmentRecord>();

    public DbSet<DailyJournalRecord> DailyJournals => Set<DailyJournalRecord>();

    public DbSet<CoachingAnalysisRecord> CoachingAnalyses => Set<CoachingAnalysisRecord>();
    public DbSet<PeriodReviewRecord> PeriodReviews => Set<PeriodReviewRecord>();
    public DbSet<PeriodGoalRecord> PeriodGoals => Set<PeriodGoalRecord>();


    public DbSet<TradingSetupRecord> TradingSetups => Set<TradingSetupRecord>();

    public DbSet<SetupExampleRecord> SetupExamples => Set<SetupExampleRecord>();
    public DbSet<ArchivedPlaybookFile> ArchivedPlaybookFiles => Set<ArchivedPlaybookFile>();

    public DbSet<TradingMistakeRecord> TradingMistakes => Set<TradingMistakeRecord>();

    public DbSet<TradeRecord> Trades => Set<TradeRecord>();

    public DbSet<TradeBrowseRecord> TradeBrowse => Set<TradeBrowseRecord>();

    public DbSet<TradeExecutionRecord> TradeExecutions => Set<TradeExecutionRecord>();

    public DbSet<TradeScreenshotRecord> TradeScreenshots => Set<TradeScreenshotRecord>();

    public DbSet<TradeMistakeRecord> TradeMistakes => Set<TradeMistakeRecord>();

    public DbSet<ImportBatchRecord> ImportBatches => Set<ImportBatchRecord>();
    public DbSet<ImportBatchTradeRecord> ImportBatchTrades => Set<ImportBatchTradeRecord>();

    public DbSet<TopstepImportedRowRecord> TopstepImportedRows => Set<TopstepImportedRowRecord>();

    public DbSet<TradovateImportedExecutionRecord> TradovateImportedExecutions =>
        Set<TradovateImportedExecutionRecord>();

    public DbSet<AccountPayoutRecord> AccountPayouts => Set<AccountPayoutRecord>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<SetupExampleRecord>(b =>
        {
            b.ToTable("SetupExamples");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).ValueGeneratedNever();
            b.Property(e => e.Timeframe).HasMaxLength(80);
            b.HasOne<TradingSetupRecord>().WithMany().HasForeignKey(e => e.SetupId).OnDelete(DeleteBehavior.Cascade);
        });
        NotebookConfiguration.Configure(modelBuilder);
        ImportHistoryConfiguration.Configure(modelBuilder);
        modelBuilder.Entity<AccountPayoutRecord>(entity =>
        {
            entity.ToTable("AccountPayouts", table => table.HasCheckConstraint("CK_AccountPayouts_Positive", "CAST(Amount AS REAL) > 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Currency).IsRequired();
            entity.Property(x => x.CreatedAtUtc).HasConversion(new PersonalTradingJournal.Infrastructure.Persistence.Converters.SqliteUtcDateTimeOffsetConverter());
            entity.HasOne<TradingAccountRecord>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<RuleTitleRecord>(b =>
        {
            b.ToTable("RuleTitles", t => t.HasCheckConstraint("CK_RuleTitles_Content", "length(trim(Name)) > 0 AND length(Name) <= 500 AND Position > 0 AND Version > 0"));
            b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(500).IsRequired();
            b.HasIndex(x => x.Position).IsUnique();
        });
        modelBuilder.Entity<DailyTradingPrincipleRecord>(b =>
        {
            b.ToTable("DailyTradingPrinciples", t => t.HasCheckConstraint("CK_DailyTradingPrinciples_Content", "length(trim(Text)) > 0 AND length(Text) <= 500 AND Position > 0"));
            b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Text).IsRequired().HasMaxLength(500);
            b.HasIndex(x => x.Position).IsUnique();
            b.Property(x => x.CreatedAtUtc).HasConversion<PersonalTradingJournal.Infrastructure.Persistence.Converters.SqliteUtcDateTimeOffsetConverter>();
        });
        modelBuilder.Entity<DailyTradingPrincipleStateRecord>(b =>
        {
            b.ToTable("DailyTradingPrincipleState", t => t.HasCheckConstraint("CK_DailyTradingPrincipleState_Singleton", "Id = 1 AND Version >= 0"));
            b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasData(new DailyTradingPrincipleStateRecord { Id = 1, Version = 0 });
        });
        modelBuilder.Entity<ArchivedPlaybookFile>(b =>
        {
            b.ToTable("ArchivedPlaybookFiles");
            b.HasKey(x => x.StorageKey);
        });
        modelBuilder.ApplyConfiguration<TradingPlanRecord>(new TradingPlanConfiguration());
        modelBuilder.ApplyConfiguration<TradingPlanReadyRecord>(new TradingPlanConfiguration());
        modelBuilder.Entity<TradingPlanAssetRecord>(b =>
        {
            b.ToTable("TradingPlanAssets"); b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => x.StorageKey).IsUnique();
            b.HasOne<TradingPlanRecord>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.ApplyConfiguration(new InstrumentRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradingAccountRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradingRuleRevisionRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradingRulePositionConfiguration());
        modelBuilder.ApplyConfiguration(new TradingRuleCatalogStateConfiguration());
        modelBuilder.ApplyConfiguration(new TradingRuleAssessmentRecordConfiguration());
        modelBuilder.ApplyConfiguration(new DailyJournalRecordConfiguration());
        modelBuilder.ApplyConfiguration(new CoachingAnalysisRecordConfiguration());
        modelBuilder.ApplyConfiguration(new PeriodReviewRecordConfiguration());
        modelBuilder.ApplyConfiguration(new PeriodGoalRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradingSetupRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradingMistakeRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradeRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradeBrowseRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradeExecutionRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradeScreenshotRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TradeMistakeRecordConfiguration());
        modelBuilder.ApplyConfiguration(new TopstepImportedRowRecordConfiguration());
        modelBuilder.ApplyConfiguration(
            new TradovateImportedExecutionRecordConfiguration());
    }
}
