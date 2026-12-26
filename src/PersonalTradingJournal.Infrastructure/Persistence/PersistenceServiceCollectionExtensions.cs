using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Infrastructure.Backups;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Infrastructure.DailyReview.Coaching;
using PersonalTradingJournal.Application.Common.Storage;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Infrastructure.Imports;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Application.Imports.Topstep;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Application.Screenshots;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Infrastructure.Rules;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Infrastructure.Accounts;
using PersonalTradingJournal.Infrastructure.Analytics;
using PersonalTradingJournal.Infrastructure.Calendar;
using PersonalTradingJournal.Infrastructure.DailyReview;
using PersonalTradingJournal.Infrastructure.Instruments;
using PersonalTradingJournal.Infrastructure.Journals;
using PersonalTradingJournal.Infrastructure.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Imports.Topstep;
using PersonalTradingJournal.Infrastructure.Mistakes;
using PersonalTradingJournal.Infrastructure.Persistence.Initialization;
using PersonalTradingJournal.Infrastructure.Screenshots;
using PersonalTradingJournal.Infrastructure.Setups;
using PersonalTradingJournal.Infrastructure.Trades;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Infrastructure.TradingPlans;
using PersonalTradingJournal.Application.Notebook;
using PersonalTradingJournal.Infrastructure.Notebook;

namespace PersonalTradingJournal.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IApplicationPaths applicationPaths)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(applicationPaths);

        string connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = applicationPaths.DatabasePath,
            ForeignKeys = true,
        }.ToString();

        services.TryAddSingleton(applicationPaths);
        services.AddSingleton<JournalDataSession>(_ => new JournalDataSession(applicationPaths));
        services.AddDbContextFactory<JournalDbContext>((provider, options) =>
        {
            var session = provider.GetRequiredService<JournalDataSession>();
            options.UseSqlite(connectionString).AddInterceptors(new JournalSessionConnectionInterceptor(session));
        });
        services.AddTransient<JournalDatabaseInitializer>();
        services.AddSingleton<INotebookContentCodec, NotebookJsonCodec>();
        services.AddSingleton<INotebookImageValidator, UnavailableNotebookImageValidator>();
        services.AddTransient<INotebookImageFiles>(provider => new NotebookImageFiles(applicationPaths,
            provider.GetRequiredService<IDbContextFactory<JournalDbContext>>(), provider.GetRequiredService<INotebookImageValidator>()));
        services.AddTransient<INotebookImages, NotebookImageService>();
        services.AddTransient<INotebookService, NotebookService>();
        services.AddTransient<INotebookRecoveryStore, NotebookRecoveryStore>();
        services.AddTransient<ITradingPlanStore, TradingPlanStore>();
        services.AddTransient<IDailyTradingPrincipleStore, DailyTradingPrincipleStore>();
        services.AddTransient<ITradingPlanReferenceReader, TradingPlanReferenceReader>();
        services.AddTransient<WriteTradingPlanUseCase>();
        services.AddTransient<IDatabaseSnapshotService>(_ => new SqliteDatabaseSnapshotService(applicationPaths));
        services.AddTransient<IRestorePreflightService, RestorePreflightService>();
        services.AddTransient<IJournalRestoreService>(_ => new JournalRestoreService(applicationPaths));
        services.AddTransient<IPortableExportService>(provider => new PortableExportService(applicationPaths,
            provider.GetRequiredService<IDatabaseSnapshotService>()));
        services.AddTransient<IBackupArchiveService>(provider => new BackupArchiveService(applicationPaths,
            provider.GetRequiredService<IDatabaseSnapshotService>()));
        services.AddTransient<TradeBrowseProjectionReconciler>();
        services.AddTransient<IAccountPayoutStore, AccountPayoutStore>();
        services.AddTransient<ITradingAccountReader, TradingAccountReader>();
        services.AddTransient<ITradingAccountBalanceReader, TradingAccountReader>();
        services.AddTransient<ITradingAccountStore, TradingAccountStore>();
        services.AddTransient<ITradingRuleStore, TradingRuleRepository>();
        services.AddTransient<IRuleTitleStore, RuleTitleStore>();
        services.AddTransient<ITradingRuleAssessmentStore, TradingRuleRepository>();
        services.AddTransient<ITradingRuleReader, TradingRuleRepository>();
        services.AddTransient<ITradingRuleOrderStore, TradingRuleRepository>();
        services.AddTransient<IManualRuleAssessmentReader, TradingRuleRepository>();
        services.AddTransient<IAutomaticRuleChecks, TradingRuleRepository>();
        services.AddTransient<WriteTradingRuleUseCase>();
        services.AddTransient<RecordTradingRuleAssessmentUseCase>();
        services.AddTransient<IDailyJournalRepository, DailyJournalRepository>();
        services.AddTransient<IPreviousJournalFocusReader, DailyJournalRepository>();
        services.AddTransient<IDailyJournalHistoryReader, DailyJournalHistoryReader>();
        services.AddTransient<IDailyJournalStatusReader, DailyJournalStatusReader>();
        services.AddTransient<IDailyJournalDayReader, DailyJournalRepository>();
        services.AddTransient<
            ITradingAccountDeletionStore,
            TradingAccountDeletionStore>();
        services.AddTransient<IInstrumentReader, InstrumentReader>();
        services.AddTransient<IInstrumentStore, InstrumentStore>();
        services.AddTransient<IInstrumentDeletionStore, InstrumentDeletionStore>();
        services.AddTransient<ITradingSetupReader, TradingSetupReader>();
        services.AddTransient<ISetupExampleStore, SetupExampleStore>();
        services.AddTransient<ITradingSetupStore, TradingSetupStore>();
        services.AddTransient<IPlaybookImageStorage>(provider => new PlaybookImageStorage(applicationPaths,
            provider.GetRequiredService<ITradeScreenshotFileStorage>()));
        services.AddTransient<ITradingSetupNameChecker, TradingSetupNameChecker>();
        services.AddTransient<ITradingSetupDeletionStore, TradingSetupDeletionStore>();
        services.AddTransient<ITradingMistakeReader, TradingMistakeReader>();
        services.AddTransient<ITradingMistakeStore, TradingMistakeStore>();
        services.AddTransient<ITradingMistakeNameChecker, TradingMistakeNameChecker>();
        services.AddTransient<
            ITradingMistakeDeletionStore,
            TradingMistakeDeletionStore>();
        services.AddTransient<ITradeMistakeReader, TradeMistakeReader>();
        services.AddTransient<ITradeMistakeStore, TradeMistakeStore>();
        services.AddTransient<
            IManualTradeReferenceDataReader,
            ManualTradeReferenceDataReader>();
        services.AddTransient<ITradeStore, TradeStore>();
        services.AddTransient<IManualTradeScreenshotStore, TradeStore>();
        services.AddTransient<ITradeMutationStore, TradeMutationStore>();
        services.AddTransient<IImportedTradeDescriptionStore, TradeMutationStore>();
        services.AddTransient<ITradeInitialRiskStore, TradeMutationStore>();
        services.AddTransient<ITradeDeletionStore, TradeDeletionStore>();
        services.AddTransient<IAccountTradeDeletionStore, AccountTradeDeletionStore>();
        services.AddTransient<ITradeListReader, TradeListReader>();
        services.AddTransient<IDashboardAnalyticsReader, DashboardAnalyticsReader>();
        services.AddTransient<IBreakdownAnalyticsReader, BreakdownAnalyticsReader>();
        services.AddTransient<IPerformanceReader, PerformanceReader>();
        services.AddTransient<ITradingCalendarReader, TradingCalendarReader>();
        services.AddTransient<ITradingCalendarDayReader, TradingCalendarDayReader>();
        services.AddTransient<IDailyReviewEvidenceReader, DailyReviewEvidenceReader>();
        services.AddTransient<PersonalTradingJournal.Application.PeriodReviews.IPeriodReviewEvidenceReader,
            PersonalTradingJournal.Infrastructure.PeriodReviews.PeriodReviewEvidenceReader>();
        services.AddTransient<PersonalTradingJournal.Application.PeriodReviews.IPeriodComparisonEvidenceReader,
            PersonalTradingJournal.Infrastructure.PeriodReviews.PeriodReviewEvidenceReader>();
        services.AddTransient<ICoachingAnalysisRepository, CoachingAnalysisRepository>();
        services.AddTransient<PersonalTradingJournal.Application.PeriodReviews.IPeriodGoalRepository,
            PersonalTradingJournal.Infrastructure.PeriodReviews.PeriodGoalRepository>();
        services.AddTransient<PersonalTradingJournal.Application.PeriodReviews.Coaching.IPeriodReviewRepository,
            PersonalTradingJournal.Infrastructure.PeriodReviews.PeriodReviewRepository>();
        services.AddTransient<ITradeDetailReader, TradeDetailReader>();
        services.AddTransient<ITradeExistenceReader, TradeExistenceReader>();
        services.AddTransient<IImportHistory, ImportHistory>();
        services.AddTransient<ITradovateImportStore, TradovateImportStore>();
        services.AddTransient<ITradovateAccountLinker, TradovateAccountLinker>();
        services.AddTransient<ITopstepImportStore, TopstepImportStore>();
        services.AddSingleton<TopstepImportChangeTracker>();
        services.AddTransient<ITradeScreenshotStore, TradeScreenshotStore>();
        services.AddTransient<
            ITradeScreenshotDeletionStore,
            TradeScreenshotDeletionStore>();
        services.AddTransient<ITradeScreenshotReader, TradeScreenshotReader>();
        services.AddTransient<
            ITradeScreenshotContentReader,
            TradeScreenshotContentReader>();
        services.AddSingleton<ITradeScreenshotFileStorage>(provider =>
            new RetainedScreenshotFileStorage(applicationPaths, provider.GetRequiredService<IDbContextFactory<JournalDbContext>>()));

        return services;
    }
}
