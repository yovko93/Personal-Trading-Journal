using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Desktop.Imports;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Import;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Infrastructure.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Initialization;
using PersonalTradingJournal.Infrastructure.Storage;
using System.IO;
using System.Text;

namespace PersonalTradingJournal.Desktop.Tests.Import;

public sealed class TradovateImportAcceptanceTests
{
    private const string Csv =
        "symbol,_priceFormat,_priceFormatType,_tickSize,buyFillId,sellFillId,qty,buyPrice,sellPrice,pnl,boughtTimestamp,soldTimestamp,duration\r\n" +
        "MNQU6,2,0,0.25,M10-7-BUY,M10-7-SELL,2,20123.125,20124.375,$5.00,09/10/2026 16:30:03,09/10/2026 16:30:15,12sec";

    [Fact]
    public async Task ConfirmedDesktopWorkflowPersistsOnceAndReportsDuplicateReplay()
    {
        string testRoot = Path.Combine(
            Path.GetTempPath(),
            $"{nameof(TradovateImportAcceptanceTests)}-{Guid.NewGuid():N}");
        var paths = new LocalApplicationPaths(testRoot);
        paths.EnsureDirectoriesExist();
        ServiceProvider? provider = null;

        try
        {
            var services = new ServiceCollection();
            services.AddPersistence(paths);
            provider = services.BuildServiceProvider();
            await provider.GetRequiredService<JournalDatabaseInitializer>()
                .InitializeAsync();

            DateTimeOffset now = new(2026, 9, 23, 15, 30, 0, TimeSpan.Zero);
            var account = new TradingAccount(
                "Tradovate Acceptance",
                TradingAccountType.Personal,
                "Tradovate",
                "M10-7-SIM",
                "USD",
                50000m,
                now.AddDays(-1));
            await provider.GetRequiredService<ITradingAccountStore>().AddAsync(account);

            ITradingAccountReader accountReader =
                provider.GetRequiredService<ITradingAccountReader>();
            var preparation = new TradovateImportPreparationService(accountReader);
            var dialog = new FakeDialogService { ConfirmationResult = true };
            var picker = new ReusableCsvFilePicker(Csv);
            var viewModel = new ImportViewModel(
                accountReader,
                new TradovateCsvParser(),
                new TradovateExecutionReconstructor(),
                new TradovateInstrumentResolver(
                    provider.GetRequiredService<
                        PersonalTradingJournal.Application.Instruments.IInstrumentReader>()),
                preparation,
                new TradovateImportPreviewBuilder(),
                picker,
                new ImportTradovateTradesUseCase(
                    preparation,
                    provider.GetRequiredService<ITradovateImportStore>(),
                    new AcceptanceTimeProvider(now)),
                dialog, new PersonalTradingJournal.Infrastructure.Imports.Csv.ImportCsvFormatDetector(), null!, null!, null!, null!);

            await viewModel.EnsureLoadedAsync();
            viewModel.SelectedSource = viewModel.Sources.Single(s => s.Name == "Tradovate");
            picker.Csv = Csv.Replace("$5.00", "$125.00", StringComparison.Ordinal);
            await viewModel.SelectCsvCommand.ExecuteAsync(null);
            viewModel.SelectedAccount = Assert.Single(viewModel.Accounts);
            await viewModel.BuildPreviewCommand.ExecuteAsync(null);
            Assert.Equal(ImportWorkflowPhase.Blocked, viewModel.Phase);
            var mismatch = Assert.Single(viewModel.Trades);
            Assert.Equal("125.00", mismatch.SourcePnL);
            Assert.Contains("Gross 5.00 USD", mismatch.Economics);
            Assert.Contains("− source -120", mismatch.Economics);
            Assert.Contains(viewModel.Diagnostics, d => d.Code == "SOURCE_GROSS_MISMATCH");
            Assert.False(viewModel.ConfirmImportCommand.CanExecute(null));
            await viewModel.ConfirmImportCommand.ExecuteAsync(null);
            Assert.Null(dialog.ConfirmationRequest);

            picker.Csv = Csv;
            await viewModel.SelectCsvCommand.ExecuteAsync(null);
            await viewModel.BuildPreviewCommand.ExecuteAsync(null);
            Assert.Equal(ImportWorkflowPhase.PreviewReady, viewModel.Phase);
            ImportTradePreviewItem candidate = Assert.Single(viewModel.Trades);
            Assert.Equal(20123.125m, candidate.AverageEntry);
            Assert.Equal(20124.375m, candidate.AverageExit);
            Assert.Contains("Average prices 20123.13 → 20124.38", candidate.Detail);
            Assert.DoesNotContain("− source", candidate.Economics);
            Assert.Equal("5.00", candidate.SourcePnL);
            Assert.Contains("@ 20123.13 ·", candidate.Detail);
            Assert.Contains("@ 20124.38 ·", candidate.Detail);
            Assert.DoesNotContain("20123.125", candidate.Detail);
            var fractional = candidate with { AverageEntry = 26444.805555555555555555556m, AverageExit = 26434.722222222222222222222m };
            Assert.Contains("Average prices 26444.81 → 26434.72", fractional.Detail);
            Assert.Contains("Average prices 26444.81 → —", (fractional with { AverageExit = null }).Detail);

            IDbContextFactory<JournalDbContext> contextFactory =
                provider.GetRequiredService<IDbContextFactory<JournalDbContext>>();
            var calendar = new CalendarViewModel(provider.GetRequiredService<ITradingCalendarReader>(),
                new AcceptanceTimeProvider(now), provider.GetRequiredService<ITradingCalendarDayReader>(), accountReader);
            await calendar.ActivateAsync();
            await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks.SelectMany(w => w.Days)
                .Single(d => d.Date == new DateOnly(2026, 9, 10)));
            viewModel.ImportCommitted += (_, _) => calendar.OnDataCommitted();
            Task originalCalendarRead = calendar.LoadTask;
            dialog.ConfirmationResult = false;
            await viewModel.ConfirmImportCommand.ExecuteAsync(null);
            Assert.Same(originalCalendarRead, calendar.LoadTask);
            Assert.True(calendar.IsSelectedDayEmpty);
            await using (JournalDbContext context = await contextFactory.CreateDbContextAsync())
            {
                Assert.Empty(await context.Trades.ToListAsync());
                Assert.Empty(await context.TradeExecutions.ToListAsync());
                Assert.Empty(await context.TradovateImportedExecutions.ToListAsync());
                Assert.Empty(await context.Instruments.ToListAsync());
            }
            Assert.Equal(ImportWorkflowPhase.PreviewReady, viewModel.Phase);

            dialog.ConfirmationResult = true;
            await viewModel.ConfirmImportCommand.ExecuteAsync(null);
            await calendar.LoadTask;
            Assert.False(calendar.IsMonthEmpty);
            Assert.Equal(1, calendar.DayDetails!.ClosedTradeCount);
            Assert.Equal(5m, Assert.Single(calendar.DaySummaries).Amount);
            Task committedCalendarRead = calendar.LoadTask;

            Assert.Equal(ImportWorkflowPhase.Completed, viewModel.Phase);
            Assert.Equal("Imported", viewModel.ImportResultStatus);
            Assert.Equal(1, viewModel.ImportedTradeCount);
            Assert.Equal(1, viewModel.CreatedInstrumentCount);
            Assert.False(viewModel.HasAnalysis);
            Assert.False(viewModel.HasPreview);
            Assert.True(viewModel.HasImportResult);

            await using (JournalDbContext context =
                         await contextFactory.CreateDbContextAsync())
            {
                Assert.Equal(1, await context.Trades.CountAsync());
                Assert.Equal(2, await context.TradeExecutions.CountAsync());
                decimal[] persistedPrices = (await context.TradeExecutions
                    .OrderBy(execution => execution.Sequence)
                    .Select(execution => execution.Price)
                    .ToListAsync()).ToArray();
                Assert.Equal([20123.125m, 20124.375m], persistedPrices);
                Assert.Equal(2, await context.TradovateImportedExecutions.CountAsync());
                Assert.Equal(1, await context.Instruments.CountAsync());
            }

            await viewModel.SelectCsvCommand.ExecuteAsync(null);
            Assert.False(viewModel.HasImportResult);
            viewModel.SelectedAccount = Assert.Single(viewModel.Accounts);
            await viewModel.BuildPreviewCommand.ExecuteAsync(null);
            await viewModel.ConfirmImportCommand.ExecuteAsync(null);

            Assert.Equal(ImportWorkflowPhase.Completed, viewModel.Phase);
            Assert.Equal("No changes", viewModel.ImportResultStatus);
            Assert.Same(committedCalendarRead, calendar.LoadTask);
            Assert.Equal(0, viewModel.ImportedTradeCount);
            Assert.Equal(1, viewModel.SkippedDuplicateTradeCount);
            Assert.Equal(3, picker.CallCount);
            Assert.True(viewModel.HasPreview);
            Assert.Equal("Duplicate", Assert.Single(viewModel.Trades).Action);
            Assert.False(viewModel.ConfirmImportCommand.CanExecute(null));
            Assert.True(viewModel.HasImportResult);

            picker.Csv = Csv.Replace("M10-7-SELL", "M10-7-OVERLAPPING-SELL", StringComparison.Ordinal);
            await viewModel.SelectCsvCommand.ExecuteAsync(null);
            viewModel.SelectedAccount = Assert.Single(viewModel.Accounts);
            await viewModel.BuildPreviewCommand.ExecuteAsync(null);
            await viewModel.ConfirmImportCommand.ExecuteAsync(null);

            Assert.False(viewModel.HasImportResult);
            Assert.Contains(TradovateImportConflictCodes.DeduplicationConflict,
                viewModel.ImportErrorMessage, StringComparison.Ordinal);
            Assert.Same(committedCalendarRead, calendar.LoadTask);
            Assert.False(viewModel.ConfirmImportCommand.CanExecute(null));
            Assert.True(viewModel.SelectCsvCommand.CanExecute(null));
            await using (JournalDbContext context = await contextFactory.CreateDbContextAsync())
            {
                Assert.Equal(1, await context.Trades.CountAsync());
                Assert.Equal(2, await context.TradeExecutions.CountAsync());
                Assert.Equal(2, await context.TradovateImportedExecutions.CountAsync());
                Assert.Equal(1, await context.Instruments.CountAsync());
            }
        }
        finally
        {
            if (provider is not null)
            {
                await provider.DisposeAsync();
            }

            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = paths.DatabasePath,
                ForeignKeys = true,
            }.ToString());
            SqliteConnection.ClearPool(connection);
            if (Directory.Exists(testRoot))
            {
                Directory.Delete(testRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task VerifiedCostEnrichmentRequiresConfirmationAndNotifiesWithoutCreatingAnotherTrade()
    {
        string root = Path.Combine(Path.GetTempPath(), $"PTJ-cost-confirmation-{Guid.NewGuid():N}");
        var paths = new LocalApplicationPaths(root);
        paths.EnsureDirectoriesExist();
        var services = new ServiceCollection();
        services.AddPersistence(paths);
        var provider = services.BuildServiceProvider();
        try
        {
            await provider.GetRequiredService<JournalDatabaseInitializer>().InitializeAsync();
            var now = new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);
            var account = new TradingAccount("Cost acceptance", TradingAccountType.Personal, "Tradovate", "SIM-COST", "USD", 50000m, now);
            await provider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
            var accounts = provider.GetRequiredService<ITradingAccountReader>();
            var preparation = new TradovateImportPreparationService(accounts);
            var dialog = new FakeDialogService { ConfirmationResult = true };
            var picker = new ReusableCsvFilePicker(Csv);
            var vm = new ImportViewModel(accounts, new TradovateCsvParser(), new TradovateExecutionReconstructor(),
                new TradovateInstrumentResolver(provider.GetRequiredService<PersonalTradingJournal.Application.Instruments.IInstrumentReader>()),
                preparation, new TradovateImportPreviewBuilder(), picker,
                new ImportTradovateTradesUseCase(preparation, provider.GetRequiredService<ITradovateImportStore>(), new AcceptanceTimeProvider(now)),
                dialog, new Infrastructure.Imports.Csv.ImportCsvFormatDetector(), null!, null!, null!, null!, new TradovateCostCsvParser());
            int notifications = 0;
            vm.ImportCommitted += (_, _) => notifications++;
            await vm.EnsureLoadedAsync();
            vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
            await vm.SelectCsvCommand.ExecuteAsync(null);
            vm.SelectedAccount = Assert.Single(vm.Accounts);
            await vm.BuildPreviewCommand.ExecuteAsync(null);
            await vm.ConfirmImportCommand.ExecuteAsync(null);
            Assert.Equal(1, vm.ImportedTradeCount);
            var balances = provider.GetRequiredService<ITradingAccountBalanceReader>();
            Assert.True(Assert.Single(await balances.GetAllWithBalancesAsync()).CurrentBalance!.IsEstimated);

            for (int replay = 0; replay < 2; replay++)
            {
                picker.Csv = Csv;
                await vm.SelectCsvCommand.ExecuteAsync(null);
                vm.SelectedAccount = Assert.Single(vm.Accounts);
                picker.Csv = "_id,Fill ID,Account,Contract,B/S,Quantity,Price,Timestamp,_timestamp,_tradeDate,commission,_active\n" +
                    "M10-7-BUY,M10-7-BUY,SIM-COST,MNQU6,Buy,2,20123.125,09/10/2026 16:30:03,2026-09-10 13:30:03.125Z,2026-09-10,1.00,true\n" +
                    "M10-7-SELL,M10-7-SELL,SIM-COST,MNQU6,Sell,2,20124.375,09/10/2026 16:30:15,2026-09-10 13:30:15.250Z,2026-09-10,1.08,true\n" +
                    "EXTRA-BUY,EXTRA-BUY,SIM-COST,MNQU6,Buy,1,20000,09/09/2026 16:30:03,2026-09-09 13:30:03Z,2026-09-09,0.85,true\n" +
                    "EXTRA-SELL,EXTRA-SELL,SIM-COST,MNQU6,Sell,1,20001,09/09/2026 16:30:15,2026-09-09 13:30:15Z,2026-09-09,0.85,true";
                await vm.SelectFillsCommand.ExecuteAsync(null);
                picker.Csv = "Account,Transaction ID,Timestamp,Date,Delta,Amount,Cash Change Type,Currency,Contract\n" +
                    "SIM-COST,C1,09/10/2026 16:30:03,2026-09-10,-1.00,99.00,Commission,USD,MNQU6\n" +
                    "SIM-COST,C2,09/10/2026 16:30:15,2026-09-10,-1.08,97.92,Commission,USD,MNQU6\n" +
                    "SIM-COST,P1,09/10/2026 16:30:15,2026-09-10,5.00,102.92,Trade Paired,USD,MNQU6\n" +
                    "SIM-COST,A1,09/10/2026 16:35:00,2026-09-10,-7.50,95.42,Manual Adjustment,USD,";
                await vm.SelectCashHistoryCommand.ExecuteAsync(null);
                await vm.BuildPreviewCommand.ExecuteAsync(null);
                Assert.Equal(replay == 0 ? ImportWorkflowPhase.PreviewReady : ImportWorkflowPhase.Completed, vm.Phase);
                Assert.Equal(replay == 0 ? "Enrich" : "Duplicate", Assert.Single(vm.Trades).Action);
                Assert.Equal(replay == 0, vm.ConfirmImportCommand.CanExecute(null));
                var trade = Assert.Single(vm.Trades);
                Assert.Equal("Gross 5.00 USD · Costs 2.08 · Net 2.92 USD", trade.Economics);
                Assert.Contains("Commission 1.00 USD", trade.Detail);
                Assert.Contains("Commission 1.08 USD", trade.Detail);
                Assert.DoesNotContain(vm.Diagnostics, d => d.Code == "COSTS_UNAVAILABLE");
                Assert.Contains("Gross 5.00", vm.VerifiedCostSummary);
                Assert.Contains("Costs 2.08", vm.VerifiedCostSummary);
                Assert.Contains("1 closed trade · Net 2.92 USD", vm.VerifiedCostSummary);
                Assert.Contains("Excluded 2 fills and 1.70 USD", vm.VerifiedCostSummary);
                Assert.Contains("2026-09-09 · 2 fills excluded · 1.70 USD commission", vm.VerificationDetails);
                Assert.Contains("Manual adjustments (1) · -7.50 USD", vm.VerificationDetails);
                Assert.Contains("Cash movement -4.58 USD", vm.VerificationDetails);
                if (replay == 0)
                {
                    Assert.Contains("Enrich 1 (2.08 USD)", vm.ReviewSummary);
                    dialog.ConfirmationResult = false;
                    await vm.ConfirmImportCommand.ExecuteAsync(null);
                    var confirmation = dialog.ConfirmationRequest!;
                    Assert.Equal("0", Assert.Single(confirmation.Fields, f => f.Label == "New trades").Value);
                    Assert.Equal("1 existing trade · 2.08 USD", Assert.Single(confirmation.Fields, f => f.Label == "Cost updates").Value);
                    Assert.Contains("Excluded 2 fills and 1.70 USD", confirmation.Message);
                    Assert.DoesNotContain("2.92 USD", confirmation.Message);
                    Assert.DoesNotContain("Cash movement", confirmation.Message);
                }
                Assert.Equal(replay == 0 ? 1 : 2, notifications);
                dialog.ConfirmationResult = true;
                await vm.ConfirmImportCommand.ExecuteAsync(null);
                Assert.Equal(0, vm.ImportedTradeCount);
                Assert.Equal(replay == 0 ? "Imported" : "No changes", vm.ImportResultStatus);
                if (replay == 1)
                {
                    Assert.True(vm.CancelOperationCommand.CanExecute(null));
                    vm.CancelOperationCommand.Execute(null);
                    Assert.Equal(ImportWorkflowPhase.Idle, vm.Phase);
                    Assert.Null(vm.SelectedFileName);
                    Assert.Null(vm.VerifiedCostSummary);
                    Assert.Null(vm.VerificationDetails);
                    Assert.Null(vm.ReviewSummary);
                    Assert.False(vm.HasImportResult);
                    Assert.Empty(vm.Trades);
                    Assert.True(vm.SelectCsvCommand.CanExecute(null));
                }
                Assert.Equal(2, notifications); // enrichment emits the normal refresh event; replay does not
                var balance = Assert.Single(await balances.GetAllWithBalancesAsync()).CurrentBalance!;
                Assert.Equal(50002.92m, balance.Value);
                Assert.False(balance.IsEstimated);
            }
        }
        finally
        {
            await provider.DisposeAsync();
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paths.DatabasePath, ForeignKeys = true }.ToString());
            SqliteConnection.ClearPool(connection);
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class ReusableCsvFilePicker(string csv) : ITradovateCsvFilePicker
    {
        public int CallCount { get; private set; }

        public string Csv { get; set; } = csv;

        public TradovateCsvFileSelection Pick()
        {
            CallCount++;
            return new TradovateCsvFileSelection(
                "acceptance.csv",
                new MemoryStream(Encoding.UTF8.GetBytes(Csv), writable: false));
        }
    }

    private sealed class AcceptanceTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
