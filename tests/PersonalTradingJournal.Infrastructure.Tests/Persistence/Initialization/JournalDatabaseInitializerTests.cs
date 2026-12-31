using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Common.Storage;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Initialization;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Initialization;

public sealed class JournalDatabaseInitializerTests
{
    private const string InitialMigrationId = "20260908122839_InitialCreate";
    private const string RemoveStrategiesMigrationId = "20260914212911_RemoveStrategies";
    private const string TradeBrowseMigrationId =
        "20260917165522_AddTradeBrowseProjection";
    private const string TradovateImportMigrationId =
        "20260923074655_AddTradovateImportPersistence";
    private const string FillAllocationsMigrationId =
        "20260925214352_AddTradovateFillAllocations";
    private const string TopstepImportMigrationId = "20260928201843_AddTopstepImportPersistence";
    private const string DailyJournalsMigrationId = "20261004145757_AddDailyJournals";
    private const string DailyReviewMigrationId = "20261004165044_AddDailyJournalReviewAnswers";
    private const string CoachingAnalysisMigrationId = "20261008195353_AddCoachingAnalysisSnapshots";
    private const string PlaybookMigrationId = "20261011154034_AddPlaybookHistory";
    private const string PlaybookImagesMigrationId = "20261011171154_AddPlaybookExampleImages";

    [Fact]
    public async Task InitializeAsyncCreatesMigratedUsableEmptyDatabase()
    {
        await RunWithTemporaryPathsAsync(async applicationPaths =>
        {
            var services = new ServiceCollection();
            services.AddPersistence(applicationPaths);

            await using ServiceProvider serviceProvider = services.BuildServiceProvider();
            JournalDatabaseInitializer initializer =
                serviceProvider.GetRequiredService<JournalDatabaseInitializer>();
            JournalDatabaseInitializer secondInitializer =
                serviceProvider.GetRequiredService<JournalDatabaseInitializer>();

            Assert.NotSame(initializer, secondInitializer);
            Assert.False(File.Exists(applicationPaths.DatabasePath));

            await initializer.InitializeAsync();

            Assert.True(File.Exists(applicationPaths.DatabasePath));

            IDbContextFactory<JournalDbContext> contextFactory =
                serviceProvider.GetRequiredService<IDbContextFactory<JournalDbContext>>();
            await using JournalDbContext context =
                await contextFactory.CreateDbContextAsync();

            Assert.Equal(
                [InitialMigrationId, RemoveStrategiesMigrationId, TradeBrowseMigrationId,
                    TradovateImportMigrationId, FillAllocationsMigrationId, TopstepImportMigrationId,
                    DailyJournalsMigrationId, DailyReviewMigrationId, CoachingAnalysisMigrationId, PlaybookMigrationId, PlaybookImagesMigrationId, "20261011175435_AddTradePlaybookAssociations", "20261011220636_AllowUnreferencedPlaybookRevisionDeletion", "20261012163222_AddTradingRules", "20261012194059_AddDeterministicRuleChecks", "20261012205801_GlobalTradingRuleCatalog", "20261012214801_OptionalGlobalRuleEvidence", "20261013090509_OptionalGlobalRuleCriterion", "20261013102243_AddTradingRuleOrder", "20261015091425_AddSavedPeriodReviews", "20261017152354_AddTradingPlans", "20261019080838_SharedTradingPlansAndScreenshots", "20261019100107_DirectPlaybookDefinitions", "20261019160256_TombstoneTradingPlans", "20261019171746_AddDailyTradingPrinciples", "20261020085611_AddNotebook", "20261020130020_AddNotebookRecovery", "20261020180223_AddNotebookOwnedImageFiles", "20261021121554_AddNotebookDeletionCleanup", "20261108232624_AddAccountPayouts", "20261114204255_SimplifyTradeWorkspace", "20261122212516_RetirePlaybook", "20261123085402_AddSetupExamples", "20261204134350_AddRuleTitles", "20261211230514_AddTradeInitialRisk", "20261216112525_RemoveJournalRevisions", "20261217154859_AddImportHistory", "20261224175637_AddPeriodGoals"],
                await context.Database.GetAppliedMigrationsAsync());
            Assert.Equal(0, await context.Instruments.CountAsync());
            Assert.Equal(0, await context.TradingAccounts.CountAsync());
            Assert.Equal(0, await context.Trades.CountAsync());
            Assert.Equal(0, await context.TradeBrowse.CountAsync());
            Assert.Equal(0, await context.TradeExecutions.CountAsync());
            Assert.Equal(0, await context.TradeScreenshots.CountAsync());
            Assert.Equal(0, await context.TradeMistakes.CountAsync());
            Assert.Equal(0, await context.TradovateImportedExecutions.CountAsync());
            Assert.Equal(0, await context.TopstepImportedRows.CountAsync());
            Assert.Equal(0, await context.DailyJournals.CountAsync());
            Assert.Equal(0, await context.CoachingAnalyses.CountAsync());
            Assert.Equal(0, await context.NotebookNotes.CountAsync());
            Assert.Equal(0, await context.NotebookFolders.CountAsync());
            Assert.Equal(0, await context.NotebookTags.CountAsync());
            Assert.Equal(0, await context.NotebookTagAssignments.CountAsync());
            Assert.Equal(0, await context.NotebookImages.CountAsync());
            Assert.Equal(0, await context.NotebookLinks.CountAsync());

            IProperty executedAtProperty = context.Model
                .FindEntityType(typeof(TradeExecutionRecord))!
                .FindProperty(nameof(TradeExecutionRecord.ExecutedAtUtc))!;
            Assert.Equal(
                typeof(DateTime),
                executedAtProperty.GetValueConverter()!.ProviderClrType);

            context.TradeExecutions.Add(new TradeExecutionRecord
            {
                Id = Guid.NewGuid(),
                TradeId = Guid.NewGuid(),
                Sequence = 1,
                ExecutedAtUtc = DateTimeOffset.UtcNow,
                Side = ExecutionSide.Buy,
                Quantity = 1m,
                Price = 20_000m,
                Commission = 1m,
                Fees = 0.25m,
                ExternalExecutionId = null,
                ExternalOrderId = null,
                BrokerSymbol = "NQ",
            });

            await Assert.ThrowsAsync<DbUpdateException>(
                () => context.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task InitializeAsyncIsIdempotent()
    {
        await RunWithTemporaryPathsAsync(async applicationPaths =>
        {
            var services = new ServiceCollection();
            services.AddPersistence(applicationPaths);

            await using ServiceProvider serviceProvider = services.BuildServiceProvider();
            JournalDatabaseInitializer initializer =
                serviceProvider.GetRequiredService<JournalDatabaseInitializer>();

            await initializer.InitializeAsync();
            await initializer.InitializeAsync();

            IDbContextFactory<JournalDbContext> contextFactory =
                serviceProvider.GetRequiredService<IDbContextFactory<JournalDbContext>>();
            await using (JournalDbContext context =
                         await contextFactory.CreateDbContextAsync())
            {
                Assert.Equal(
                    [InitialMigrationId, RemoveStrategiesMigrationId, TradeBrowseMigrationId,
                        TradovateImportMigrationId, FillAllocationsMigrationId, TopstepImportMigrationId,
                    DailyJournalsMigrationId, DailyReviewMigrationId, CoachingAnalysisMigrationId, PlaybookMigrationId, PlaybookImagesMigrationId, "20261011175435_AddTradePlaybookAssociations", "20261011220636_AllowUnreferencedPlaybookRevisionDeletion", "20261012163222_AddTradingRules", "20261012194059_AddDeterministicRuleChecks", "20261012205801_GlobalTradingRuleCatalog", "20261012214801_OptionalGlobalRuleEvidence", "20261013090509_OptionalGlobalRuleCriterion", "20261013102243_AddTradingRuleOrder", "20261015091425_AddSavedPeriodReviews", "20261017152354_AddTradingPlans", "20261019080838_SharedTradingPlansAndScreenshots", "20261019100107_DirectPlaybookDefinitions", "20261019160256_TombstoneTradingPlans", "20261019171746_AddDailyTradingPrinciples", "20261020085611_AddNotebook", "20261020130020_AddNotebookRecovery", "20261020180223_AddNotebookOwnedImageFiles", "20261021121554_AddNotebookDeletionCleanup", "20261108232624_AddAccountPayouts", "20261114204255_SimplifyTradeWorkspace", "20261122212516_RetirePlaybook", "20261123085402_AddSetupExamples", "20261204134350_AddRuleTitles", "20261211230514_AddTradeInitialRisk", "20261216112525_RemoveJournalRevisions", "20261217154859_AddImportHistory", "20261224175637_AddPeriodGoals"],
                    await context.Database.GetAppliedMigrationsAsync());
            }

            await using var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = applicationPaths.DatabasePath,
                    ForeignKeys = true,
                }.ToString());
            await connection.OpenAsync();

            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";";
            Assert.Equal(38L, (long)(await command.ExecuteScalarAsync())!);
        });
    }

    [Fact]
    public async Task InitializeAsyncPropagatesCancellation()
    {
        await RunWithTemporaryPathsAsync(async applicationPaths =>
        {
            var services = new ServiceCollection();
            services.AddPersistence(applicationPaths);

            await using ServiceProvider serviceProvider = services.BuildServiceProvider();
            JournalDatabaseInitializer initializer =
                serviceProvider.GetRequiredService<JournalDatabaseInitializer>();
            using var cancellationSource = new CancellationTokenSource();
            await cancellationSource.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => initializer.InitializeAsync(cancellationSource.Token));
        });
    }

    private static async Task RunWithTemporaryPathsAsync(
        Func<TestApplicationPaths, Task> test)
    {
        string testDirectory = Path.Combine(
            Path.GetTempPath(),
            $"{nameof(JournalDatabaseInitializerTests)}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(testDirectory);
        var applicationPaths = new TestApplicationPaths(testDirectory);

        try
        {
            await test(applicationPaths);
        }
        finally
        {
            SqliteTestPoolCleanup.ClearPersistencePools(applicationPaths.DatabasePath);
            Directory.Delete(testDirectory, recursive: true);
            Assert.False(Directory.Exists(testDirectory));
        }
    }

    private sealed class TestApplicationPaths : IApplicationPaths
    {
        public TestApplicationPaths(string dataDirectory)
        {
            DataDirectory = dataDirectory;
            DatabasePath = Path.Combine(dataDirectory, "runtime-initialization.db");
            SettingsPath = Path.Combine(dataDirectory, "settings.json");
            ScreenshotsDirectory = Path.Combine(dataDirectory, "screenshots");
            LogsDirectory = Path.Combine(dataDirectory, "logs");
            BackupsDirectory = Path.Combine(dataDirectory, "backups");
        }

        public string DataDirectory { get; }

        public string DatabasePath { get; }

        public string SettingsPath { get; }

        public string ScreenshotsDirectory { get; }

        public string LogsDirectory { get; }

        public string BackupsDirectory { get; }
    }
}
