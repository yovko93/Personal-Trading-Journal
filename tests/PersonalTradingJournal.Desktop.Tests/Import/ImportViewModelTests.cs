using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.Imports;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Import;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Trades;
using System.IO;

namespace PersonalTradingJournal.Desktop.Tests.Import;

public sealed class ImportViewModelTests
{
    [Theory]
    [InlineData("INSTRUMENTS", "DATABASE")]
    [InlineData("ACCOUNT-PREPARATION", "STATE")]
    [InlineData("PREVIEW-DISPLAY", "ARGUMENT")]
    public async Task UnexpectedPreviewFailureHasBoundedSafeStageCodeAndCannotBeConfirmed(string stage, string category)
    {
        const string sensitive = "private CSV contents; C:\\private\\source.csv; account-secret";
        Fixture fixture = CreateFixture(
            instrumentPreviewException: stage == "INSTRUMENTS" ? new Microsoft.Data.Sqlite.SqliteException(sensitive, 1) : null,
            accountPreparationException: stage == "ACCOUNT-PREPARATION" ? new InvalidOperationException(sensitive) : null);
        var vm = fixture.ViewModel;
        await vm.EnsureLoadedAsync();
        await vm.SelectCsvCommand.ExecuteAsync(null);
        vm.SelectedAccount = Assert.Single(vm.Accounts);
        vm.PropertyChanged += (_, args) =>
        {
            if (stage == "PREVIEW-DISPLAY" && args.PropertyName == nameof(vm.PreviewSummary) && vm.PreviewSummary is not null)
                throw new ArgumentException(sensitive);
        };
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Equal(ImportWorkflowPhase.Failed, vm.Phase);
        Assert.Contains($"TVP-{stage}-{category}", vm.WorkflowErrorMessage);
        Assert.DoesNotContain(sensitive, vm.WorkflowErrorMessage);
        Assert.Contains("No data was imported", vm.WorkflowErrorMessage);
        Assert.Null(vm.PreviewSummary);
        Assert.Empty(vm.Trades);
        Assert.False(vm.HasPreview);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(0, fixture.ImportStore.CallCount);
        Assert.Null(fixture.Dialog.ConfirmationRequest);
    }

    [Theory]
    [InlineData(9, "UTC-4")]
    [InlineData(12, "UTC-5")]
    public async Task TradovateCandidateTimesLabelActualOffsetWithoutChangingPreview(int month, string offset)
    {
        Fixture fixture = CreateFixture(sourceTimestamp: new DateTime(2026, month, 14, 16, 30, 0));
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);
        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);
        var candidate = Assert.Single(fixture.ViewModel.Trades);
        Assert.Equal($"2026-{month:00}-14 09:30:00 {offset}", candidate.OpenedAt);
        Assert.EndsWith(offset, candidate.ClosedAt);
        Assert.Equal(TimeSpan.FromHours(month == 9 ? -4 : -5), fixture.ViewModel.PreviewSummary!.PeriodStartNewYork!.Value.Offset);
        Assert.Equal(0, fixture.ImportStore.CallCount);
    }

    [Fact]
    public async Task EnsureLoadedAsyncLoadsAllAccountsOnceWithoutSelectingOne()
    {
        Fixture fixture = CreateFixture(isAccountActive: false);

        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.EnsureLoadedAsync();

        ImportAccountOption option = Assert.Single(fixture.ViewModel.Accounts);
        Assert.Equal(TradingAccountType.Personal, option.AccountType);
        Assert.Equal("Tradovate", option.ProviderName);
        Assert.Equal("SIM-1", option.ExternalAccountId);
        Assert.Equal("USD", option.Currency);
        Assert.False(option.IsActive);
        Assert.Equal(
            "Tradovate Account · Tradovate · SIM-1 · Personal · USD · Inactive",
            option.DisplayText);
        Assert.Null(fixture.ViewModel.SelectedAccount);
        Assert.Equal(1, fixture.AccountReader.CallCount);
        Assert.Equal(0, fixture.FilePicker.CallCount);
    }

    [Fact]
    public void AccountDisplayTextSkipsMissingOptionalIdentityWithoutEmptySegments()
    {
        var option = new ImportAccountOption(
            Guid.NewGuid(),
            "My Account",
            TradingAccountType.Personal,
            ProviderName: null,
            ExternalAccountId: " ",
            "USD",
            IsActive: true);

        Assert.Equal("My Account · Personal · USD", option.DisplayText);
        Assert.DoesNotContain("· ·", option.DisplayText, StringComparison.Ordinal);
        Assert.False(option.DisplayText.EndsWith('·'));
    }

    [Fact]
    public void DuplicateAccountNamesAreDisambiguatedByExternalAccountId()
    {
        var first = new ImportAccountOption(
            Guid.NewGuid(), "Topstep 50K", TradingAccountType.PropFunded,
            "Topstep", "123456", "USD", true);
        var second = new ImportAccountOption(
            Guid.NewGuid(), "Topstep 50K", TradingAccountType.PropFunded,
            "Topstep", "654321", "USD", true);

        Assert.Equal(
            "Topstep 50K · Topstep · 123456 · PropFunded · USD",
            first.DisplayText);
        Assert.NotEqual(first.DisplayText, second.DisplayText);
        Assert.DoesNotContain(first.Id.ToString(), first.DisplayText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectCsvAnalyzesImmediatelyAndDisposesCallerOwnedStream()
    {
        Fixture fixture = CreateFixture();

        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.FileAnalyzed, fixture.ViewModel.Phase);
        Assert.Equal("fills.csv", fixture.ViewModel.SelectedFileName);
        Assert.NotNull(fixture.ViewModel.AnalysisSummary);
        Assert.Equal(1, fixture.ViewModel.AnalysisSummary.CandidateCount);
        Assert.Single(fixture.ViewModel.Instruments);
        Assert.True(fixture.FilePicker.Stream.IsDisposed);
        Assert.Equal(0, fixture.AccountReader.DetailCallCount);
        Assert.Null(fixture.ViewModel.SelectedAccount);
    }

    [Fact]
    public async Task BuildPreviewUsesExplicitAccountAndProducesReadOnlyPreview()
    {
        Fixture fixture = CreateFixture();
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.PreviewReady, fixture.ViewModel.Phase);
        Assert.NotNull(fixture.ViewModel.PreviewSummary);
        ImportTradePreviewItem candidate = Assert.Single(fixture.ViewModel.Trades);
        Assert.Equal(24000m, candidate.AverageEntry);
        Assert.Equal(24010m, candidate.AverageExit);
        Assert.Contains(fixture.ViewModel.Diagnostics, item => item.Code == "COSTS_UNAVAILABLE");
        Assert.True(fixture.ViewModel.HasDiagnostics);
        Assert.Contains(fixture.ViewModel.Diagnostics, item =>
            item.Code == TradovateReconstructionDiagnosticCodes.SourceCompletenessUnverified);
        Assert.Equal(1, fixture.AccountReader.DetailCallCount);
    }

    [Fact]
    public async Task ExistingInstrumentIsPresentedWithoutCreationProposal()
    {
        Fixture fixture = CreateFixture(useExistingInstrument: true);
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(1, fixture.ViewModel.AnalysisSummary!.ExistingInstrumentCount);
        Assert.Equal(0, fixture.ViewModel.AnalysisSummary.ProposedInstrumentCount);
        ImportInstrumentItem instrument = Assert.Single(fixture.ViewModel.Instruments);
        Assert.Equal("Existing Instrument", instrument.Resolution);
        Assert.Equal("Active", instrument.Activity);
        Assert.Equal("User MNQ", instrument.DisplayName);
        Assert.Equal("Futures", instrument.AssetClass);
        Assert.Equal("User Exchange", instrument.Exchange);
        Assert.Equal("USD", instrument.Currency);
        Assert.Equal("0.25", instrument.TickSize);
        Assert.Equal("0.5", instrument.TickValue);
        Assert.Equal(string.Empty, instrument.CreationNotice);
        Assert.Equal("Existing", Assert.Single(fixture.ViewModel.Trades).Resolution);
    }

    [Fact]
    public async Task ProposedInstrumentShowsEconomicsAndFutureConfirmationNotice()
    {
        Fixture fixture = CreateFixture();

        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        ImportInstrumentItem instrument = Assert.Single(fixture.ViewModel.Instruments);
        Assert.Equal("New Instrument", instrument.Resolution);
        Assert.Equal("Micro E-mini Nasdaq-100", instrument.DisplayName);
        Assert.Equal("Futures", instrument.AssetClass);
        Assert.Equal("CME", instrument.Exchange);
        Assert.Equal("USD", instrument.Currency);
        Assert.Equal("0.25", instrument.TickSize);
        Assert.Equal("0.5", instrument.TickValue);
        Assert.Equal(
            "Will be created only when the import is confirmed.",
            instrument.CreationNotice);
    }

    [Fact]
    public async Task InactiveExistingInstrumentRemainsExistingAndClearlyLabeled()
    {
        Fixture fixture = CreateFixture(
            useExistingInstrument: true,
            isInstrumentActive: false);

        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        ImportInstrumentItem instrument = Assert.Single(fixture.ViewModel.Instruments);
        Assert.Equal("Existing Instrument · Inactive", instrument.StatusText);
        Assert.Equal(string.Empty, instrument.CreationNotice);
        Assert.Contains(fixture.ViewModel.Diagnostics, item =>
            item.Code == TradovateInstrumentResolutionDiagnosticCodes.ExistingInstrumentInactive);
    }

    [Fact]
    public async Task AccountChangeInvalidatesPreviewButPreservesAnalysis()
    {
        Fixture fixture = CreateFixture();
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);
        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        fixture.ViewModel.SelectedAccount = null;

        Assert.Equal(ImportWorkflowPhase.FileAnalyzed, fixture.ViewModel.Phase);
        Assert.NotNull(fixture.ViewModel.AnalysisSummary);
        Assert.Null(fixture.ViewModel.PreviewSummary);
        Assert.Empty(fixture.ViewModel.Trades);
    }

    [Fact]
    public async Task MissingSelectedAccountBlocksPreviewWithSafeDiagnostic()
    {
        Fixture fixture = CreateFixture(accountExistsForPreparation: false);
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.Blocked, fixture.ViewModel.Phase);
        Assert.Contains(fixture.ViewModel.Diagnostics, item =>
            item.Code == TradovateImportPreparationDiagnosticCodes.TradingAccountNotFound);
    }

    [Fact]
    public async Task InactiveSelectedAccountRemainsValidAndProducesWarning()
    {
        Fixture fixture = CreateFixture(isAccountActive: false);
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.PreviewReady, fixture.ViewModel.Phase);
        Assert.False(fixture.ViewModel.PreviewSummary!.IsAccountActive);
        Assert.Contains(fixture.ViewModel.Diagnostics, item =>
            item.Code == TradovateImportPreparationDiagnosticCodes.SelectedAccountInactive);
    }

    [Fact]
    public async Task UnknownInstrumentRequiresInputAndCannotBuildPreview()
    {
        Fixture fixture = CreateFixture(brokerSymbol: "UNKNOWNU6");

        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.RequiresUserInput, fixture.ViewModel.Phase);
        Assert.Contains(fixture.ViewModel.Diagnostics, item =>
            item.Code == TradovateInstrumentResolutionDiagnosticCodes.InstrumentMetadataRequired);
        Assert.False(fixture.ViewModel.BuildPreviewCommand.CanExecute(null));
    }

    [Fact]
    public async Task InvalidCsvIsBlockedAndSurfacesCsvDiagnostic()
    {
        Fixture fixture = CreateFixture(invalidCsv: true);

        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.Blocked, fixture.ViewModel.Phase);
        Assert.Contains(fixture.ViewModel.Diagnostics, item =>
            item.Stage == "CSV" && item.Code == "INVALID_TEST_CSV");
        Assert.True(fixture.ViewModel.HasDiagnostics);
        Assert.False(fixture.ViewModel.BuildPreviewCommand.CanExecute(null));
    }

    [Fact]
    public async Task PickerCancellationPreservesCurrentAnalysis()
    {
        Fixture fixture = CreateFixture();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        ImportAnalysisSummary summary = fixture.ViewModel.AnalysisSummary!;
        fixture.FilePicker.ReturnNull = true;

        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        Assert.Same(summary, fixture.ViewModel.AnalysisSummary);
        Assert.Equal("fills.csv", fixture.ViewModel.SelectedFileName);
        Assert.Equal(ImportWorkflowPhase.FileAnalyzed, fixture.ViewModel.Phase);
    }

    [Fact]
    public async Task AmbiguousSofiaTimestampRequiresInputDuringPreparation()
    {
        Fixture fixture = CreateFixture(
            sourceTimestamp: new DateTime(2026, 10, 25, 3, 30, 0, DateTimeKind.Unspecified));
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.RequiresUserInput, fixture.ViewModel.Phase);
        Assert.Contains(fixture.ViewModel.Diagnostics, item =>
            item.Code == TradovateImportPreparationDiagnosticCodes.AmbiguousSourceLocalTime);
    }

    [Fact]
    public async Task ConfirmImportRequiresAConfirmationReadyPreviewAndExplicitAccount()
    {
        Fixture fixture = CreateFixture();

        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
        await fixture.ViewModel.EnsureLoadedAsync();
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.True(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task BuildPreviewRefreshesInstrumentResolutionAndPresentation()
    {
        Fixture fixture = CreateFixture(instrumentAppearsOnPreview: true);
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal("New Instrument", Assert.Single(fixture.ViewModel.Instruments).Resolution);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(2, fixture.InstrumentReader.CallCount);
        Assert.Equal(1, fixture.ViewModel.AnalysisSummary!.ExistingInstrumentCount);
        Assert.Equal(0, fixture.ViewModel.AnalysisSummary.ProposedInstrumentCount);
        Assert.Equal("Existing Instrument", Assert.Single(fixture.ViewModel.Instruments).Resolution);
        Assert.Equal("Existing", Assert.Single(fixture.ViewModel.Trades).Resolution);
    }

    [Fact]
    public async Task ConfirmImportRequiresDialogApprovalAndPreservesPreviewWhenCancelled()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = false;

        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);

        Assert.Equal(0, fixture.ImportStore.CallCount);
        Assert.Equal(ImportWorkflowPhase.PreviewReady, fixture.ViewModel.Phase);
        Assert.NotNull(fixture.ViewModel.PreviewSummary);
        Assert.True(fixture.ViewModel.HasAnalysis);
        Assert.True(fixture.ViewModel.HasPreview);
        Assert.False(fixture.ViewModel.HasImportResult);
        Assert.Single(fixture.ViewModel.Trades);
        Assert.Null(fixture.ViewModel.ImportErrorMessage);
    }

    [Fact]
    public async Task ConfirmImportShowsCommittedCountsAndRaisesOneCompletionEvent()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        fixture.ImportStore.Result = new TradovateImportResult(
            TradovateImportStatus.Imported,
            3,
            2,
            1,
            [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()],
            [Guid.NewGuid()],
            [Guid.NewGuid(), Guid.NewGuid()]);
        ImportCommittedEventArgs? committed = null;
        int eventCount = 0;
        fixture.ViewModel.ImportCommitted += (_, args) =>
        {
            eventCount++;
            committed = args;
        };

        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.Completed, fixture.ViewModel.Phase);
        Assert.Equal("Imported", fixture.ViewModel.ImportResultStatus);
        Assert.Equal(3, fixture.ViewModel.ImportedTradeCount);
        Assert.Equal(2, fixture.ViewModel.SkippedDuplicateTradeCount);
        Assert.Equal(1, fixture.ViewModel.CreatedInstrumentCount);
        Assert.True(fixture.ViewModel.HasImportResult);
        AssertCompletedPreviewIsCleared(fixture.ViewModel);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
        Assert.Equal(1, eventCount);
        Assert.Equal(3, committed!.ImportedTradeCount);
        Assert.Equal(1, committed.CreatedInstrumentCount);
        Assert.Equal(1, fixture.ImportStore.CallCount);
        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(1, fixture.ImportStore.CallCount);
        ConfirmationDialogRequest request = Assert.IsType<ConfirmationDialogRequest>(
            fixture.Dialog.ConfirmationRequest);
        Assert.Equal("Import Tradovate trades?", request.Title);
        Assert.Equal("Import Trades", request.ConfirmButtonText);
        Assert.False(request.IsDestructive);
        Assert.Contains("fills.csv", request.Message, StringComparison.Ordinal);
        Assert.Contains("Tradovate Account", request.Message, StringComparison.Ordinal);
        Assert.Equal("1", Assert.Single(request.Fields, f => f.Label == "New trades").Value);
        Assert.Single(request.Fields, f => f.Label == "Create instrument");
        Assert.Single(request.Fields, f => f.Label == "Gross P&L");
        Assert.DoesNotContain(request.Fields, f => f.Label == "Net P&L");
        Assert.DoesNotContain("transactionally persisted", request.Message);
        Assert.Equal("Unknown · Net P&L unavailable", Assert.Single(request.Fields, f => f.Label == "Costs").Value);
    }

    [Fact]
    public async Task NoChangesIsSuccessfulAndDoesNotRaiseCompletionEvent()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        fixture.ImportStore.Result = new TradovateImportResult(
            TradovateImportStatus.NoChanges,
            0,
            1,
            0,
            [],
            [],
            [Guid.NewGuid()]);
        int eventCount = 0;
        fixture.ViewModel.ImportCommitted += (_, _) => eventCount++;

        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.Completed, fixture.ViewModel.Phase);
        Assert.Equal("No changes", fixture.ViewModel.ImportResultStatus);
        Assert.Equal(1, fixture.ViewModel.SkippedDuplicateTradeCount);
        Assert.NotNull(fixture.ViewModel.ImportSuccessMessage);
        Assert.Null(fixture.ViewModel.ImportErrorMessage);
        AssertCompletedPreviewIsCleared(fixture.ViewModel);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
        Assert.Equal(0, eventCount);
    }

    [Fact]
    public async Task NewFileAfterCompletionClearsOutcomeAndRestoresPreviewSections()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;

        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);
        Assert.True(fixture.ViewModel.HasImportResult);

        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        Assert.False(fixture.ViewModel.HasImportResult);
        Assert.Null(fixture.ViewModel.ImportSuccessMessage);
        Assert.Equal(0, fixture.ViewModel.ImportedTradeCount);
        Assert.True(fixture.ViewModel.HasAnalysis);
        Assert.False(fixture.ViewModel.HasPreview);
        Assert.Single(fixture.ViewModel.Instruments);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.True(fixture.ViewModel.HasAnalysis);
        Assert.True(fixture.ViewModel.HasPreview);
        Assert.Single(fixture.ViewModel.Trades);
        Assert.False(fixture.ViewModel.HasImportResult);
        Assert.True(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task ReferenceDataChangedDisablesConfirmationAndRequiresPreviewRebuild()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        fixture.ImportStore.Result = TradovateImportResult.Blocked(
            TradovateImportConflictCodes.ReferenceDataChanged,
            "Unsafe implementation detail must not be shown.");

        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.FileAnalyzed, fixture.ViewModel.Phase);
        Assert.True(fixture.ViewModel.HasAnalysis);
        Assert.True(fixture.ViewModel.HasPreview);
        Assert.False(fixture.ViewModel.HasImportResult);
        Assert.Single(fixture.ViewModel.Trades);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
        Assert.Contains(
            TradovateImportConflictCodes.ReferenceDataChanged,
            fixture.ViewModel.ImportErrorMessage,
            StringComparison.Ordinal);
        Assert.Contains("Rebuild the preview", fixture.ViewModel.ImportErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("Unsafe implementation", fixture.ViewModel.ImportErrorMessage, StringComparison.Ordinal);

        fixture.ViewModel.ReviewSearch = "no matches";
        Assert.Empty(fixture.ViewModel.Trades);
        fixture.ViewModel.ReviewSearch = "";
        Assert.Single(fixture.ViewModel.Trades);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));

        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.PreviewReady, fixture.ViewModel.Phase);
        Assert.True(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
        Assert.Null(fixture.ViewModel.ImportErrorMessage);
    }

    [Fact]
    public async Task MissingAccountResultClearsSelectionAndRefreshesAccountOptions()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        fixture.ImportStore.Result = TradovateImportResult.Blocked(
            TradovateImportConflictCodes.TradingAccountNotFound,
            "Trading Account internal identity no longer exists.");

        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);

        Assert.Null(fixture.ViewModel.SelectedAccount);
        Assert.Equal(2, fixture.AccountReader.CallCount);
        Assert.False(fixture.ViewModel.HasPreview);
        Assert.Equal(ImportWorkflowPhase.FileAnalyzed, fixture.ViewModel.Phase);
        Assert.Contains(
            "Select an Account and rebuild the preview",
            fixture.ViewModel.ImportErrorMessage,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "internal identity",
            fixture.ViewModel.ImportErrorMessage,
            StringComparison.Ordinal);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConfirmImportPreventsConcurrentDuplicateSubmission()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        fixture.ImportStore.PendingResult = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Task first = fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);
        await fixture.ImportStore.Called.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
        Assert.Equal(1, fixture.ImportStore.CallCount);

        fixture.ImportStore.PendingResult.SetResult(fixture.ImportStore.Result);
        await first;
        Assert.Equal(1, fixture.ImportStore.CallCount);
        Assert.False(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task CancelImportRestoresPreviewAndAllowsRetry()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        fixture.ImportStore.PendingResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int eventCount = 0;
        fixture.ViewModel.ImportCommitted += (_, _) => eventCount++;

        var vm = fixture.ViewModel;
        bool? fillsEnabled = null, cashEnabled = null, clearEnabled = null;
        vm.SelectFillsCommand.CanExecuteChanged += (_, _) => fillsEnabled = vm.SelectFillsCommand.CanExecute(null);
        vm.SelectCashHistoryCommand.CanExecuteChanged += (_, _) => cashEnabled = vm.SelectCashHistoryCommand.CanExecute(null);
        vm.ClearCostSourcesCommand.CanExecuteChanged += (_, _) => clearEnabled = vm.ClearCostSourcesCommand.CanExecute(null);
        Task submission = fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);
        await fixture.ImportStore.Called.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(fillsEnabled);
        vm.CancelOperationCommand.Execute(null);
        await submission.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(fillsEnabled);
        Assert.True(cashEnabled);
        Assert.True(clearEnabled);

        Assert.Equal(ImportWorkflowPhase.PreviewReady, fixture.ViewModel.Phase);
        Assert.False(fixture.ViewModel.IsBusy);
        Assert.False(fixture.ViewModel.HasImportResult);
        Assert.True(fixture.ViewModel.HasPreview);
        Assert.Null(fixture.ViewModel.ImportErrorMessage);
        Assert.Equal(0, eventCount);
        Assert.True(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));

        fixture.ImportStore.PendingResult = null;
        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal("Imported", fixture.ViewModel.ImportResultStatus);
        Assert.Equal(1, eventCount);
    }

    [Fact]
    public async Task UnexpectedImportFailureUsesSafeMessageAndKeepsPreviewUsable()
    {
        Fixture fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        fixture.ImportStore.Exception = new InvalidOperationException(
            "journal.db at C:\\sensitive\\path failed");

        await fixture.ViewModel.ConfirmImportCommand.ExecuteAsync(null);

        Assert.Equal(ImportWorkflowPhase.PreviewReady, fixture.ViewModel.Phase);
        Assert.True(fixture.ViewModel.HasPreview);
        Assert.False(fixture.ViewModel.HasImportResult);
        Assert.Single(fixture.ViewModel.Trades);
        Assert.Equal(
            "Tradovate import could not be completed.",
            fixture.ViewModel.ImportErrorMessage);
        Assert.DoesNotContain("journal.db", fixture.ViewModel.ImportErrorMessage, StringComparison.Ordinal);
        Assert.True(fixture.ViewModel.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task ResetClearsTransientWorkflowButKeepsLoadedAccounts()
    {
        Fixture fixture = CreateFixture();
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);

        fixture.ViewModel.ResetTransientState();
        await fixture.ViewModel.EnsureLoadedAsync();

        Assert.Equal(ImportWorkflowPhase.Idle, fixture.ViewModel.Phase);
        Assert.Null(fixture.ViewModel.SelectedFileName);
        Assert.Null(fixture.ViewModel.AnalysisSummary);
        Assert.Single(fixture.ViewModel.Accounts);
        Assert.Equal(1, fixture.AccountReader.CallCount);
    }

    [Fact]
    public async Task RefreshFailureAfterCommitNeverOffersAnotherWrite()
    {
        var fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        var vm = fixture.ViewModel;
        vm.ImportCommitted += (_, _) => throw new InvalidOperationException("private details");
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(ImportWorkflowPhase.Completed, vm.Phase);
        Assert.Equal("Imported", vm.ImportResultStatus);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        Assert.Contains("refresh", vm.ImportSuccessMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private details", vm.ImportSuccessMessage);
    }

    [Fact]
    public async Task LateCommitRefreshesDataWithoutReplacingNewSession()
    {
        var fixture = await CreateReadyFixtureAsync();
        fixture.Dialog.ConfirmationResult = true;
        var vm = fixture.ViewModel;
        int commits = 0;
        vm.ImportCommitted += (_, _) => commits++;
        fixture.ImportStore.PendingResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.ImportStore.IgnoreLateCancellation = true;
        var submission = vm.ConfirmImportCommand.ExecuteAsync(null);
        await fixture.ImportStore.Called.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.ResetTransientState(preserveSelectedAccount: true);
        fixture.ImportStore.PendingResult.SetResult(fixture.ImportStore.Result);
        await submission;
        Assert.Equal(1, commits);
        Assert.Equal(ImportWorkflowPhase.Idle, vm.Phase);
        Assert.NotNull(vm.SelectedAccount);
        Assert.False(vm.HasImportResult);
    }

    private static async Task<Fixture> CreateReadyFixtureAsync()
    {
        Fixture fixture = CreateFixture();
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SelectCsvCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedAccount = Assert.Single(fixture.ViewModel.Accounts);
        await fixture.ViewModel.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Equal(ImportWorkflowPhase.PreviewReady, fixture.ViewModel.Phase);
        return fixture;
    }

    private static void AssertCompletedPreviewIsCleared(ImportViewModel viewModel)
    {
        Assert.False(viewModel.HasAnalysis);
        Assert.False(viewModel.HasPreview);
        Assert.True(viewModel.HasImportResult);
        Assert.Null(viewModel.SelectedFileName);
        Assert.Null(viewModel.SelectedAccount);
        Assert.Null(viewModel.AnalysisSummary);
        Assert.Null(viewModel.PreviewSummary);
        Assert.Empty(viewModel.Instruments);
        Assert.Empty(viewModel.Trades);
        Assert.Empty(viewModel.Diagnostics);
        Assert.False(viewModel.BuildPreviewCommand.CanExecute(null));
        Assert.True(viewModel.SelectCsvCommand.CanExecute(null));
    }

    private static Fixture CreateFixture(
        bool isAccountActive = true,
        bool accountExistsForPreparation = true,
        string brokerSymbol = "MNQU6",
        DateTime? sourceTimestamp = null,
        bool invalidCsv = false,
        bool useExistingInstrument = false,
        bool isInstrumentActive = true,
        bool instrumentAppearsOnPreview = false,
        Exception? instrumentPreviewException = null,
        Exception? accountPreparationException = null)
    {
        Guid accountId = Guid.NewGuid();
        var accountReader = new FakeTradingAccountReader();
        AccountListItem[] accountList =
        [
            new AccountListItem(
                accountId,
                "Tradovate Account",
                TradingAccountType.Personal,
                "Tradovate",
                "SIM-1",
                "USD",
                50000m,
                isAccountActive),
        ];
        accountReader.EnqueueResult(accountList);
        accountReader.EnqueueResult(accountList);
        TradingAccountDetails? accountDetails = accountExistsForPreparation
            ? new TradingAccountDetails(
                accountId,
                "Tradovate Account",
                TradingAccountType.Personal,
                "Tradovate",
                "SIM-1",
                "USD",
                50000m,
                isAccountActive,
                DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
                DateTimeOffset.Parse("2026-01-01T00:00:00Z"))
            : null;
        if (accountPreparationException is not null) accountReader.EnqueueDetailException(accountPreparationException);
        for (int index = 0; index < 5; index++)
        {
            accountReader.EnqueueDetailResult(accountDetails);
        }
        var instrumentReader = new FakeInstrumentReader();
        var existingInstrument = new InstrumentListItem(
                    Guid.NewGuid(),
                    "MNQ",
                    "User MNQ",
                    AssetClass.Futures,
                    "User Exchange",
                    "USD",
                    0.25m,
                    0.50m,
                    2m,
                    isInstrumentActive);
        IReadOnlyList<InstrumentListItem> initialInstruments = useExistingInstrument
            ? [existingInstrument]
            : [];
        IReadOnlyList<InstrumentListItem> previewInstruments =
            useExistingInstrument || instrumentAppearsOnPreview
                ? [existingInstrument]
                : [];
        instrumentReader.EnqueueResult(initialInstruments);
        if (instrumentPreviewException is not null) instrumentReader.EnqueueException(instrumentPreviewException);
        for (int index = 0; index < 4; index++)
        {
            instrumentReader.EnqueueResult(previewInstruments);
        }
        DateTime timestamp = sourceTimestamp ??
            new DateTime(2026, 9, 14, 16, 30, 0, DateTimeKind.Unspecified);
        TradovateCsvParseResult parse = invalidCsv
            ? new TradovateCsvParseResult(
                rows: [],
                diagnostics:
                [
                    new TradovateCsvDiagnostic(
                        TradovateCsvDiagnosticSeverity.Error,
                        "INVALID_TEST_CSV",
                        1,
                        2,
                        "qty",
                        "The source row is invalid."),
                ],
                sourceRecordCount: 1,
                rejectedRecordCount: 1,
                isHeaderUsable: true)
            : CreateParseResult(brokerSymbol, timestamp);
        TradovateExecutionReconstructionResult reconstruction =
            CreateReconstruction(
                brokerSymbol,
                timestamp,
                invalidCsv
                    ? TradovateReconstructionStatus.Blocked
                    : TradovateReconstructionStatus.Reconstructed);
        var picker = new FakeCsvFilePicker();
        var importStore = new FakeImportStore();
        var dialog = new FakeDialogService();
        var preparationService = new TradovateImportPreparationService(accountReader);
        var viewModel = new ImportViewModel(
            accountReader,
            new FixedParser(parse),
            new FixedReconstructor(reconstruction),
            new TradovateInstrumentResolver(instrumentReader),
            preparationService,
            new TradovateImportPreviewBuilder(),
            picker,
            new ImportTradovateTradesUseCase(
                preparationService,
                importStore,
                new FixedTimeProvider()),
            dialog, new TradovateOnlyFormatDetector(), null!, null!, null!, null!,
            new Infrastructure.Imports.Tradovate.TradovateCostCsvParser());
        viewModel.SelectedSource = viewModel.Sources.Single(s => s.Name == "Tradovate");
        return new Fixture(
            viewModel,
            accountReader,
            instrumentReader,
            picker,
            importStore,
            dialog);
    }

    private static TradovateCsvParseResult CreateParseResult(
        string symbol,
        DateTime timestamp) =>
        new(
            [new TradovateMatchedFillRow(
                1, 2, symbol, "0.00", "Decimal", 0.25m,
                "buy-1", "sell-1", 1m, 24000m, 24010m, 20m,
                timestamp, timestamp.AddMinutes(10), "00:10:00")],
            diagnostics: [],
            sourceRecordCount: 1,
            rejectedRecordCount: 0,
            isHeaderUsable: true);

    private static TradovateExecutionReconstructionResult CreateReconstruction(
        string symbol,
        DateTime timestamp,
        TradovateReconstructionStatus status)
    {
        var entry = new TradovateReconstructedExecution(
            symbol, ExecutionSide.Buy, "buy-1", 1m, 24000m,
            timestamp, 0.25m, [1], [2]);
        var exit = new TradovateReconstructedExecution(
            symbol, ExecutionSide.Sell, "sell-1", 1m, 24010m,
            timestamp.AddMinutes(10), 0.25m, [1], [2]);
        var candidate = new TradovateTradeCandidate(
            symbol,
            TradeDirection.Long,
            [entry, exit],
            timestamp,
            timestamp.AddMinutes(10),
            1m,
            1m,
            0m,
            TradovateReconstructionStatus.Reconstructed,
            [1],
            []);
        return new TradovateExecutionReconstructionResult(
            [entry, exit],
            [candidate],
            matchedPairs: [new(1, 2, symbol, "buy-1", "sell-1", 1m, 20m)],
            symbolReconciliations: [],
            diagnostics: [],
            sourceRecordCount: 1,
            status);
    }

    private sealed class FixedParser(TradovateCsvParseResult result) : ITradovateCsvParser
    {
        public Task<TradovateCsvParseResult> ParseAsync(
            Stream source,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(result);
        }
    }

    private sealed class FixedReconstructor(TradovateExecutionReconstructionResult result)
        : ITradovateExecutionReconstructor
    {
        public TradovateExecutionReconstructionResult Reconstruct(
            TradovateCsvParseResult parseResult,
            CancellationToken cancellationToken = default,
            IReadOnlyList<TradovateCostFill>? fills = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
    }

    private sealed class FakeCsvFilePicker : ITradovateCsvFilePicker
    {
        public TrackingMemoryStream Stream { get; private set; } = new();

        public int CallCount { get; private set; }

        public bool ReturnNull { get; set; }

        public TradovateCsvFileSelection? Pick()
        {
            CallCount++;
            if (Stream.IsDisposed)
            {
                Stream = new TrackingMemoryStream();
            }
            return ReturnNull
                ? null
                : new TradovateCsvFileSelection("fills.csv", Stream);
        }
    }

    private sealed class TrackingMemoryStream : MemoryStream
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class FakeImportStore : ITradovateImportStore
    {
        public int CallCount { get; private set; }

        public Exception? Exception { get; set; }

        public TradovateImportResult Result { get; set; } = new(
            TradovateImportStatus.Imported,
            1,
            0,
            1,
            [Guid.NewGuid()],
            [Guid.NewGuid()],
            []);

        public TaskCompletionSource<bool> Called { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IgnoreLateCancellation { get; set; }
        public TaskCompletionSource<TradovateImportResult>? PendingResult { get; set; }

        public async Task<TradovateImportResult> ImportAsync(
            TradovateImportRequest request,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            Called.TrySetResult(true);
            cancellationToken.ThrowIfCancellationRequested();
            if (Exception is not null)
            {
                throw Exception;
            }

            return PendingResult is null
                ? Result
                : await PendingResult.Task.WaitAsync(IgnoreLateCancellation ? CancellationToken.None : cancellationToken);
        }
    }

    private sealed record Fixture(
        ImportViewModel ViewModel,
        FakeTradingAccountReader AccountReader,
        FakeInstrumentReader InstrumentReader,
        FakeCsvFilePicker FilePicker,
        FakeImportStore ImportStore,
        FakeDialogService Dialog);
}
