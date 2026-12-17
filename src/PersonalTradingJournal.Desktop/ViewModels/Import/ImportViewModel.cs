using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.Imports;
using System.Globalization;
using System.IO;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Topstep;
using PersonalTradingJournal.Desktop.Formatting;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel : ObservableObject, IDisposable
{
    private readonly ITradingAccountReader _accountReader;
    private readonly ITradovateCsvParser _csvParser;
    private readonly ITradovateExecutionReconstructor _executionReconstructor;
    private readonly TradovateInstrumentResolver _instrumentResolver;
    private readonly TradovateImportPreparationService _preparationService;
    private readonly TradovateImportPreviewBuilder _previewBuilder;
    private readonly ITradovateCsvFilePicker _filePicker;
    private readonly ImportTradovateTradesUseCase _importUseCase;
    private readonly IDialogService _dialogService;
    private IReadOnlyList<ImportAccountOption> _accounts = [];
    private ImportAccountOption? _selectedAccount;
    private ImportWorkflowPhase _phase;
    private string? _selectedFileName;
    private string? _accountErrorMessage;
    private string? _workflowErrorMessage;
    private ImportAnalysisSummary? _analysisSummary;
    private TradovateImportPreviewSummary? _previewSummary;
    private IReadOnlyList<ImportInstrumentItem> _instruments = [];
    private IReadOnlyList<ImportTradePreviewItem> _trades = [];
    private IReadOnlyList<ImportDiagnosticItem> _diagnostics = [];
    private IReadOnlyList<ImportDiagnosticItem> _analysisDiagnostics = [];
    private TradovateCsvParseResult? _parseResult;
    private TradovateExecutionReconstructionResult? _reconstruction;
    private (TradovateExecutionReconstructionResult Reconstruction, TradovateInstrumentResolutionResult Resolution)? _performanceAnalysis;
    private TradovateInstrumentResolutionResult? _instrumentResolution;
    private TradovateImportPreview? _preview;
    private string? _importSuccessMessage;
    private string? _importErrorMessage;
    private string? _importResultStatus;
    private int _importedTradeCount;
    private int _skippedDuplicateTradeCount;
    private int _createdInstrumentCount;
    private bool _accountsLoaded;
    private bool _isLoadingAccounts;
    private int _isImportSubmissionInProgress;
    private long _workflowVersion;
    private long _previewVersion;

    public ImportHistoryViewModel History { get; }

    public ImportViewModel(
        ITradingAccountReader accountReader,
        ITradovateCsvParser csvParser,
        ITradovateExecutionReconstructor executionReconstructor,
        TradovateInstrumentResolver instrumentResolver,
        TradovateImportPreparationService preparationService,
        TradovateImportPreviewBuilder previewBuilder,
        ITradovateCsvFilePicker filePicker,
        ImportTradovateTradesUseCase importUseCase,
        IDialogService dialogService,
        IImportCsvFormatDetector formatDetector,
        ITopstepCsvParser topstepParser,
        ITopstepTradeCandidateReconstructor topstepReconstructor,
        TopstepImportPreviewBuilder topstepPreviewBuilder,
        ImportTopstepTradesUseCase topstepImport,
        ITradovateCostCsvParser? costCsvParser = null,
        IImportHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(accountReader);
        ArgumentNullException.ThrowIfNull(csvParser);
        ArgumentNullException.ThrowIfNull(executionReconstructor);
        ArgumentNullException.ThrowIfNull(instrumentResolver);
        ArgumentNullException.ThrowIfNull(preparationService);
        ArgumentNullException.ThrowIfNull(previewBuilder);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(importUseCase);
        ArgumentNullException.ThrowIfNull(dialogService);
        _accountReader = accountReader;
        _csvParser = csvParser;
        _executionReconstructor = executionReconstructor;
        _instrumentResolver = instrumentResolver;
        _preparationService = preparationService;
        _previewBuilder = previewBuilder;
        _filePicker = filePicker;
        _importUseCase = importUseCase;
        _dialogService = dialogService;
        History = new(history, dialogService, id => OpenSavedTradeAsync?.Invoke(id) ?? Task.CompletedTask);
        _formatDetector = formatDetector;
        _topstepParser = topstepParser;
        _topstepReconstructor = topstepReconstructor;
        _topstepPreviewBuilder = topstepPreviewBuilder;
        _topstepImport = topstepImport;
        _costCsvParser = costCsvParser;
        PreviousReviewPageCommand = new RelayCommand(() => ShowPage(_page - 1), () => _page > 0);
        NextReviewPageCommand = new RelayCommand(() => ShowPage(_page + 1), () => (_page + 1) * PageSize < _filtered.Length);
        OpenSavedTradeCommand = new AsyncRelayCommand(OpenSavedAsync);
        SelectFillsCommand = new AsyncRelayCommand(token => SelectCostsAsync(true, token), CanSelectCosts);
        SelectCashHistoryCommand = new AsyncRelayCommand(token => SelectCostsAsync(false, token), CanSelectCosts);
        ClearCostSourcesCommand = new RelayCommand(() => { RestorePerformanceAnalysis(); ClearCostSources(); InvalidatePreview(); WorkflowErrorMessage = null; }, CanSelectCosts);
        SelectCsvCommand = new AsyncRelayCommand(SelectCsvAsync, CanSelectCsv);
        BuildPreviewCommand = new AsyncRelayCommand(BuildPreviewAsync, CanBuildPreview);
        ConfirmImportCommand = new AsyncRelayCommand(ConfirmImportAsync, CanConfirmImport);
        CancelOperationCommand = new RelayCommand(() =>
        {
            CancelAccountLoad();
            SelectCsvCommand.Cancel();
            SelectFillsCommand.Cancel();
            SelectCashHistoryCommand.Cancel();
            BuildPreviewCommand.Cancel();
            ConfirmImportCommand.Cancel();
            _topstepConfirmationCancellation?.Cancel();
        });
    }

    public event EventHandler<ImportCommittedEventArgs>? ImportCommitted;

    public IReadOnlyList<ImportSourceOption> Sources { get; } =
        [new(ImportCsvFormat.Tradovate, "Tradovate"), new(ImportCsvFormat.Topstep, "TopstepX")];
    private ImportSourceOption? _selectedSource;
    public ImportSourceOption? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (!SetProperty(ref _selectedSource, value)) return;
            ResetTransientState(preserveSelectedAccount: true);
            ReconcileSelectedAccount();
            OnPropertyChanged(nameof(AccountCompatibility));
            SelectCsvCommand.NotifyCanExecuteChanged();
        }
    }

    public IReadOnlyList<ImportAccountOption> Accounts
    {
        get => _accounts;
        private set
        {
            if (SetProperty(ref _accounts, value)) OnPropertyChanged(nameof(AccountCompatibility));
        }
    }

    public ImportAccountOption? SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            if (value is not null && IncompatibilityReason(value) is { } reason)
            {
                value = null;
                AccountErrorMessage = reason;
            }
            else if (value is not null) AccountErrorMessage = null;
            if (!SetProperty(ref _selectedAccount, value))
            {
                return;
            }

            _previewVersion++;
            BuildPreviewCommand.Cancel();
            ConfirmImportCommand.Cancel();
            InvalidatePreview();
            ClearImportResult();
            if (IsTopstep) Diagnostics = [];
            WorkflowErrorMessage = null;
            BuildPreviewCommand.NotifyCanExecuteChanged();
            ConfirmImportCommand.NotifyCanExecuteChanged();
        }
    }

    public ImportWorkflowPhase Phase
    {
        get => _phase;
        private set
        {
            if (SetProperty(ref _phase, value))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(HasAnalysis));
                OnPropertyChanged(nameof(HasPreview));
                SelectCsvCommand.NotifyCanExecuteChanged();
                BuildPreviewCommand.NotifyCanExecuteChanged();
                ConfirmImportCommand.NotifyCanExecuteChanged();
                SelectFillsCommand.NotifyCanExecuteChanged();
                SelectCashHistoryCommand.NotifyCanExecuteChanged();
                ClearCostSourcesCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string? SelectedFileName
    {
        get => _selectedFileName;
        private set => SetProperty(ref _selectedFileName, value);
    }

    public string? AccountErrorMessage
    {
        get => _accountErrorMessage;
        private set => SetProperty(ref _accountErrorMessage, value);
    }

    public string? WorkflowErrorMessage
    {
        get => _workflowErrorMessage;
        private set => SetProperty(ref _workflowErrorMessage, value);
    }

    public ImportAnalysisSummary? AnalysisSummary
    {
        get => _analysisSummary;
        private set
        {
            if (SetProperty(ref _analysisSummary, value))
            {
                OnPropertyChanged(nameof(HasAnalysis));
            }
        }
    }

    public TradovateImportPreviewSummary? PreviewSummary
    {
        get => _previewSummary;
        private set
        {
            if (SetProperty(ref _previewSummary, value))
            {
                OnPropertyChanged(nameof(HasPreview));
                OnPropertyChanged(nameof(ShowConfirmationSection));
            }
        }
    }

    public IReadOnlyList<ImportInstrumentItem> Instruments
    {
        get => _instruments;
        private set => SetProperty(ref _instruments, value);
    }

    public IReadOnlyList<ImportTradePreviewItem> Trades
    {
        get => _trades;
        private set => SetProperty(ref _trades, value);
    }

    public IReadOnlyList<ImportDiagnosticItem> Diagnostics
    {
        get => _diagnostics;
        private set
        {
            if (SetProperty(ref _diagnostics, value.OrderByDescending(d => d.Severity == "Error").ToArray()))
            {
                OnPropertyChanged(nameof(HasDiagnostics));
            }
        }
    }

    public bool HasDiagnostics => Diagnostics.Count > 0;

    public string? ImportSuccessMessage
    {
        get => _importSuccessMessage;
        private set => SetProperty(ref _importSuccessMessage, value);
    }

    public string? ImportErrorMessage
    {
        get => _importErrorMessage;
        private set => SetProperty(ref _importErrorMessage, value);
    }

    public string? ImportResultStatus
    {
        get => _importResultStatus;
        private set
        {
            if (SetProperty(ref _importResultStatus, value))
            {
                OnPropertyChanged(nameof(HasImportResult));
                OnPropertyChanged(nameof(ShowConfirmationSection));
            }
        }
    }

    public int ImportedTradeCount
    {
        get => _importedTradeCount;
        private set => SetProperty(ref _importedTradeCount, value);
    }

    public int SkippedDuplicateTradeCount
    {
        get => _skippedDuplicateTradeCount;
        private set => SetProperty(ref _skippedDuplicateTradeCount, value);
    }

    public int CreatedInstrumentCount
    {
        get => _createdInstrumentCount;
        private set => SetProperty(ref _createdInstrumentCount, value);
    }

    public bool IsBusy =>
        _isLoadingAccounts ||
        Phase is ImportWorkflowPhase.AnalyzingFile or
            ImportWorkflowPhase.PreparingPreview or
            ImportWorkflowPhase.Importing;

    public bool HasAnalysis => AnalysisSummary is not null;

    public bool HasPreview => PreviewSummary is not null || TopstepPreview is not null;

    public bool HasImportResult => ImportResultStatus is not null;

    public bool ShowConfirmationSection => HasPreview || HasImportResult;

    public IAsyncRelayCommand SelectCsvCommand { get; }

    public IAsyncRelayCommand BuildPreviewCommand { get; }

    public IAsyncRelayCommand ConfirmImportCommand { get; }

    public void ResetTransientState(bool preserveSelectedAccount = false)
    {
        SelectCsvCommand.Cancel();
        SelectFillsCommand.Cancel();
        SelectCashHistoryCommand.Cancel();
        BuildPreviewCommand.Cancel();
        ConfirmImportCommand.Cancel();
        _workflowVersion++;
        _previewVersion++;
        if (!preserveSelectedAccount) SelectedAccount = null;
        ClearAnalysis();
        Phase = ImportWorkflowPhase.Idle;
    }

    private bool CanSelectCsv() => !_disposed && SelectedSource is not null && !IsBusy && Volatile.Read(ref _isImportSubmissionInProgress) == 0;

    private bool CanBuildPreview() =>
        !_disposed && AccountErrorMessage is null && !IsBusy &&
        Volatile.Read(ref _isImportSubmissionInProgress) == 0 &&
        SelectedAccount is not null &&
        (IsTopstep ? _topstepParse?.IsCompleteInputValid == true && _topstepOpenRead is not null :
        _parseResult is not null && MissingSource is null &&
        (_reconstruction?.IsEligibleForAutomaticImport == true ||
         _parseResult.IsCompleteInputValid && _costFills is not null && _costCash is not null));

    private bool CanConfirmImport() =>
        !_disposed && AccountErrorMessage is null && !IsBusy &&
        Volatile.Read(ref _isImportSubmissionInProgress) == 0 &&
        Phase == ImportWorkflowPhase.PreviewReady &&
        (IsTopstep ? _topstepPreview?.Impact : _preview?.Impact) is { Blocked: false, Unchanged: false } &&
        (IsTopstep ? !_topstepReviewStale && _topstepPreview?.IsEligibleForReview == true :
        _preview?.IsReadyForConfirmation == true &&
        SelectedAccount is not null &&
        _reconstruction is not null &&
        _instrumentResolution is not null);

    private async Task SelectCsvAsync(CancellationToken cancellationToken)
    {
        if (!CanSelectCsv()) return;
        ImportCsvFormat selectedFormat = SelectedSource!.Format;
        TradovateCsvFileSelection? selection;
        try
        {
            selection = _filePicker.Pick();
        }
        catch
        {
            WorkflowErrorMessage = "The CSV picker or selected file could not be opened. Check file access and choose the CSV again.";
            Phase = ImportWorkflowPhase.Failed;
            return;
        }

        if (selection is null)
        {
            return;
        }

        long version = ++_workflowVersion;
        _previewVersion++;
        ConfirmImportCommand.Cancel();
        ClearAnalysis();
        ReconcileSelectedAccount();
        SelectedFileName = selection.FileName;
        Phase = ImportWorkflowPhase.AnalyzingFile;
        try
        {
            await using (selection)
            {
                using var buffer = await CsvImportLimits.ReadSnapshotAsync(selection.Content, cancellationToken);
                ImportCsvFormatResult format = await Task.Run(() => _formatDetector.DetectAsync(buffer, cancellationToken), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (version != _workflowVersion) return;
                buffer.Position = 0;
                if (format.Format == ImportCsvFormat.Unknown || format.Format != selectedFormat)
                {
                    WorkflowErrorMessage = format.Format == ImportCsvFormat.Unknown
                        ? $"CSV_FORMAT_UNSUPPORTED: Select a valid {SelectedSource!.Name} CSV. {format.Message}" +
                        (format.SourceLineNumber is { } line ? $" Header starts at line {line}." : "")
                        : $"CSV_SOURCE_MISMATCH: This file does not match {SelectedSource!.Name}. Choose the correct source, then select its CSV.";
                    Phase = ImportWorkflowPhase.Blocked;
                    return;
                }
                SourceFormat = selectedFormat;
                if (IsTopstep)
                {
                    _accountsLoaded = false;
                    await EnsureLoadedAsync();
                    await AnalyzeTopstepAsync(selection, buffer, version, cancellationToken);
                    return;
                }
                var parseResult = await Task.Run(() => _csvParser.ParseAsync(buffer, cancellationToken), cancellationToken);
                var reconstruction = await Task.Run(() => _executionReconstructor.Reconstruct(parseResult, cancellationToken), cancellationToken);
                var resolution = await Task.Run(() => _instrumentResolver.ResolveAsync(reconstruction, cancellationToken), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (version != _workflowVersion)
                {
                    return;
                }

                _parseResult = parseResult;
                _performanceAnalysis = (reconstruction, resolution);
                _reconstruction = reconstruction;
                _instrumentResolution = resolution;
                AnalysisSummary = new ImportAnalysisSummary(
                    parseResult.SourceRecordCount,
                    parseResult.ValidRecordCount,
                    parseResult.RejectedRecordCount,
                    reconstruction.UniqueBuyFillCount,
                    reconstruction.UniqueSellFillCount,
                    reconstruction.Candidates.Count,
                    resolution.CanonicalInstrumentResolutions.Count,
                    resolution.CanonicalInstrumentResolutions.Count(item =>
                        item.Status == TradovateInstrumentResolutionStatus.ExistingInstrument),
                    resolution.CanonicalInstrumentResolutions.Count(item =>
                        item.Status == TradovateInstrumentResolutionStatus.ProposedCreation));
                Instruments = resolution.CanonicalInstrumentResolutions
                    .OrderBy(item => item.CanonicalSymbol, StringComparer.Ordinal)
                    .Select(ToInstrumentItem)
                    .ToArray();
                _analysisDiagnostics = BuildAnalysisDiagnostics(
                    parseResult,
                    reconstruction,
                    resolution);
                Diagnostics = _analysisDiagnostics;
                Phase = reconstruction.IsEligibleForAutomaticImport && resolution.IsReadyForPreview
                    ? ImportWorkflowPhase.FileAnalyzed
                    : resolution.Status == TradovateInstrumentResolutionOverallStatus.RequiresUserInput
                        ? ImportWorkflowPhase.RequiresUserInput
                        : ImportWorkflowPhase.Blocked;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (version == _workflowVersion)
            {
                ClearAnalysis();
                Phase = ImportWorkflowPhase.Idle;
            }
        }
        catch (CsvImportLimitException exception)
        {
            if (version == _workflowVersion)
            {
                ClearAnalysis();
                WorkflowErrorMessage = $"{CsvImportLimitException.DiagnosticCode}: {exception.Message}";
                Phase = ImportWorkflowPhase.Blocked;
            }
        }
        catch
        {
            if (version == _workflowVersion)
            {
                WorkflowErrorMessage = "The selected CSV could not be analyzed.";
                Phase = ImportWorkflowPhase.Failed;
            }
        }
    }

    private async Task BuildPreviewAsync(CancellationToken cancellationToken)
    {
        if (!CanBuildPreview())
        {
            return;
        }

        if (IsTopstep) { await BuildTopstepPreviewAsync(cancellationToken); return; }

        long version = _workflowVersion;
        long previewVersion = _previewVersion;
        Guid accountId = SelectedAccount!.Id;
        InvalidatePreview();
        ClearImportResult();
        WorkflowErrorMessage = null;
        Phase = ImportWorkflowPhase.PreparingPreview;
        string diagnosticStage = "SOURCE-ORDERING";
        try
        {
            var sources = GetCostSources();
            var parsed = _parseResult!;
            string file = SelectedFileName!;
            var reconstruction = sources is null && _performanceAnalysis is { } original ? original.Reconstruction :
                await Task.Run(() => _executionReconstructor.Reconstruct(parsed, cancellationToken, sources?.Fills), cancellationToken);
            diagnosticStage = "INSTRUMENTS";
            var resolution = await Task.Run(() => _instrumentResolver.ResolveAsync(reconstruction, cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (version != _workflowVersion ||
                previewVersion != _previewVersion ||
                SelectedAccount?.Id != accountId)
            {
                return;
            }

            _reconstruction = reconstruction;
            _instrumentResolution = resolution;
            diagnosticStage = "ANALYSIS-DISPLAY";
            RefreshAnalysisPresentation(resolution);
            if (!resolution.IsReadyForPreview)
            {
                Phase = resolution.Status ==
                    TradovateInstrumentResolutionOverallStatus.RequiresUserInput
                        ? ImportWorkflowPhase.RequiresUserInput
                        : ImportWorkflowPhase.Blocked;
                return;
            }

            diagnosticStage = "ACCOUNT-PREPARATION";
            TradovateImportPreparationResult preparation =
                await Task.Run(() => _preparationService.PrepareAsync(
                    reconstruction, resolution, accountId, cancellationToken, sources), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (version != _workflowVersion ||
                previewVersion != _previewVersion ||
                SelectedAccount?.Id != accountId)
            {
                return;
            }

            diagnosticStage = "PROJECTION";
            if (preparation.AccountSnapshot is { } reviewed && SelectedAccount != new ImportAccountOption(
                reviewed.TradingAccountId, reviewed.Name, reviewed.AccountType, reviewed.ProviderName,
                reviewed.ExternalAccountId, reviewed.Currency, reviewed.IsActive))
            {
                await RefreshAccountsAsync();
                if (version == _workflowVersion)
                    WorkflowErrorMessage = "Account details changed. Review the refreshed selection and rebuild preview.";
                return;
            }

            var (preview, presentation) = await Task.Run(async () =>
            {
                var built = _previewBuilder.Build(file, parsed, reconstruction, preparation, sources, cancellationToken);
                var reviewedPreview = await _importUseCase.ReviewAsync(built, preparation, cancellationToken);
                return (reviewedPreview, BuildReview(reviewedPreview, null));
            }, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (version != _workflowVersion || previewVersion != _previewVersion || SelectedAccount?.Id != accountId)
                return;
            if (sources is not null && preview.VerifiedCosts is { } costs)
                ShowVerifiedCosts(sources, costs, preparation.PreparedCandidates.Count(candidate => candidate.ClosedAtUtc.HasValue));
            var instruments = preview.Instruments.Select(ToInstrumentItem).ToArray();
            var diagnostics = preview.Diagnostics.Select(ToDiagnosticItem).ToArray();
            diagnosticStage = "PREVIEW-DISPLAY";
            PreviewSummary = preview.Summary;
            Instruments = instruments;
            Diagnostics = diagnostics;
            _preview = preview;
            Phase = preview.IsReadyForConfirmation
                ? ImportWorkflowPhase.PreviewReady
                : preparation.Status == TradovateImportPreparationStatus.RequiresUserInput
                    ? ImportWorkflowPhase.RequiresUserInput
                    : ImportWorkflowPhase.Blocked;
            PresentReview(presentation);
            NotifyCostSources();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (version == _workflowVersion && previewVersion == _previewVersion)
            {
                Phase = ImportWorkflowPhase.FileAnalyzed;
            }
        }
        catch (TradovateCostSourceException exception)
        {
            if (version != _workflowVersion || previewVersion != _previewVersion) return;
            InvalidatePreview();
            _costReconciliationFailed = _costFills is not null && _costCash is not null;
            NotifyCostSources();
            WorkflowErrorMessage = "COST_RECONCILIATION_BLOCKED: " + exception.Message;
            Phase = ImportWorkflowPhase.Blocked;
        }
        catch (Exception exception)
        {
            if (version == _workflowVersion && previewVersion == _previewVersion &&
                SelectedAccount?.Id == accountId)
            {
                InvalidatePreview();
                // Bounded, allowlisted code only: never expose exception messages, source data,
                // paths or account identity. WPF bindings can throw synchronously during publication.
                string category = exception switch
                {
                    ArgumentException => "ARGUMENT",
                    OverflowException => "OVERFLOW",
                    System.Data.Common.DbException => "DATABASE",
                    System.IO.IOException => "IO",
                    InvalidOperationException => "STATE",
                    _ => "UNEXPECTED",
                };
                WorkflowErrorMessage = "The import preview could not be built. No data was imported. " +
                    $"Report diagnostic TVP-{diagnosticStage}-{category} when requesting help.";
                Phase = ImportWorkflowPhase.Failed;
            }
        }
    }

    private async Task ConfirmImportAsync(CancellationToken cancellationToken)
    {
        if (IsTopstep) { await ConfirmTopstepImportAsync(cancellationToken); return; }
        if (!CanConfirmImport())
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _isImportSubmissionInProgress, 1, 0) != 0)
        {
            return;
        }

        try
        {
            ConfirmImportCommand.NotifyCanExecuteChanged();
            TradovateImportPreview preview = _preview!;
            ImportAccountOption account = SelectedAccount!;
            long workflowVersion = _workflowVersion;
            long previewVersion = _previewVersion;

            bool confirmed = _dialogService.Confirm(new ConfirmationDialogRequest(
                "Import Tradovate trades?",
                ReviewSummary + Environment.NewLine + ProposedSpecifications() +
                (_verifiedSources is null ? BuildConfirmationMessage(preview, account) :
                    $"Files: {preview.Summary.FileName}, {_fillsFileName}, {_cashFileName}{Environment.NewLine}" +
                    $"Account: {account.DisplayText}{Environment.NewLine}{VerifiedCostSummary}{Environment.NewLine}" +
                    "Import new Trades or update unknown costs on exact existing imported Trades? Conflicting known costs block the entire write."),
                "Import Trades",
                "Cancel",
                isDestructive: false));
            if (!confirmed || cancellationToken.IsCancellationRequested ||
                workflowVersion != _workflowVersion || previewVersion != _previewVersion || !ReferenceEquals(preview, _preview))
            {
                return;
            }

            ClearImportResult();
            Phase = ImportWorkflowPhase.Importing;
            TradovateImportResult result;
            try
            {
                result = await Task.Run(() => _importUseCase.ImportAsync(preview, cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (workflowVersion == _workflowVersion &&
                    previewVersion == _previewVersion &&
                    ReferenceEquals(preview, _preview))
                {
                    Phase = ImportWorkflowPhase.PreviewReady;
                }
                return;
            }
            catch
            {
                if (workflowVersion == _workflowVersion &&
                    previewVersion == _previewVersion)
                {
                    ImportErrorMessage = "Tradovate import could not be completed.";
                    Phase = ImportWorkflowPhase.PreviewReady;
                }
                return;
            }

            // Refresh retained data even if the user left Import while SQLite committed.
            bool refreshed = result.Status != TradovateImportStatus.Imported ||
                NotifyCommitted(ImportCommitted, new ImportCommittedEventArgs(result.ImportedTradeCount, result.CreatedInstrumentCount));
            if (workflowVersion != _workflowVersion || previewVersion != _previewVersion || !ReferenceEquals(preview, _preview))
                return;
            await HandleImportResultAsync(result, refreshed);
        }
        finally
        {
            Volatile.Write(ref _isImportSubmissionInProgress, 0);
            SelectCsvCommand.NotifyCanExecuteChanged();
            BuildPreviewCommand.NotifyCanExecuteChanged();
            ConfirmImportCommand.NotifyCanExecuteChanged();
        }
    }

    private const string RefreshWarning = " Some views could not refresh. Reopen them to see the saved changes.";

    private bool NotifyCommitted<T>(EventHandler<T>? handlers, T args) where T : EventArgs
    {
        bool refreshed = true;
        if (handlers is null) return true;
        foreach (EventHandler<T> handler in handlers.GetInvocationList())
        {
            try { handler(this, args); }
            catch { refreshed = false; }
        }
        return refreshed;
    }

    private async Task HandleImportResultAsync(TradovateImportResult result, bool refreshed)
    {
        switch (result.Status)
        {
            case TradovateImportStatus.Imported:
                ImportResultStatus = "Imported";
                ImportSuccessMessage = $"Tradovate import completed successfully. Existing Trades with costs updated: {result.UpdatedCostTradeCount}." +
                    (refreshed ? "" : RefreshWarning);
                ImportedTradeCount = result.ImportedTradeCount;
                UpdatedCostCount = result.UpdatedCostTradeCount;
                SetSavedTrades(result.ImportedTradeIds.Concat(_preview?.Impact?.Rows
                    .Where(c => c.Action == ImportAction.Enrich).Select(c => c.TradeId!.Value) ?? []).ToArray());
                SkippedDuplicateTradeCount = result.SkippedDuplicateTradeCount;
                CreatedInstrumentCount = result.CreatedInstrumentCount;
                ClearCompletedPreviewState();
                Phase = ImportWorkflowPhase.Completed;
                await History.RefreshAsync();
                break;
            case TradovateImportStatus.NoChanges:
                ImportResultStatus = "No changes";
                ImportSuccessMessage =
                    "No new trades were imported. All previewed broker executions were already imported.";
                SkippedDuplicateTradeCount = result.SkippedDuplicateTradeCount;
                ClearCompletedPreviewState();
                Phase = ImportWorkflowPhase.Completed;
                break;
            case TradovateImportStatus.Blocked:
                await HandleBlockedImportAsync(result);
                break;
            default:
                throw new InvalidOperationException(
                    $"Unsupported Tradovate import status: {result.Status}.");
        }
    }

    private async Task HandleBlockedImportAsync(TradovateImportResult result)
    {
        _preview = null;
        bool hadVerifiedCosts = _verifiedSources is not null;
        ResetCostVerification();
        _costReconciliationFailed = hadVerifiedCosts &&
            result.ConflictCode is "COST_RECONCILIATION_BLOCKED" or TradovateImportConflictCodes.ReferenceDataChanged;
        NotifyCostSources();
        string guidance = result.ConflictCode switch
        {
            TradovateImportConflictCodes.ReferenceDataChanged =>
                "Reference data changed after the preview. Rebuild the preview before trying again.",
            TradovateImportConflictCodes.TradingAccountNotFound =>
                "The selected Trading Account no longer exists. Select an Account and rebuild the preview.",
            TradovateImportConflictCodes.DeduplicationConflict =>
                "The import overlaps previously imported broker executions in a way that cannot be safely merged.",
            _ => result.Message ?? "The Tradovate import is blocked.",
        };
        if (result.ConflictCode == TradovateImportConflictCodes.TradingAccountNotFound)
        {
            long workflowVersion = _workflowVersion;
            SelectedAccount = null;
            await RefreshAccountsAfterStaleSelectionAsync();
            if (workflowVersion != _workflowVersion) return;
        }
        else
        {
            Phase = ImportWorkflowPhase.FileAnalyzed;
        }

        ImportErrorMessage = string.IsNullOrWhiteSpace(result.ConflictCode)
            ? guidance
            : $"{result.ConflictCode}: {guidance}";
    }

    private async Task RefreshAccountsAfterStaleSelectionAsync()
    {
        _accountsLoaded = false;
        await EnsureLoadedAsync();
    }

    private string ProposedSpecifications() => string.Concat(Instruments.Where(item => item.CreationNotice.Length > 0)
        .Select(item => $"{item.CanonicalSymbol} · {item.DisplayName} · {item.Exchange} · {item.Currency} · Tick {item.TickSize} / {item.TickValue}{Environment.NewLine}"));

    private static string BuildConfirmationMessage(
        TradovateImportPreview preview,
        ImportAccountOption account) =>
        $"File: {preview.Summary.FileName}{Environment.NewLine}" +
        $"Account: {account.DisplayText}{Environment.NewLine}" +
        $"Trades in preview: {preview.Summary.CandidateCount}{Environment.NewLine}" +
        $"New Instruments: {preview.Summary.ProposedInstrumentCount}{Environment.NewLine}" +
        $"Warnings: {preview.Summary.WarningCount}{Environment.NewLine}{Environment.NewLine}" +
        "Commission and fee values are not present in this Tradovate export. " +
        "Imported costs and Net P&L will remain unknown until supplied." +
        $"{Environment.NewLine}{Environment.NewLine}" +
        "The import is transactionally persisted and duplicate broker fills are detected automatically.";

    private void InvalidatePreview()
    {
        if (HasImportResult && HasPreview) ClearImportResult();
        ResetCostVerification();
        ClearTopstepPreview();
        _preview = null;
        PreviewSummary = null;
        Trades = [];
        Diagnostics = _analysisDiagnostics;
        if (_parseResult is not null && Phase != ImportWorkflowPhase.AnalyzingFile)
        {
            Phase = _reconstruction?.IsEligibleForAutomaticImport == true &&
                _instrumentResolution?.IsReadyForPreview == true
                    ? ImportWorkflowPhase.FileAnalyzed
                    : _instrumentResolution?.Status ==
                        TradovateInstrumentResolutionOverallStatus.RequiresUserInput
                        ? ImportWorkflowPhase.RequiresUserInput
                        : ImportWorkflowPhase.Blocked;
        }
    }

    private void ClearCompletedPreviewState()
    {
        ClearCostSources();
        ClearTopstepState();
        _workflowVersion++;
        _previewVersion++;
        _preview = null;
        _parseResult = null;
        _performanceAnalysis = null;
        _reconstruction = null;
        _instrumentResolution = null;
        _analysisDiagnostics = [];
        // Avoid SelectedAccount's change handler, which clears the completed result.
        SetProperty(ref _selectedAccount, null, nameof(SelectedAccount));
        SelectedFileName = null;
        AnalysisSummary = null;
        PreviewSummary = null;
        Instruments = [];
        Trades = [];
        Diagnostics = [];
        AccountErrorMessage = null;
        WorkflowErrorMessage = null;
        BuildPreviewCommand.NotifyCanExecuteChanged();
        ConfirmImportCommand.NotifyCanExecuteChanged();
    }

    private void ClearAnalysis()
    {
        ClearCostSources();
        ClearTopstepState();
        _parseResult = null;
        _performanceAnalysis = null;
        _reconstruction = null;
        _instrumentResolution = null;
        _preview = null;
        _analysisDiagnostics = [];
        SelectedFileName = null;
        AnalysisSummary = null;
        PreviewSummary = null;
        Instruments = [];
        Trades = [];
        Diagnostics = [];
        WorkflowErrorMessage = null;
        ClearImportResult();
        BuildPreviewCommand.NotifyCanExecuteChanged();
        ConfirmImportCommand.NotifyCanExecuteChanged();
    }

    private void ClearImportResult()
    {
        SetSavedTrades([]);
        UpdatedCostCount = 0;
        ImportSuccessMessage = null;
        ImportErrorMessage = null;
        ImportResultStatus = null;
        ImportedTradeCount = 0;
        SkippedDuplicateTradeCount = 0;
        CreatedInstrumentCount = 0;
    }

    private void RefreshAnalysisPresentation(
        TradovateInstrumentResolutionResult resolution)
    {
        AnalysisSummary = new ImportAnalysisSummary(
            _parseResult!.SourceRecordCount,
            _parseResult.ValidRecordCount,
            _parseResult.RejectedRecordCount,
            _reconstruction!.UniqueBuyFillCount,
            _reconstruction.UniqueSellFillCount,
            _reconstruction.Candidates.Count,
            resolution.CanonicalInstrumentResolutions.Count,
            resolution.CanonicalInstrumentResolutions.Count(item =>
                item.Status == TradovateInstrumentResolutionStatus.ExistingInstrument),
            resolution.CanonicalInstrumentResolutions.Count(item =>
                item.Status == TradovateInstrumentResolutionStatus.ProposedCreation));
        Instruments = resolution.CanonicalInstrumentResolutions
            .OrderBy(item => item.CanonicalSymbol, StringComparer.Ordinal)
            .Select(ToInstrumentItem)
            .ToArray();
        _analysisDiagnostics = BuildAnalysisDiagnostics(
            _parseResult,
            _reconstruction,
            resolution);
        Diagnostics = _analysisDiagnostics;
    }

    private static ImportInstrumentItem ToInstrumentItem(
        TradovateCanonicalInstrumentResolution item)
    {
        TradovateInstrumentCreationProposal? proposal = item.CreationProposal;
        TradovateExistingInstrumentSnapshot? existing = item.ExistingInstrument;
        return new ImportInstrumentItem(
            item.CanonicalSymbol,
            string.Join(", ", item.SourceBrokerSymbols),
            ResolutionText(item.Status),
            item.Status == TradovateInstrumentResolutionStatus.ExistingInstrument
                ? item.IsExistingInstrumentActive == true ? "Active" : "Inactive"
                : string.Empty,
            existing?.DisplayName ?? proposal?.DisplayName ?? "—",
            (existing?.AssetClass ?? proposal?.AssetClass)?.ToString() ?? "—",
            existing?.Exchange ?? proposal?.Exchange ?? "—",
            existing?.Currency ?? proposal?.Currency ?? "—",
            FormatDecimal(existing?.TickSize ?? proposal?.TickSize ?? item.SourceTickSize),
            FormatDecimal(existing?.TickValue ?? proposal?.TickValue),
            item.Status == TradovateInstrumentResolutionStatus.ProposedCreation
                ? "Will be created only when the import is confirmed."
                : string.Empty,
            item.Status == TradovateInstrumentResolutionStatus.RequiresUserInput);
    }

    private static ImportInstrumentItem ToInstrumentItem(
        TradovateImportPreviewInstrumentItem item) =>
        new(
            item.CanonicalSymbol,
            string.Join(", ", item.SourceBrokerSymbols),
            ResolutionText(item.Status),
            item.Status == TradovateInstrumentResolutionStatus.ExistingInstrument
                ? item.IsExistingInstrumentActive == true ? "Active" : "Inactive"
                : string.Empty,
            item.DisplayName ?? "—",
            item.AssetClass ?? "—",
            item.Exchange ?? "—",
            item.Currency ?? "—",
            FormatDecimal(item.TickSize),
            FormatDecimal(item.TickValue),
            item.Status == TradovateInstrumentResolutionStatus.ProposedCreation
                ? "Will be created only when the import is confirmed."
                : string.Empty,
            item.Status == TradovateInstrumentResolutionStatus.RequiresUserInput);

    private static string ResolutionText(TradovateInstrumentResolutionStatus status) =>
        status switch
        {
            TradovateInstrumentResolutionStatus.ExistingInstrument => "Existing Instrument",
            TradovateInstrumentResolutionStatus.ProposedCreation => "New Instrument",
            TradovateInstrumentResolutionStatus.RequiresUserInput => "Requires input",
            _ => "Blocked",
        };

    private static string FormatDecimal(decimal? value) =>
        value?.ToString("G29", CultureInfo.InvariantCulture) ?? "—";

    private static ImportTradePreviewItem ToTradeItem(TradovateImportPreviewTradeItem item) =>
        new(
            item.CandidateIndex,
            $"{item.BrokerSymbol} → {item.CanonicalSymbol}",
            item.AccountName,
            item.Direction.ToString(),
            TradingTimestampFormatter.Format(item.OpenedAtNewYork, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            item.ClosedAtNewYork is { } closed
                ? TradingTimestampFormatter.Format(closed, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "Open",
            item.ExecutionCount,
            item.OpeningQuantity.ToString("G29", CultureInfo.InvariantCulture),
            item.WeightedAverageEntryPrice,
            item.WeightedAverageExitPrice,
            item.SourceReportedPnL?.ToString("G29", CultureInfo.InvariantCulture) ?? "—",
            $"Gross {FormatDecimal(item.CalculatedGross)} {item.Currency} · Gross − source {FormatDecimal(item.GrossDifference)}" +
                (item.Costs is null ? " · Costs and Net unknown" :
                    $" · Costs {FormatDecimal(item.Costs)} · Net {FormatDecimal(item.Net)} {item.Currency}"),
            item.InstrumentResolutionStatus == TradovateInstrumentResolutionStatus.ExistingInstrument
                ? "Existing"
                : "New proposal")
        {
            Executions = item.Executions,
            Records = item.Records,
            Timing = $"{item.OpenedAtNewYork.UtcDateTime:O} – {item.ClosedAtNewYork?.UtcDateTime:O} UTC · New York {item.OpenedAtNewYork:O} – {item.ClosedAtNewYork:O}"
        };

    private static IReadOnlyList<ImportDiagnosticItem> BuildAnalysisDiagnostics(
        TradovateCsvParseResult parse,
        TradovateExecutionReconstructionResult reconstruction,
        TradovateInstrumentResolutionResult resolution)
    {
        IEnumerable<ImportDiagnosticItem> csv = parse.Diagnostics.Select(item => new ImportDiagnosticItem(
            "CSV",
            item.Severity.ToString(),
            item.Code,
            item.Message,
            item.SourceLineNumber.HasValue ? $"Line {item.SourceLineNumber}" : null));
        IEnumerable<ImportDiagnosticItem> reconstructed = reconstruction.Diagnostics.Select(item => new ImportDiagnosticItem(
            "Reconstruction",
            item.Severity.ToString(),
            item.Code,
            item.Message,
            item.BrokerSymbol));
        IEnumerable<ImportDiagnosticItem> instruments = resolution.Diagnostics.Select(item => new ImportDiagnosticItem(
            "Instrument",
            item.Severity.ToString(),
            item.Code,
            item.Message,
            item.CanonicalSymbol ?? string.Join(", ", item.SourceBrokerSymbols)));
        return csv.Concat(reconstructed).Concat(instruments)
            .Distinct()
            .OrderBy(item => item.Stage, StringComparer.Ordinal)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ToArray();
    }

    private static ImportDiagnosticItem ToDiagnosticItem(
        TradovateImportPreviewDiagnostic item) =>
        new(
            item.Stage == TradovateImportPreviewDiagnosticStage.Csv ? "CSV" : item.Stage.ToString(),
            item.Severity.ToString(),
            item.Code,
            item.Message,
            item.Context);
}
