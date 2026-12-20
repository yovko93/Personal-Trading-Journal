using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Topstep;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Desktop.Imports;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Import;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Infrastructure.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Initialization;
using PersonalTradingJournal.Infrastructure.Persistence.Records;
using PersonalTradingJournal.Infrastructure.Storage;

namespace PersonalTradingJournal.Desktop.Tests.Import;

public sealed class TopstepDesktopRoutingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TopstepAccountSurvivesBothInputOrdersAndBuildsPreviewWithoutReselection(bool accountFirst)
    {
        await using var f = await Fixture.Create();
        var selected = f.Vm.Accounts.Single(a => a.ProviderName == "Topstep");
        if (accountFirst) f.Vm.SelectedAccount = selected;
        f.Vm.SelectedSource = f.Vm.Sources.Single(s => s.Name == "TopstepX");
        if (!accountFirst) f.Vm.SelectedAccount = selected;
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal(selected.Id, f.Vm.SelectedAccount?.Id);
        await f.Vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Equal(ImportWorkflowPhase.PreviewReady, f.Vm.Phase);
        Assert.True(f.Vm.ConfirmImportCommand.CanExecute(null));
        await f.AssertTradeCount(0);
    }

    [Theory]
    [InlineData("TopstepX", true)]
    [InlineData("Tradovate", true)]
    [InlineData("TopstepX", false)]
    [InlineData("Tradovate", false)]
    public async Task OverLimitSelectionCannotConfirmAndSelectingValidFileRecovers(string source, bool bytes)
    {
        await using var f = await Fixture.Create();
        f.Vm.SelectedSource = f.Vm.Sources.Single(s => s.Name == source);
        string valid = source == "TopstepX" ? Csv : TradovateCsv;
        f.Picker.Csv = valid + "\n" + (bytes ? new string(' ', CsvImportLimits.SourceBytes + 1) : new string(',', 100_000));
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.False(f.Vm.BuildPreviewCommand.CanExecute(null));
        Assert.True(f.Vm.SelectCsvCommand.CanExecute(null));
        Assert.True(f.Vm.WorkflowErrorMessage?.Contains(CsvImportLimitException.DiagnosticCode) == true ||
            f.Vm.Diagnostics.Any(d => d.Code == CsvImportLimitException.DiagnosticCode));
        await f.AssertTradeCount(0);
        f.Picker.Csv = valid;
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        f.Vm.SelectedAccount = f.Vm.Accounts.Single(a => a.ProviderName == (source == "TopstepX" ? "Topstep" : "Tradovate"));
        await f.Vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.True(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.Null(f.Vm.WorkflowErrorMessage);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task ReopenedTopstepSourceIsLimitedAtPreviewAndConfirmationWithoutPartialWrites(bool confirming, bool bytes)
    {
        await using var f = await Fixture.Create();
        await f.Preview();
        f.Picker.Csv = Csv + "\n" + (bytes ? new string(' ', CsvImportLimits.SourceBytes + 1) : new string(',', 100_000));
        if (confirming) await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        else await f.Vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Equal(ImportWorkflowPhase.Blocked, f.Vm.Phase);
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.True(f.Vm.ImportErrorMessage?.Contains(CsvImportLimitException.DiagnosticCode) == true ||
            f.Vm.WorkflowErrorMessage?.Contains(CsvImportLimitException.DiagnosticCode) == true ||
            f.Vm.Diagnostics.Any(d => d.Code == CsvImportLimitException.DiagnosticCode));
        await f.AssertTradeCount(0);
        await using (var db = await f.Factory.CreateDbContextAsync()) Assert.False(await db.Instruments.AnyAsync());
        f.Picker.Csv = Csv;
        await f.Preview();
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal("Imported", f.Vm.ImportResultStatus);
        await f.AssertTradeCount(1);
    }

    [Fact]
    public async Task SourceSelectionIsExplicitAndRequiredBeforePickerCanOpen()
    {
        await using var f = await Fixture.Create();
        Assert.Equal(new[] { "Tradovate", "TopstepX" }, f.Vm.Sources.Select(s => s.Name));
        Assert.Null(f.Vm.SelectedSource);
        Assert.False(f.Vm.SelectCsvCommand.CanExecute(null));
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal(0, f.Picker.PickCount);
        f.Vm.SelectedSource = f.Vm.Sources[1];
        Assert.True(f.Vm.SelectCsvCommand.CanExecute(null));
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal(1, f.Picker.PickCount);
    }

    [Theory]
    [InlineData("Tradovate")]
    [InlineData("TopstepX")]
    public async Task WrongSourceSchemaBlocksOnceWithoutInvokingEitherProviderPipeline(string source)
    {
        await using var f = await Fixture.Create();
        f.Vm.SelectedSource = f.Vm.Sources.Single(s => s.Name == source);
        f.Picker.Csv = source == "Tradovate" ? Csv : TradovateCsv;
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.StartsWith("CSV_SOURCE_MISMATCH:", f.Vm.WorkflowErrorMessage);
        Assert.Null(f.Vm.AnalysisSummary);
        Assert.Empty(f.Vm.Diagnostics);
        Assert.Empty(f.Vm.Instruments);
        Assert.Null(f.Vm.TopstepPreview);
        Assert.False(f.Vm.BuildPreviewCommand.CanExecute(null));
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        await f.AssertTradeCount(0);
        f.Picker.Csv = source == "Tradovate" ? TradovateCsv : Csv;
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Null(f.Vm.WorkflowErrorMessage);
        Assert.Equal(1, f.Vm.AnalysisSummary!.ValidRecordCount);
    }

    [Theory]
    [InlineData("preview")]
    [InlineData("blocked")]
    [InlineData("completed")]
    public async Task SourceSwitchClearsAllPriorPresentationAndCannotReuseConfirmation(string state)
    {
        await using var f = await Fixture.Create();
        await f.Preview();
        if (state == "blocked") f.Picker.Csv += "\n";
        if (state != "preview") await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        f.Vm.SelectedSource = f.Vm.Sources.Single(s => s.Name == "Tradovate");
        Assert.Equal(ImportWorkflowPhase.Idle, f.Vm.Phase);
        if (state == "completed") Assert.Null(f.Vm.SelectedAccount);
        else Assert.Equal("Topstep", f.Vm.SelectedAccount?.ProviderName);
        Assert.Null(f.Vm.SelectedFileName);
        Assert.Null(f.Vm.AnalysisSummary);
        Assert.False(f.Vm.HasPreview);
        Assert.False(f.Vm.HasImportResult);
        Assert.Null(f.Vm.ImportErrorMessage);
        Assert.Null(f.Vm.WorkflowErrorMessage);
        Assert.Empty(f.Vm.Diagnostics);
        Assert.Empty(f.Vm.Instruments);
        Assert.Empty(f.Vm.TopstepCandidates);
        Assert.Empty(f.Vm.Trades);
        Assert.False(f.Vm.BuildPreviewCommand.CanExecute(null));
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        f.Vm.SelectedSource = f.Vm.Sources.Single(s => s.Name == "TopstepX");
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
    }

    public const string Csv = "Id,ContractName,EnteredAt,ExitedAt,EntryPrice,ExitPrice,Fees,PnL,Size,Type,TradeDay,TradeDuration,Commissions\n" +
        "SYNTHETIC-1,MNQZ6,07/10/2026 17:00:00 +03:00,07/10/2026 17:00:02 +03:00,20000.125,20001.375,1.44,5,2,Long,07/10/2026 00:00:00 -05:00,00:00:01.1234567,1.00";
    public const string TradovateCsv = "symbol,_priceFormat,_priceFormatType,_tickSize,buyFillId,sellFillId,qty,buyPrice,sellPrice,pnl,boughtTimestamp,soldTimestamp,duration\n" +
        "MNQU6,2,0,0.25,SYN-BUY,SYN-SELL,2,20123.125,20124.375,$5.00,09/10/2026 16:30:03,09/10/2026 16:30:15,12sec";

    [Fact]
    public async Task DiagnosticVisibilityTracksPreviewAccountSourceFileAndCompletion()
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        Assert.False(vm.HasDiagnostics);

        await f.Preview(); // Missing MNQ produces a real proposal warning.
        Assert.Contains(vm.Diagnostics, d => d.Code == TopstepReferenceDiagnosticCodes.InstrumentCreationProposed);
        Assert.True(vm.HasDiagnostics);

        vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Tradovate");
        Assert.Empty(vm.Diagnostics);
        Assert.False(vm.HasDiagnostics);
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Null(vm.SelectedAccount);
        Assert.Contains("TopstepX requires", vm.AccountErrorMessage);
        Assert.False(vm.BuildPreviewCommand.CanExecute(null));
        Assert.False(vm.HasDiagnostics);

        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        Assert.Empty(vm.Diagnostics);
        Assert.False(vm.HasDiagnostics);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "TopstepX");
        await using (var db = await f.Factory.CreateDbContextAsync())
        {
            db.Instruments.Add(Instrument());
            await db.SaveChangesAsync();
        }

        await f.Preview(); // Existing verified MNQ has no warning or error.
        Assert.Equal(ImportWorkflowPhase.PreviewReady, vm.Phase);
        Assert.Empty(vm.Diagnostics);
        Assert.False(vm.HasDiagnostics);

        f.Picker.Csv = "Unknown,Mixed\n1,2";
        await vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal(ImportWorkflowPhase.Blocked, vm.Phase);
        Assert.Empty(vm.Diagnostics);
        Assert.False(vm.HasDiagnostics);
        Assert.StartsWith("CSV_FORMAT_UNSUPPORTED:", vm.WorkflowErrorMessage);

        f.Picker.Csv = Csv;
        await f.Preview();
        Assert.False(vm.HasDiagnostics);
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal("Imported", vm.ImportResultStatus);
        Assert.Empty(vm.Diagnostics);
        Assert.False(vm.HasDiagnostics);
    }

    [Fact]
    public async Task TopstepRefreshFailureAfterCommitDoesNotOfferRetry()
    {
        await using var f = await Fixture.Create();
        await f.Preview();
        f.Dialog.ConfirmationResult = true;
        f.Vm.TopstepImportCommitted += (_, _) => throw new InvalidOperationException();
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        await f.AssertTradeCount(1);
        Assert.Equal(ImportWorkflowPhase.Completed, f.Vm.Phase);
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.Contains("refresh", f.Vm.ImportSuccessMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ActualDesktopCommandsRouteReviewCancelImportReplayAndSwitchToTradovate()
    {
        await using var f = await Fixture.Create();
        await f.Preview();
        var vm = f.Vm;
        bool? notifiedSelectCsvAvailable = null;
        vm.SelectCsvCommand.CanExecuteChanged += (_, _) => notifiedSelectCsvAvailable = vm.SelectCsvCommand.CanExecute(null);
        Assert.Equal(ImportCsvFormat.Topstep, vm.SourceFormat);
        Assert.Equal(1, vm.AnalysisSummary!.ValidRecordCount);
        Assert.DoesNotContain(vm.Diagnostics, d => d.Code == "MISSING_HEADER");
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
        Assert.DoesNotContain(vm.Diagnostics, d => d.Stage == "Reconstruction");
        TopstepCandidatePresentation row = Assert.Single(vm.TopstepCandidates);
        Assert.Equal(20000.125m, row.Candidate.EntryPrice);
        Assert.Equal("Entry: 20000.13 · Exit: 20001.38", row.Prices);
        Assert.Contains("Prices 20000.13 → 20001.38", row.Detail);
        Assert.Equal("Reported Gross: 5.00 · Fees: 1.44 · Commissions: 1.00 · Verified Net: 2.56 USD", row.Economics);
        Assert.Equal("Gross 5.00 USD · Fees 1.44 USD · Commissions 1.00 USD · Net 2.56 USD", vm.TopstepTotals);
        Assert.Equal(2.56m, row.Candidate.CalculatedNet);
        Assert.Contains("UTC 14:00:00 – 14:00:02", row.Detail);
        Assert.Contains("New York 10:00:00 – 10:00:02", row.Detail);
        Assert.DoesNotContain("2026-", row.Detail);
        Assert.DoesNotContain(".0000000", row.Detail);
        await f.AssertTradeCount(0);

        f.Dialog.ConfirmationResult = false;
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        await f.AssertTradeCount(0);
        Assert.True(vm.HasPreview);
        Assert.Contains("Point value 2", f.Dialog.ConfirmationRequest!.Message);
        Assert.Contains("Tick 0.25 / value 0.5", f.Dialog.ConfirmationRequest.Message);
        Assert.Contains("USD", f.Dialog.ConfirmationRequest.Message);
        f.Dialog.ConfirmationResult = true;
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal("Imported", vm.ImportResultStatus);
        Assert.True(notifiedSelectCsvAvailable); // The actual bound button must be re-enabled, not just its queried predicate.
        Assert.Equal(1, vm.ImportedTradeCount);
        Assert.False(vm.HasPreview);

        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        await f.AssertTradeCount(1);
        var firstConfirmation = f.Dialog.ConfirmationRequest;
        await f.Preview();
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        Assert.Same(firstConfirmation, f.Dialog.ConfirmationRequest);
        Assert.Equal("Duplicate", Assert.Single(vm.TopstepCandidates).Action);
        Assert.Equal("NoChanges", vm.ImportResultStatus);
        Assert.Equal(1, vm.SkippedDuplicateTradeCount);
        await f.AssertTradeCount(1);

        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        f.Picker.Csv = TradovateCsv;
        await vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal(ImportCsvFormat.Tradovate, vm.SourceFormat);
        Assert.Null(vm.SelectedAccount); // Completed imports deliberately clear selection.
        Assert.Null(vm.ImportResultStatus);

        Assert.Null(vm.TopstepPreview);
        vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Tradovate");
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Equal(ImportWorkflowPhase.PreviewReady, vm.Phase);
        Assert.Single(vm.Trades);
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("account")]
    [InlineData("instrument")]
    [InlineData("source")]
    public async Task ChangesAfterConfirmationBlockAndRequireFreshPreview(string change)
    {
        await using var f = await Fixture.Create();
        await f.Preview();
        bool? notifiedBuildAvailable = null;
        f.Vm.BuildPreviewCommand.CanExecuteChanged += (_, _) => notifiedBuildAvailable = f.Vm.BuildPreviewCommand.CanExecute(null);

        if (change == "source") f.Picker.Csv += "\n";
        else
        {
            await using var db = await f.Factory.CreateDbContextAsync();
            if (change == "account") (await db.TradingAccounts.SingleAsync(a => a.ProviderName == "Topstep")).Name = "Changed";
            else db.Instruments.Add(Instrument()); // The previously approved absence/proposal is stale.
            await db.SaveChangesAsync();
        }
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Contains(change == "source" ? "SOURCE_CHANGED" : "REFERENCE_DATA_CHANGED", f.Vm.ImportErrorMessage);
        Assert.Contains("Rebuild", f.Vm.ImportErrorMessage);
        Assert.True(f.Vm.HasPreview);

        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.True(f.Vm.BuildPreviewCommand.CanExecute(null));
        Assert.True(notifiedBuildAvailable); // WPF must receive recovery-command availability after the guard is released.
        await f.AssertTradeCount(0);
        await f.Vm.BuildPreviewCommand.ExecuteAsync(null);
        if (change == "account")
        {
            Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
            Assert.Equal("Changed", f.Vm.SelectedAccount!.Name);
            await f.Vm.BuildPreviewCommand.ExecuteAsync(null);
        }

        Assert.True(f.Vm.ConfirmImportCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("provider")]
    [InlineData("ambiguous")]
    [InlineData("pricing")]
    public async Task InvalidReferenceBlocksWithoutWritesAndAccountChangeResetsReview(string kind)
    {
        await using var f = await Fixture.Create();
        await f.Preview();

        if (kind == "provider") f.Vm.SelectedAccount = f.Vm.Accounts.Single(a => a.ProviderName == "Tradovate");
        else
        {
            await using var db = await f.Factory.CreateDbContextAsync();
            var instrument = Instrument();
            if (kind == "pricing") instrument.TickValue = 1m;
            db.Instruments.Add(instrument);
            if (kind == "ambiguous") db.Instruments.Add(Instrument());
            await db.SaveChangesAsync();
        }
        if (kind == "provider") { Assert.Null(f.Vm.TopstepPreview); Assert.Empty(f.Vm.Diagnostics); }
        await f.Vm.BuildPreviewCommand.ExecuteAsync(null);
        if (kind == "provider")
        {
            Assert.Null(f.Vm.SelectedAccount);
            Assert.Contains("TopstepX requires", f.Vm.AccountErrorMessage);
            Assert.False(f.Vm.BuildPreviewCommand.CanExecute(null));
        }
        else Assert.Equal(TopstepPreviewState.Blocked, f.Vm.TopstepPreview!.State);

        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        await f.AssertTradeCount(0);
    }

    [Fact]
    public async Task UnknownHeaderGivesOneFormatMessageAndNextSelectionRecovers()
    {
        await using var f = await Fixture.Create();
        await f.Preview();

        f.Picker.Csv = "Unknown,Mixed\n1,2";
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal(ImportCsvFormat.Unknown, f.Vm.SourceFormat);
        Assert.StartsWith("CSV_FORMAT_UNSUPPORTED:", f.Vm.WorkflowErrorMessage);
        Assert.Empty(f.Vm.Diagnostics);

        Assert.Equal("Topstep", f.Vm.SelectedAccount?.ProviderName);
        Assert.False(f.Vm.BuildPreviewCommand.CanExecute(null));
        f.Picker.Csv = Csv;
        await f.Preview();
        Assert.Null(f.Vm.WorkflowErrorMessage);
        Assert.Equal(TopstepPreviewState.ReadyForConfirmation, f.Vm.TopstepPreview!.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentClicksAreRejectedAndCancelOrFailureRetainsUsablePreview(bool cancel)
    {
        var gate = new GatedStore();
        await using var f = await Fixture.Create(gate);
        await f.Preview();

        Assert.True(f.Vm.ConfirmImportCommand.CanExecute(null));
        Task first = f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.False(f.Vm.SelectCsvCommand.CanExecute(null));
        // WPF does not invoke a disabled command. Do not bypass CanExecute: AsyncRelayCommand
        // intentionally cancels its old token when ExecuteAsync is forcibly invoked again.
        if (f.Vm.ConfirmImportCommand.CanExecute(null)) await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(1, gate.Count);
        Assert.True(f.Vm.CancelOperationCommand.CanExecute(null));
        if (cancel) f.Vm.CancelOperationCommand.Execute(null);
        else gate.Release.SetException(new IOException("Sensitive source content must not reach UI"));
        await first.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.True(f.Vm.HasPreview);
        Assert.True(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.True(f.Vm.SelectCsvCommand.CanExecute(null));
        Assert.DoesNotContain("Sensitive", f.Vm.ImportErrorMessage);
        await f.AssertTradeCount(0);
    }

    [Fact]
    public void IsolationSwitchRequiresAbsoluteSeparateRoot()
    {
        Assert.Throws<ArgumentException>(() => DesktopApplicationPaths.FromArguments(["--isolated-data-root", "relative"]));
        Assert.Throws<ArgumentException>(() => DesktopApplicationPaths.FromArguments(["--isolated-data-root", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)]));
        Assert.StartsWith(Path.GetTempPath(), DesktopApplicationPaths.FromArguments(["--isolated-data-root", Path.Combine(Path.GetTempPath(), "ptj-acceptance")]).DatabasePath);
    }

    [Fact]
    public async Task ReplacedFileHeaderBeforePreviewRequiresReselectionWithoutWrongProviderDiagnostics()
    {
        await using var f = await Fixture.Create();
        await f.Preview();

        f.Picker.Csv = TradovateCsv;
        await f.Vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.StartsWith("CSV_FORMAT_CHANGED:", f.Vm.WorkflowErrorMessage);
        Assert.Null(f.Vm.TopstepPreview);

        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.DoesNotContain(f.Vm.Diagnostics, d => d.Code == "MISSING_HEADER");
        await f.AssertTradeCount(0);
    }

    private static InstrumentRecord Instrument() => new() { Id = Guid.NewGuid(), Symbol = "MNQ", DisplayName = "Micro E-mini Nasdaq-100", AssetClass = AssetClass.Futures,
        Exchange = "CME", Currency = "USD", TickSize = .25m, TickValue = .5m, IsActive = true, CreatedAtUtc = DateTimeOffset.UnixEpoch, UpdatedAtUtc = DateTimeOffset.UnixEpoch };

    [Fact]
    public async Task FailedHistoryRefreshAfterCommitDoesNotExposeDetailsOrReportAFailedImport()
    {
        await using var f = await Fixture.Create(history: new FailingHistory());
        await f.Vm.History.ToggleCommand.ExecuteAsync(null);
        await f.Preview();
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        await f.AssertTradeCount(1);
        Assert.Equal(ImportWorkflowPhase.Completed, f.Vm.Phase);
        Assert.Null(f.Vm.ImportErrorMessage);
        Assert.Null(f.Vm.History.Page);
        Assert.Contains("Could not load", f.Vm.History.Message);
        Assert.DoesNotContain("private", f.Vm.History.Message);
    }

    private sealed class FailingHistory : IImportHistory
    {
        public Task<ImportBatchPage> ReadAsync(int offset, int limit, CancellationToken token) =>
            throw new IOException("private account or path");
        public Task<IReadOnlyList<ImportTradeLink>> ReadTradesAsync(Guid batchId, int offset, int limit, CancellationToken token) =>
            throw new NotSupportedException();
        public Task ForgetAsync(Guid batchId, CancellationToken token) => throw new NotSupportedException();
    }

    [Fact]
    public async Task CancelClearsTheSelectedFileOrReviewAndAllowsStartingAgain()
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        var source = vm.Sources.Single(s => s.Name == "TopstepX");
        vm.SelectedSource = source;
        bool? enabled = null;
        vm.CancelOperationCommand.CanExecuteChanged += (_, _) => enabled = vm.CancelOperationCommand.CanExecute(null);
        Assert.False(vm.CancelOperationCommand.CanExecute(null));

        await vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.True(enabled);
        vm.CancelOperationCommand.Execute(null);
        Assert.False(enabled);
        Assert.Null(vm.SelectedFileName);
        Assert.False(vm.HasAnalysis);

        await f.Preview();
        vm.ReviewSearch = "MNQ";
        vm.ReviewStatus = "New";
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
        Assert.True(vm.CancelOperationCommand.CanExecute(null));
        vm.CancelOperationCommand.Execute(null);
        Assert.False(enabled);
        Assert.Same(source, vm.SelectedSource);
        Assert.Null(vm.SelectedAccount);
        Assert.Null(vm.ReviewSummary);
        Assert.Equal("", vm.ReviewSearch);
        Assert.Equal("All", vm.ReviewStatus);
        Assert.Empty(vm.TopstepCandidates);
        Assert.False(vm.HasPreview);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        await f.AssertTradeCount(0);

        await f.Preview();
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task ImportHistoryShowsFivePerPageAndTotalsAcrossPagesAndAfterForgetting()
    {
        await using var f = await Fixture.Create();
        for (int i = 1; i <= 11; i++)
        {
            f.Picker.Csv = Csv.Replace("SYNTHETIC-1", $"HISTORY-{i}");
            await f.Preview();
            await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        }
        var history = f.Vm.History;
        await history.ToggleCommand.ExecuteAsync(null);
        var first = history.Page!;
        Assert.Equal("1–5 of 11 imports", first.Range);
        Assert.Equal(5, first.Rows.Count);
        Assert.False(first.HasPrevious);
        Assert.True(first.More);
        await history.NextCommand.ExecuteAsync(null);
        var second = history.Page!;
        Assert.Equal("6–10 of 11 imports", second.Range);
        Assert.Equal(5, second.Rows.Count);
        Assert.True(second.More);
        await history.NextCommand.ExecuteAsync(null);
        var last = history.Page!;
        Assert.Equal("11 of 11 imports", last.Range);
        Assert.False(last.More);
        var entry = Assert.Single(last.Rows);
        Assert.Equal(11, first.Rows.Concat(second.Rows).Append(entry).Select(r => r.Batch!.Id).Distinct().Count());

        await history.ShowCommand.ExecuteAsync(entry);
        Assert.Equal("1 trade", history.Page!.Range);
        await history.BackCommand.ExecuteAsync(null);
        Assert.Equal(last.Range, history.Page!.Range);
        await history.ShowCommand.ExecuteAsync(history.Page.Rows.Single());
        await history.ForgetCommand.ExecuteAsync(null);
        Assert.Equal("1–5 of 10 imports", history.Page!.Range);
        await history.NextCommand.ExecuteAsync(null);
        Assert.Equal("6–10 of 10 imports", history.Page!.Range);
        Assert.False(history.Page.More);
        await history.PreviousCommand.ExecuteAsync(null);
        Assert.Equal("1–5 of 10 imports", history.Page!.Range);
        await f.AssertTradeCount(11);
    }

    [Fact]
    public async Task HistorySurvivesNavigationAndForgettingDoesNotUndoOrEnableReplay()
    {
        await using var f = await Fixture.Create();
        var history = f.Vm.History;
        await history.ToggleCommand.ExecuteAsync(null);
        await f.Preview();
        Assert.Empty(history.Page!.Rows);
        f.Dialog.ConfirmationResult = false;
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Empty(history.Page.Rows);
        f.Dialog.ConfirmationResult = true;
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        var saved = Assert.Single(history.Page.Rows);
        var id = await f.SingleTradeIdAsync();
        Assert.Contains("TopstepX", saved.Label);
        Assert.Contains("UTC", saved.Label);
        Assert.DoesNotContain("synthetic.csv", saved.Label + saved.Details);

        f.Vm.Deactivate();
        Assert.False(history.Visible);
        Assert.Null(history.Page);
        await f.Vm.ActivateAsync();
        await history.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(saved, Assert.Single(history.Page!.Rows));
        await history.ShowCommand.ExecuteAsync(saved);
        var trade = Assert.Single(history.Page!.Rows);
        Assert.Equal(id, trade.TradeId);
        Assert.Contains(saved.Batch!.SourceSha256, history.Page.Fingerprints);
        Guid opened = default;
        f.Vm.OpenSavedTradeAsync = selected => { opened = selected; return Task.CompletedTask; };
        await history.ShowCommand.ExecuteAsync(trade);
        Assert.Equal(id, opened);
        f.Dialog.ConfirmationResult = false;
        await history.ForgetCommand.ExecuteAsync(null);
        Assert.Equal(saved.Batch, history.Page.Batch);
        f.Dialog.ConfirmationResult = true;
        await history.ForgetCommand.ExecuteAsync(null);
        Assert.Empty(history.Page!.Rows);
        await f.AssertTradeCount(1);
        await f.Preview();
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.Empty(history.Page.Rows);
    }

    [Fact]
    public async Task CompiledImportViewLoadsRealResourcesAndMaterializesTopstepReviewControls()
    {
        const string hostVariable = "PTJ_IMPORT_RESOURCE_TEST_HOST";
        if (Environment.GetEnvironmentVariable(hostVariable) != "1")
        {
            // Application is process-wide even after Shutdown. Keep this resource
            // test independent of every later native window/Popup test's order.
            await IsolatedTestProcess.RunSuiteAsync(typeof(TopstepDesktopRoutingTests), "import-resources",
                hostVariable, TimeSpan.FromMinutes(2), caseHangTimeout: TimeSpan.FromSeconds(30),
                testCaseFilter: $"FullyQualifiedName={typeof(TopstepDesktopRoutingTests).FullName}.{nameof(CompiledImportViewLoadsRealResourcesAndMaterializesTopstepReviewControls)}");
            return;
        }
        await using var f = await Fixture.Create();
        await f.Preview();
        await f.Vm.History.ToggleCommand.ExecuteAsync(null);
        await using var saved = await Fixture.Create();
        await saved.Preview();
        await saved.Vm.ConfirmImportCommand.ExecuteAsync(null);
        await saved.Vm.History.ToggleCommand.ExecuteAsync(null);
        await saved.Preview();
        Assert.Equal("Duplicate", Assert.Single(saved.Vm.TopstepCandidates).Action);
        await CalendarStaTest.RunAsync(() =>
        {
            System.Windows.Application? application = null;
            try
            {
                // Never instantiate Desktop.App: its production constructor opens application storage.
                application = new System.Windows.Application();
                foreach (string file in new[] { "Themes/DarkTheme", "Typography", "Spacing", "Icons", "Controls" })
                    application.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
                    {
                        Source = new Uri($"/PersonalTradingJournal.Desktop;component/Resources/{file}.xaml", UriKind.Relative),
                    });
                var view = new PersonalTradingJournal.Desktop.Views.Import.ImportView { DataContext = f.Vm };
                view.Measure(new System.Windows.Size(1280, 900));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 900));
                view.UpdateLayout();
                var checkboxes = Descendants(view).OfType<System.Windows.Controls.CheckBox>().ToArray();
                Assert.Empty(checkboxes);
                var panel = Assert.IsType<System.Windows.Controls.Border>(view.FindName("ImportHistoryPanel"));
                Assert.Equal(System.Windows.Visibility.Visible, panel.Visibility);
                Assert.Contains(Descendants(panel).OfType<System.Windows.Controls.TextBlock>(), text => text.Text == "0 imports");
                var sourceSelector = Assert.Single(Descendants(view).OfType<System.Windows.Controls.ComboBox>(),
                    combo => System.Windows.Automation.AutomationProperties.GetName(combo) == "Import source");
                Assert.Equal(new[] { "Tradovate", "TopstepX" },
                    sourceSelector.Items.Cast<ImportSourceOption>().Select(s => s.Name));
                Assert.Contains(Descendants(view).OfType<System.Windows.Controls.TextBlock>(), text => text.Text.Contains("Net 2.56 USD"));
                var diagnosticsSection = Assert.IsType<System.Windows.Controls.Border>(view.FindName("DiagnosticsSection"));
                Assert.True(f.Vm.HasDiagnostics);
                Assert.Equal(System.Windows.Visibility.Visible, diagnosticsSection.Visibility);
                f.Vm.SelectedSource = f.Vm.Sources.Single(s => s.Name == "Tradovate");
                view.UpdateLayout();
                Assert.False(f.Vm.HasDiagnostics);
                Assert.Equal(System.Windows.Visibility.Collapsed, diagnosticsSection.Visibility);

                view.DataContext = saved.Vm;
                view.Measure(new System.Windows.Size(1280, 900));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 900));
                view.UpdateLayout();
                var details = Assert.Single(Descendants(panel).OfType<System.Windows.Controls.Button>(),
                    b => Equals("Details", b.Content));
                Assert.True(details.IsEnabled);
                Assert.Same(saved.Vm.History.ShowCommand, details.Command);
                Assert.Same(Assert.Single(saved.Vm.History.Page!.Rows), details.CommandParameter);
                Assert.Contains(Descendants(panel).OfType<System.Windows.Controls.TextBlock>(), text => text.Text == "1 import");
                var cancel = Assert.Single(Descendants(view).OfType<System.Windows.Controls.Button>(),
                    b => Equals("Cancel operation", b.Content));
                Assert.False(saved.Vm.ConfirmImportCommand.CanExecute(null));
                Assert.True(cancel.IsEnabled);
                cancel.Command.Execute(null);
                view.UpdateLayout();
                Assert.False(cancel.IsEnabled);
                Assert.False(saved.Vm.HasPreview);
                Assert.False(saved.Vm.HasImportResult);
                Assert.Empty(saved.Vm.TopstepCandidates);
                Assert.Single(saved.Vm.History.Page.Rows);
            }
            finally { application?.Shutdown(); }
        });

        static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject root)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
    }

    [Theory]
    [InlineData("TopstepX")]
    [InlineData("Tradovate")]
    public async Task DeletedDestinationBeforePreviewRefreshesAccountsAndKeepsTheFile(string source)
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        vm.SelectedSource = vm.Sources.Single(s => s.Name == source);
        if (source == "Tradovate") f.Picker.Csv = TradovateCsv;
        await vm.SelectCsvCommand.ExecuteAsync(null);
        var removed = vm.Accounts.Single(a => a.ProviderName == "Topstep");
        vm.SelectedAccount = removed;
        await using (var db = await f.Factory.CreateDbContextAsync())
            await db.TradingAccounts.Where(a => a.Id == removed.Id).ExecuteDeleteAsync();

        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Null(vm.SelectedAccount);
        Assert.DoesNotContain(vm.Accounts, a => a.Id == removed.Id);
        Assert.Equal("synthetic.csv", vm.SelectedFileName);
        Assert.False(vm.HasPreview);
        Assert.False(vm.BuildPreviewCommand.CanExecute(null));
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        Assert.Contains("no longer exists", vm.AccountErrorMessage);
        Assert.DoesNotContain(vm.Diagnostics, d => d.Message.Contains(removed.Id.ToString()));
        await f.AssertTradeCount(0);
    }

    [Fact]
    public async Task TopstepAccountChangedBeforePreviewCannotBeConfirmedWithStalePickerDetails()
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "TopstepX");
        vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Topstep");
        await vm.SelectCsvCommand.ExecuteAsync(null);
        await using (var db = await f.Factory.CreateDbContextAsync())
        {
            var account = await db.TradingAccounts.SingleAsync(a => a.ProviderName == "Topstep");
            account.Name = "Revised destination";
            account.ExternalAccountId = "NEW";
            account.IsActive = false;
            await db.SaveChangesAsync();
        }
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        Assert.False(vm.HasPreview);
        Assert.Equal("Revised destination", vm.SelectedAccount!.Name);
        Assert.False(vm.SelectedAccount.IsActive);
        Assert.Contains("Account details changed", vm.WorkflowErrorMessage);
        await f.AssertTradeCount(0);

        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
        Assert.Contains("Revised destination", vm.ReviewSummary);
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        var identity = Assert.Single(f.Dialog.ConfirmationRequest!.Fields, field => field.Label == "Account").Value;
        Assert.Contains("Revised destination", identity);
        Assert.Contains("NEW", identity);
        Assert.Contains("Inactive", identity);
        await f.AssertTradeCount(1);
    }

    [Fact]
    public async Task TradovateRejectsStaleAccountUntilSelectionIsRefreshedAndReviewed()
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        await vm.EnsureLoadedAsync();
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        f.Picker.Csv = TradovateCsv;
        await vm.SelectCsvCommand.ExecuteAsync(null);
        vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Tradovate");
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
        await using (var db = await f.Factory.CreateDbContextAsync())
        {
            var account = await db.TradingAccounts.SingleAsync(a => a.ProviderName == "Tradovate");
            account.ExternalAccountId = "NEW";
            account.IsActive = false;
            await db.SaveChangesAsync();
        }
        f.Dialog.ConfirmationResult = true;
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Contains("REFERENCE_DATA_CHANGED", vm.ImportErrorMessage);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        await f.AssertTradeCount(0);

        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        Assert.Equal("NEW", vm.SelectedAccount!.ExternalAccountId);
        Assert.False(vm.SelectedAccount.IsActive);
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Contains("NEW", f.Dialog.ConfirmationRequest!.Message);
        Assert.Equal("Imported", vm.ImportResultStatus);
        await using var saved = await f.Factory.CreateDbContextAsync();
        Assert.Single(saved.Trades);
        Assert.Equal(2, await saved.TradovateImportedExecutions.CountAsync());
        Assert.Empty(saved.TopstepImportedRows);
    }

    [Fact]
    public async Task ConfirmationSeparatesNetProfitAndLossAndIgnoresFiltersAndDuplicates()
    {
        await using var f = await Fixture.Create();
        await f.Preview();
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        var win = Csv.Split('\n')[1].Replace("SYNTHETIC-1", "WIN");
        var loss = win.Replace("WIN", "LOSS").Replace(",5,2,Long", ",-5,2,Short");
        f.Picker.Csv = Csv + "\n" + win + "\n" + loss;
        await f.Preview();
        f.Vm.ReviewStatus = "Duplicate";
        Assert.Single(f.Vm.TopstepCandidates);
        f.Dialog.ConfirmationResult = false;
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);

        var fields = f.Dialog.ConfirmationRequest!.Fields.ToDictionary(f => f.Label, f => f.Value);
        Assert.Equal("2  ·  Skip 1 duplicate", fields["New trades"]);
        Assert.Equal("2.56 USD", fields["Profit"]);
        Assert.Equal("-7.44 USD", fields["Loss"]);
        Assert.Equal("-4.88 USD", fields["Net P&L"]);
        Assert.Equal("4.88 USD included", fields["Costs"]);
        Assert.Equal("synthetic.csv", fields["File"]);
        Assert.Contains("Synthetic Topstep", fields["Account"]);
        Assert.DoesNotContain("Create instrument", fields.Keys);
        await f.AssertTradeCount(1);
    }

    [Fact]
    public async Task MixedReviewSeparatesFileAndNewTotalsAndDetectsInterveningWrite()
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        await f.Preview();
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Guid first = await f.SingleTradeIdAsync();
        var extra = Csv.Split('\n')[1].Replace("SYNTHETIC-1", "SYNTHETIC-2");
        f.Picker.Csv = Csv + "\n" + extra;
        await f.Preview();
        Assert.Contains("File Gross 10", vm.ReviewSummary);
        Assert.Contains("To add Gross 5", vm.ReviewSummary);
        Assert.Equal(["Duplicate", "New"], vm.TopstepCandidates.Select(c => c.Action));
        Assert.Contains("Prices 20000.13 → 20001.38", vm.TopstepCandidates[0].Detail);
        await f.AssertTradeCount(1);

        // A second confirmation imports the new row after this Desktop review.
        var preview = vm.TopstepPreview!;
        var other = new PersonalTradingJournal.Infrastructure.Imports.Topstep.TopstepImportStore(f.Factory);
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(f.Picker.Csv));
        var result = await other.ImportAsync(new(preview, new(preview.SnapshotFingerprint, []),
            preview.SourceIdentity.FileName, source, DateTimeOffset.UtcNow));
        Assert.Equal(1, result.ImportedTradeCount);
        Assert.NotEqual(first, Assert.Single(result.ImportedTradeIds));
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Contains("effect changed", vm.ImportErrorMessage);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        await f.AssertTradeCount(2);
    }

    [Fact]
    public async Task ExistingIdentityWithDifferentCostsBlocksWholePreview()
    {
        await using var f = await Fixture.Create();
        await f.Preview();
        await f.Vm.ConfirmImportCommand.ExecuteAsync(null);
        f.Picker.Csv = Csv.Replace("1.44", "1.45") + "\n" + Csv.Split('\n')[1].Replace("SYNTHETIC-1", "NEW");
        await f.Preview();
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.Contains("Conflict 1", f.Vm.ReviewSummary);
        Assert.Equal("Conflict", Assert.Single(f.Vm.TopstepCandidates).Action);
        f.Vm.ReviewStatus = "New";
        Assert.Single(f.Vm.TopstepCandidates);
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        await f.AssertTradeCount(1);
    }

    [Fact]
    public async Task ReviewPagesAndFiltersDoNotChangeTheApprovedSelection()
    {
        await using var f = await Fixture.Create();
        var lines = Csv.Split('\n');
        f.Picker.Csv = lines[0] + "\n" + string.Join("\n", Enumerable.Range(1, 23)
            .Select(i => lines[1].Replace("SYNTHETIC-1", $"ID-{i}")));
        await f.Preview();
        var vm = f.Vm;
        Assert.Equal(20, vm.TopstepCandidates.Count);
        vm.NextReviewPageCommand.Execute(null);
        Assert.Equal(3, vm.TopstepCandidates.Count);
        vm.ReviewSearch = "23";
        Assert.Equal(23, Assert.Single(vm.TopstepCandidates).Candidate.SourceRecordIndex);
        vm.ReviewSearch = "MES";
        Assert.Empty(vm.TopstepCandidates);
        vm.ReviewSearch = "mnq";
        Assert.Equal(20, vm.TopstepCandidates.Count);
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        await f.AssertTradeCount(23);
        Guid? opened = null;
        vm.OpenSavedTradeAsync = id => { opened = id; return Task.CompletedTask; };
        Assert.Equal(23, vm.ImportedTradeCount);
        Assert.Equal("TopstepX import successful.", vm.ImportSuccessMessage);

        var history = vm.History;
        await history.ToggleCommand.ExecuteAsync(null);
        await history.ShowCommand.ExecuteAsync(Assert.Single(history.Page!.Rows));
        Assert.Equal(5, history.Page!.Rows.Count);
        Assert.Equal("1–5 of 23 trades", history.Page.Range);
        Assert.True(history.Page.More);
        for (int i = 0; i < 4; i++) await history.NextCommand.ExecuteAsync(null);
        Assert.False(history.Page!.More);
        Assert.Equal(3, history.Page.Rows.Count);
        Assert.Equal("21–23 of 23 trades", history.Page.Range);
        var last = history.Page.Rows[^1];
        Assert.NotNull(last.TradeId);
        await history.ShowCommand.ExecuteAsync(last);
        Assert.Equal(last.TradeId, opened);
        await history.PreviousCommand.ExecuteAsync(null);
        Assert.Equal(15, history.Page!.Offset);
        await history.BackCommand.ExecuteAsync(null);
        Assert.False(history.Page!.IsDetail);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MesUsesItsOwnQuarterlyProfileAndPnl(bool topstep)
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        if (topstep)
        {
            f.Picker.Csv = Csv.Replace("MNQZ6", "MESZ6").Replace(",5,2,Long", ",12.50,2,Long");
            await f.Preview();
        }
        else
        {
            f.Picker.Csv = TradovateCsv.Replace("MNQU6", "MESU6").Replace("$5.00", "$12.50");
            vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
            await vm.SelectCsvCommand.ExecuteAsync(null);
            vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Tradovate");
            await vm.BuildPreviewCommand.ExecuteAsync(null);
        }
        Assert.Contains("To add Gross 12.5", vm.ReviewSummary);
        Assert.DoesNotContain("File Gross", vm.ReviewSummary);
        Assert.DoesNotContain("Duplicate 0", vm.ReviewSummary);
        Assert.DoesNotContain("Enrich 0", vm.ReviewSummary);
        Assert.DoesNotContain("Conflict 0", vm.ReviewSummary);
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal("Imported", vm.ImportResultStatus);
        await using var db = await f.Factory.CreateDbContextAsync();
        var instrument = Assert.Single(db.Instruments);
        Assert.Equal("MES", instrument.Symbol);
        Assert.Equal(1.25m, instrument.TickValue);
        Assert.Equal(12.50m, Assert.Single(db.TradeBrowse).GrossPnL);
    }

    [Fact]
    public async Task TradovateMixedRowsRespectReviewedEffectsAndWarnAboutAnotherProvider()
    {
        await using var f = await Fixture.Create();
        var vm = f.Vm;
        await f.Preview();
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Topstep");
        f.Picker.Csv = TradovateCsv;
        await vm.SelectCsvCommand.ExecuteAsync(null);
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Contains("another provider", vm.ReviewSummary);
        await vm.History.ToggleCommand.ExecuteAsync(null);
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.ImportedTradeCount);

        f.Picker.Csv += "\n" + TradovateCsv.Split('\n')[1].Replace("SYN-", "NEW-").Replace("16:30:", "16:31:");
        vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Topstep");
        await vm.SelectCsvCommand.ExecuteAsync(null);
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Equal(["Duplicate", "New"], vm.Trades.Select(t => t.Action));
        Assert.Contains("File Gross 10", vm.ReviewSummary);
        Assert.Contains("To add Gross 5", vm.ReviewSummary);
        Assert.Contains("@ 20123.13 ·", vm.Trades[0].Detail);
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.ImportedTradeCount);
        Assert.Equal(1, vm.SkippedDuplicateTradeCount);
        Assert.Equal("Tradovate import successful.", vm.ImportSuccessMessage);
        var entries = vm.History.Page!.Rows;
        Assert.Equal(3, entries.Count);
        Assert.Equal("Tradovate", entries[0].Batch!.Provider);
        Assert.Equal(1, entries[0].Batch!.Skipped);
    }

    [Theory]
    [InlineData("MNQF6")]
    [InlineData("MESF6")]
    [InlineData("MNQU18")]
    public async Task UnsupportedTradovateContractCannotBeConfirmed(string contract)
    {
        await using var f = await Fixture.Create();
        f.Vm.SelectedSource = f.Vm.Sources.Single(s => s.Name == "Tradovate");
        f.Picker.Csv = TradovateCsv.Replace("MNQU6", contract);
        await f.Vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Contains(f.Vm.Diagnostics, d => d.Message.Contains("quarterly"));
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        Assert.True(f.Vm.CancelOperationCommand.CanExecute(null));
        f.Vm.CancelOperationCommand.Execute(null);
        Assert.Equal(ImportWorkflowPhase.Idle, f.Vm.Phase);
        Assert.Empty(f.Vm.Diagnostics);
        Assert.False(f.Vm.ConfirmImportCommand.CanExecute(null));
        await f.AssertTradeCount(0);
    }

    private sealed class GatedStore : ITopstepImportStore
    {
        public int Count;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<TopstepImportResult> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<TopstepImportResult> ImportAsync(TopstepImportRequest request, CancellationToken cancellationToken = default)
        { Count++; Started.TrySetResult(); return await Release.Task.WaitAsync(cancellationToken); }
    }

    private sealed class Picker : ITradovateCsvFilePicker
    {
        public string Csv { get; set; } = TopstepDesktopRoutingTests.Csv;
        public int PickCount { get; private set; }
        public TradovateCsvFileSelection Pick()
        {
            PickCount++;
            return new("synthetic.csv", Open(), Open);
        }
        private Stream Open() => new MemoryStream(Encoding.UTF8.GetBytes(Csv));
    }

    private sealed class Fixture(string root, ServiceProvider services, ImportViewModel vm, Picker picker, FakeDialogService dialog) : IAsyncDisposable
    {
        public ImportViewModel Vm => vm;
        public Picker Picker => picker;
        public FakeDialogService Dialog => dialog;
        public IDbContextFactory<JournalDbContext> Factory => services.GetRequiredService<IDbContextFactory<JournalDbContext>>();
        public static async Task<Fixture> Create(ITopstepImportStore? store = null, IImportHistory? history = null)
        {
            string root = Path.Combine(Path.GetTempPath(), "ptj-topstep-routing-" + Guid.NewGuid().ToString("N"));
            var paths = new LocalApplicationPaths(root);
            paths.EnsureDirectoriesExist();
            var collection = new ServiceCollection();
            collection.AddPersistence(paths).AddTopstepDesktopImport();
            collection.AddSingleton(TimeProvider.System);
            if (store is not null) collection.AddSingleton(store);
            var services = collection.BuildServiceProvider();
            await services.GetRequiredService<JournalDatabaseInitializer>().InitializeAsync();
            foreach (string provider in new[] { "Topstep", "Tradovate" })
                await services.GetRequiredService<ITradingAccountStore>().AddAsync(new TradingAccount("Synthetic " + provider,
                    TradingAccountType.PropFunded, provider, null, "USD", 50000m, DateTimeOffset.UnixEpoch));
            var accountReader = services.GetRequiredService<ITradingAccountReader>();
            var preparation = new TradovateImportPreparationService(accountReader);
            var picker = new Picker();
            var dialog = new FakeDialogService { ConfirmationResult = true };
            var vm = new ImportViewModel(accountReader, new TradovateCsvParser(), new TradovateExecutionReconstructor(),
                new TradovateInstrumentResolver(services.GetRequiredService<IInstrumentReader>()), preparation, new TradovateImportPreviewBuilder(), picker,
                new ImportTradovateTradesUseCase(preparation, services.GetRequiredService<ITradovateImportStore>(), TimeProvider.System), dialog,
                services.GetRequiredService<IImportCsvFormatDetector>(), services.GetRequiredService<ITopstepCsvParser>(),
                services.GetRequiredService<ITopstepTradeCandidateReconstructor>(), services.GetRequiredService<TopstepImportPreviewBuilder>(),
                services.GetRequiredService<ImportTopstepTradesUseCase>(), history: history ?? services.GetRequiredService<IImportHistory>());
            await vm.EnsureLoadedAsync();
            return new(root, services, vm, picker, dialog);
        }
        public async Task Preview()
        {
            vm.SelectedSource = vm.Sources.Single(s => s.Name == "TopstepX");
            await vm.SelectCsvCommand.ExecuteAsync(null);
            vm.SelectedAccount = vm.Accounts.Single(a => a.ProviderName == "Topstep");
            Assert.True(vm.BuildPreviewCommand.CanExecute(null));
            await vm.BuildPreviewCommand.ExecuteAsync(null);
        }
        public async Task<Guid> SingleTradeIdAsync()
        {
            await using var db = await Factory.CreateDbContextAsync();
            return await db.Trades.Select(t => t.Id).SingleAsync();
        }
        public async Task AssertTradeCount(int count)
        {
            await using var db = await Factory.CreateDbContextAsync();
            Assert.Equal(count, await db.Trades.CountAsync());
            Assert.Equal(count * 2, await db.TradeExecutions.CountAsync());
            Assert.Equal(count, await db.TopstepImportedRows.CountAsync());
        }
        public async ValueTask DisposeAsync()
        {
            await services.DisposeAsync();
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = new LocalApplicationPaths(root).DatabasePath,
                ForeignKeys = true,
            }.ToString());
            SqliteConnection.ClearPool(connection);
            Directory.Delete(root, recursive: true);
        }
    }
}
