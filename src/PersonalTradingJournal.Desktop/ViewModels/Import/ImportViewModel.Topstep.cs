using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Topstep;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.Imports;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    // Separate from transient preview state and the existing Tradovate notification.
    public event EventHandler<EventArgs>? TopstepImportCommitted;
    private readonly IImportCsvFormatDetector _formatDetector;
    private readonly ITopstepCsvParser _topstepParser;
    private readonly ITopstepTradeCandidateReconstructor _topstepReconstructor;
    private readonly TopstepImportPreviewBuilder _topstepPreviewBuilder;
    private readonly ImportTopstepTradesUseCase _topstepImport;
    private ImportCsvFormat _sourceFormat;
    private TopstepCsvParseResult? _topstepParse;
    private TopstepImportPreview? _topstepPreview;
    private Func<Stream>? _topstepOpenRead;
    private bool _topstepReviewStale;
    private CancellationTokenSource? _topstepConfirmationCancellation;

    public IRelayCommand CancelOperationCommand { get; }
    public ImportCsvFormat SourceFormat
    {
        get => _sourceFormat;
        private set
        {
            SetProperty(ref _sourceFormat, value);
            OnPropertyChanged(nameof(IsTopstep));
            OnPropertyChanged(nameof(IsTradovate));
            OnPropertyChanged(nameof(CandidateLabel));
        }
    }
    public bool IsTopstep => SourceFormat == ImportCsvFormat.Topstep;
    public bool IsTradovate => SourceFormat == ImportCsvFormat.Tradovate;
    public string CandidateLabel => "TRADE CANDIDATES";
    public TopstepImportPreview? TopstepPreview => _topstepPreview;
    public IReadOnlyList<TopstepCandidatePresentation> TopstepCandidates { get; private set; } = [];
    public string TopstepTotals => _topstepPreview?.Summary.ReconciledTotals is { } totals
        ? $"Gross {Money(totals.CalculatedGross, totals.Currency)} · Fees {Money(totals.Fees, totals.Currency)} · Commissions {Money(totals.Commissions, totals.Currency)} · Net {Money(totals.Net, totals.Currency)}"
        : "Verified totals unavailable until all blocking errors are resolved.";

    private async Task AnalyzeTopstepAsync(TradovateCsvFileSelection selection, Stream source, long version, CancellationToken token)
    {
        TopstepCsvParseResult parse = await Task.Run(() => _topstepParser.ParseAsync(source, token), token);
        TopstepTradeReconstructionResult reconstruction = await Task.Run(() => _topstepReconstructor.Reconstruct(parse, token), token);
        token.ThrowIfCancellationRequested();
        if (version != _workflowVersion) return;
        _topstepParse = parse;
        _topstepOpenRead = selection.OpenRead;
        AnalysisSummary = new(parse.SourceRecordCount, parse.ValidRecordCount, parse.RejectedRecordCount, 0, 0,
            reconstruction.Candidates.Count, 0, 0, 0);
        _analysisDiagnostics = parse.Diagnostics.Select(d => new ImportDiagnosticItem("CSV", d.Severity.ToString(), d.Code, d.Message, $"Line {d.SourceLineNumber}"))
            .Concat(reconstruction.Diagnostics.Where(d => d.Severity == TopstepReconstructionDiagnosticSeverity.Error ||
                d.Code is not (TopstepReconstructionDiagnosticCodes.PositionBoundariesUnverified or
                    TopstepReconstructionDiagnosticCodes.PositionGroupingAmbiguous)).Select(d => new ImportDiagnosticItem("Reconstruction", d.Severity.ToString(), d.Code, d.Message,
                SourceLines(d.SourceReferences)))).ToArray();
        Diagnostics = _analysisDiagnostics;
        if (_topstepOpenRead is null) WorkflowErrorMessage = "Select this CSV again to enable source revalidation at confirmation.";
        Phase = reconstruction.CanUseRowCandidates ? ImportWorkflowPhase.FileAnalyzed : ImportWorkflowPhase.Blocked;
    }

    private async Task BuildTopstepPreviewAsync(CancellationToken token)
    {
        long workflow = _workflowVersion, version = _previewVersion;
        Guid account = SelectedAccount!.Id;
        Func<Stream> open = _topstepOpenRead!;
        string file = SelectedFileName!;
        ClearTopstepPreview();
        ClearImportResult();
        WorkflowErrorMessage = null;
        Phase = ImportWorkflowPhase.PreparingPreview;
        try
        {
            // Reopen the source, not rounded presentation values or a silently retained byte copy.
            await using Stream source = open();
            using var snapshot = await CsvImportLimits.ReadSnapshotAsync(source, token);
            ImportCsvFormatResult format = await Task.Run(() => _formatDetector.DetectAsync(snapshot, token), token);
            token.ThrowIfCancellationRequested();
            if (workflow != _workflowVersion || version != _previewVersion) return;
            if (format.Format != ImportCsvFormat.Topstep)
            {
                WorkflowErrorMessage = "CSV_FORMAT_CHANGED: The file no longer matches the selected TopstepX source. Select its current CSV again.";
                Phase = ImportWorkflowPhase.Blocked;
                return;
            }
            snapshot.Position = 0;
            TopstepImportPreview preview = await Task.Run(() => _topstepPreviewBuilder.BuildAsync(file, snapshot, account,
                TopstepCostInterpretation.SeparateReportedRoundTurnTotalsUsd, cancellationToken: token), token);
            token.ThrowIfCancellationRequested();
            if (workflow != _workflowVersion || version != _previewVersion || SelectedAccount?.Id != account) return;
            var presentation = await Task.Run(async () =>
            {
                preview = await _topstepImport.ReviewAsync(preview, token);
                return BuildReview(null, preview);
            }, token);
            token.ThrowIfCancellationRequested();
            if (workflow != _workflowVersion || version != _previewVersion || SelectedAccount?.Id != account) return;
            _topstepPreview = preview;
            AnalysisSummary = new(preview.Summary.SourceRowCount, preview.Summary.AcceptedRowCount, preview.Summary.RejectedRowCount, 0, 0,
                preview.Summary.ClosedRowCandidateCount, preview.Instruments.Count, preview.Summary.ExistingContractResolutionCount, preview.Summary.ProposedInstrumentCount);
            Instruments = preview.Instruments.Select(i => new ImportInstrumentItem(i.Identity?.CanonicalSymbol ?? i.SourceContract,
                i.SourceContract, i.Status.ToString(), i.ExistingInstrument is { } e ? e.IsActive ? "Active" : "Inactive" : "",
                i.ExistingInstrument?.DisplayName ?? i.CreationProposal?.DisplayName ?? "—",
                (i.ExistingInstrument?.AssetClass ?? i.CreationProposal?.AssetClass)?.ToString() ?? "—",
                i.ExistingInstrument?.Exchange ?? i.CreationProposal?.Exchange ?? "—", i.Pricing?.Currency ?? "—",
                FormatDecimal(i.ExistingInstrument?.TickSize ?? i.CreationProposal?.TickSize),
                FormatDecimal(i.ExistingInstrument?.TickValue ?? i.CreationProposal?.TickValue),
                i.CreationProposal is null ? "" : "Will be created only when the import is confirmed.", i.Status == TopstepInstrumentResolutionStatus.Blocked)).ToArray();
            Diagnostics = preview.Diagnostics.Select(d => new ImportDiagnosticItem(d.Stage.ToString(), d.Severity.ToString(), d.Code,
                d.RecoveryGuidance.StartsWith(d.Message, StringComparison.Ordinal) ? d.RecoveryGuidance : $"{d.Message} {d.RecoveryGuidance}", SourceLines(d.SourceReferences))).ToArray();
            NotifyTopstepPresentation();
            Phase = preview.IsEligibleForReview ? ImportWorkflowPhase.PreviewReady : ImportWorkflowPhase.Blocked;
            PresentReview(presentation);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (workflow == _workflowVersion && version == _previewVersion) Phase = ImportWorkflowPhase.FileAnalyzed;
        }
        catch (CsvImportLimitException exception)
        {
            if (workflow == _workflowVersion && version == _previewVersion)
            {
                WorkflowErrorMessage = $"{CsvImportLimitException.DiagnosticCode}: {exception.Message}";
                Phase = ImportWorkflowPhase.Blocked;
            }
        }
        catch
        {
            if (workflow == _workflowVersion && version == _previewVersion)
            {
                WorkflowErrorMessage = "TopstepX preview could not be built. Check file access, select the current CSV and retry.";
                Phase = ImportWorkflowPhase.Failed;
            }
        }
    }

    private async Task ConfirmTopstepImportAsync(CancellationToken token)
    {
        if (!CanConfirmImport() || Interlocked.CompareExchange(ref _isImportSubmissionInProgress, 1, 0) != 0) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        _topstepConfirmationCancellation = cancellation;
        token = cancellation.Token;
        long workflow = _workflowVersion, version = _previewVersion;
        TopstepImportPreview preview = _topstepPreview!;
        Func<Stream> open = _topstepOpenRead!;
        bool committed = false;
        try
        {
            ConfirmImportCommand.NotifyCanExecuteChanged();
            if (!_dialogService.Confirm(new ConfirmationDialogRequest("Confirm TopstepX import?",
                $"Account: {SelectedAccount!.DisplayText}\nFile: {preview.SourceIdentity.FileName}\nTrades: {preview.Candidates.Count}\n{TopstepTotals}\n{ReviewSummary}\n\nTopstepX Trades rows are imported individually. Exact duplicates are skipped.{InstrumentApprovalMessage(preview)}",
                "Import Trades", "Cancel", isDestructive: false))) return;
            token.ThrowIfCancellationRequested();
            if (workflow != _workflowVersion || version != _previewVersion) return;
            ClearImportResult();
            Phase = ImportWorkflowPhase.Importing;
            // The affirmative dialog approves its displayed specifications, not a checkbox or a retained decision.
            var confirmation = new TopstepImportConfirmation(preview.SnapshotFingerprint,
                preview.CreationProposals.Select(p => p.CanonicalSymbol).ToArray());
            await using Stream source = open();
            TopstepImportResult result = await Task.Run(() => _topstepImport.ImportAsync(preview, confirmation, preview.SourceIdentity.FileName, source, token), token);
            // The use case has advanced retained-data generations. Notify even if navigation
            // cancelled/cleared this presentation after the transaction actually committed.
            committed = result.Status == TopstepImportStatus.Imported;
            bool refreshed = !committed || NotifyCommitted(TopstepImportCommitted, EventArgs.Empty);
            if (workflow != _workflowVersion || version != _previewVersion) return;
            if (result.Status == TopstepImportStatus.Blocked)
            {
                _topstepReviewStale = true;
                ImportErrorMessage = $"{result.ConflictCode}: {result.Message} Rebuild Preview and review again; select another file/account if needed.";
                Phase = ImportWorkflowPhase.Blocked;
                return;
            }
            ImportResultStatus = result.Status == TopstepImportStatus.Imported ? "Imported" : "NoChanges";
            ImportSuccessMessage = result.Status == TopstepImportStatus.Imported
                ? "TopstepX import completed successfully." + (refreshed ? "" : RefreshWarning)
                : "No new Trades: every reviewed Trade row was already imported in this account.";
            ImportedTradeCount = result.ImportedTradeCount;
            SetSavedTrades(result.ImportedTradeIds);
            SkippedDuplicateTradeCount = result.SkippedDuplicateTradeCount;
            CreatedInstrumentCount = result.CreatedInstrumentCount;
            ClearCompletedPreviewState();
            Phase = ImportWorkflowPhase.Completed;
            if (committed) await History.RefreshAsync();
        }
        catch (Exception) when (committed)
        {
            if (workflow == _workflowVersion && version == _previewVersion)
            {
                Phase = ImportWorkflowPhase.Completed;
                ImportSuccessMessage = "TopstepX import saved." + RefreshWarning;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (workflow == _workflowVersion && version == _previewVersion)
            {
                ImportErrorMessage = "Import cancelled. The reviewed preview is retained; no partial import was saved.";
                Phase = ImportWorkflowPhase.PreviewReady;
            }
        }
        catch (CsvImportLimitException exception)
        {
            if (workflow == _workflowVersion && version == _previewVersion)
            {
                _topstepReviewStale = true;
                ImportErrorMessage = $"{CsvImportLimitException.DiagnosticCode}: {exception.Message}";
                Phase = ImportWorkflowPhase.Blocked;
            }
        }
        catch
        {
            if (workflow == _workflowVersion && version == _previewVersion)
            {
                ImportErrorMessage = "TopstepX import could not be completed. Check file access and retry or rebuild preview. No source contents are included in this message.";
                Phase = ImportWorkflowPhase.PreviewReady;
            }
        }
        finally
        {
            _topstepConfirmationCancellation = null;
            Volatile.Write(ref _isImportSubmissionInProgress, 0);
            SelectCsvCommand.NotifyCanExecuteChanged();
            BuildPreviewCommand.NotifyCanExecuteChanged();
            ConfirmImportCommand.NotifyCanExecuteChanged();
        }
    }

    private void ClearTopstepPreview()
    {
        ResetReview();
        _topstepPreview = null;
        _topstepReviewStale = false;
        TopstepCandidates = [];
        if (IsTopstep)
        {
            Instruments = [];
            Diagnostics = _analysisDiagnostics;
            if (Phase != ImportWorkflowPhase.AnalyzingFile) Phase = ImportWorkflowPhase.FileAnalyzed;
        }
        NotifyTopstepPresentation();
    }

    private void ClearTopstepState()
    {
        ClearTopstepPreview();
        _topstepParse = null;
        _topstepOpenRead = null;
        SourceFormat = ImportCsvFormat.Unknown;
    }

    private void NotifyTopstepPresentation()
    {
        OnPropertyChanged(nameof(TopstepPreview));
        OnPropertyChanged(nameof(TopstepCandidates));
        OnPropertyChanged(nameof(TopstepTotals));
        OnPropertyChanged(nameof(HasPreview));
        OnPropertyChanged(nameof(ShowConfirmationSection));
    }

    internal static string SourceLines(IReadOnlyList<TopstepSourceReference> rows) =>
        rows.Count == 0 ? "" : "Source lines: " + string.Join(", ", rows.Take(12).Select(r => r.SourceLineNumber).Distinct()) +
        (rows.Count > 12 ? $" … ({rows.Count} records)" : "");
    private static string Money(decimal value, string currency) => $"{value.ToString("G29", CultureInfo.CurrentCulture)} {currency}";
    private static string InstrumentApprovalMessage(TopstepImportPreview preview) => preview.CreationProposals.Count == 0
        ? ""
        : "\n\nConfirming also approves creation of these exact Instruments:\n" +
            string.Join("\n", preview.CreationProposals.Select(ProposalDescription));
    private static string ProposalDescription(TopstepInstrumentCreationProposal p) =>
        $"{p.CanonicalSymbol} · {p.DisplayName} · {p.AssetClass} · {p.Exchange} · {p.Currency} · Tick {p.TickSize:G29} / value {p.TickValue:G29} · Point value {p.PointValue:G29}. Evidence: {p.MetadataSource}";
}

public sealed class TopstepCandidatePresentation(TopstepPreviewCandidate candidate, ImportChange? change = null)
{
    public string Action => change?.Action.ToString() ?? "Unresolved";
    public string Detail => $"Record {Candidate.SourceRecordIndex} · Prices {Candidate.EntryPrice:G29} → {Candidate.ExitPrice:G29}\nUTC {Candidate.EnteredAtUtc:O} – {Candidate.ExitedAtUtc:O}\nNew York {NewYork(Candidate.EnteredAtUtc):O} – {NewYork(Candidate.ExitedAtUtc):O}\n{change?.Conflict}";
    private static DateTimeOffset NewYork(DateTimeOffset utc) =>
        PersonalTradingJournal.Application.Common.Time.TradingTimePolicy.ConvertUtcToTradingTime(utc);
    public TopstepPreviewCandidate Candidate { get; } = candidate;
    public string Identity => $"Source line {Candidate.SourceLineNumber} · {Candidate.ContractName} · {Candidate.Direction} · {Candidate.ResolutionState}";
    public string Quantity => $"Quantity: {Candidate.ClosedRowQuantity.ToString("G29", CultureInfo.CurrentCulture)}";
    public string Times => $"Entry UTC: {Candidate.EnteredAtUtc:yyyy-MM-dd HH:mm:ss} · Exit UTC: {Candidate.ExitedAtUtc:yyyy-MM-dd HH:mm:ss}";
    public string Prices => $"Entry: {Candidate.EntryPrice.ToString("F2", CultureInfo.CurrentCulture)} · Exit: {Candidate.ExitPrice.ToString("F2", CultureInfo.CurrentCulture)}";
    public string Economics => $"Reported Gross: {Candidate.ReportedGross:G29} · Fees: {Candidate.Fees:G29} · Commissions: {Candidate.Commissions:G29} · Verified Net: {Candidate.CalculatedNet?.ToString("G29", CultureInfo.CurrentCulture) ?? "—"} {Candidate.Currency ?? "(currency unverified)"}";
}
