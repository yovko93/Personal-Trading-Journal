using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Desktop.Imports;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    private ITradovateCostCsvParser? _costCsvParser;
    private IReadOnlyList<TradovateCostFill>? _costFills;
    private IReadOnlyList<TradovateCashEntry>? _costCash;
    private TradovateCostSources? _verifiedSources;
    private string? _costSourceError;
    private string? _fillsFileName;
    private string? _cashFileName;
    private string? _fillsFileError;
    private string? _cashFileError;
    private bool _costReconciliationFailed;
    private string? _verifiedCostSummary;

    public IAsyncRelayCommand SelectFillsCommand { get; private set; } = null!;
    public IAsyncRelayCommand SelectCashHistoryCommand { get; private set; } = null!;
    public IRelayCommand ClearCostSourcesCommand { get; private set; } = null!;
    public ImportCostSourceRow FillsSource => DescribeCostSource("Fills", _fillsFileName, _fillsFileError, _costFills is not null);
    public ImportCostSourceRow CashHistorySource => DescribeCostSource("Cash History", _cashFileName, _cashFileError, _costCash is not null);
    public string? VerifiedCostSummary { get => _verifiedCostSummary; private set => SetProperty(ref _verifiedCostSummary, value); }

    private bool CanSelectCosts() => !_disposed && _costCsvParser is not null && !IsBusy && !IsTopstep &&
        _parseResult is not null && Volatile.Read(ref _isImportSubmissionInProgress) == 0;

    private async Task SelectCostsAsync(bool fills, CancellationToken token)
    {
        if (!CanSelectCosts()) return;
        TradovateCsvFileSelection? selection;
        try { selection = _filePicker.Pick(); }
        catch
        {
            WorkflowErrorMessage = "The supporting CSV picker could not be opened. Existing source selection is unchanged.";
            return;
        }
        if (selection is null) return;
        long version = _workflowVersion;
        _previewVersion++;
        RestorePerformanceAnalysis();
        InvalidatePreview();
        // An attempted replacement invalidates that source even if parsing fails.
        // Successfully selecting the other export must never resurrect the old one.
        if (fills)
        {
            _costFills = null;
            _fillsFileName = selection.FileName;
            _fillsFileError = null;
        }
        else
        {
            _costCash = null;
            _cashFileName = selection.FileName;
            _cashFileError = null;
        }
        _costSourceError = "Cost source selection is incomplete. Reselect both supporting exports or explicitly use Performance only.";
        Phase = ImportWorkflowPhase.AnalyzingFile;
        NotifyCostSources();
        try
        {
            await using (selection)
            {
                if (fills)
                {
                    var parsed = await Task.Run(() => _costCsvParser!.ParseFillsAsync(selection.Content, token), token);
                    if (version != _workflowVersion) return;
                    _costFills = parsed;
                }
                else
                {
                    var parsed = await Task.Run(() => _costCsvParser!.ParseCashAsync(selection.Content, token), token);
                    if (version != _workflowVersion) return;
                    _costCash = parsed;
                }
                _costSourceError = null;
                WorkflowErrorMessage = null;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (version == _workflowVersion)
                SetCostFileError(fills, "Reading cancelled. Replace the file.");
        }
        catch (Exception error)
        {
            if (version != _workflowVersion) return;
            _costSourceError = error is TradovateCostSourceException ? error.Message :
                "Supporting CSV could not be read within the import limits. Reselect a complete valid export.";
            SetCostFileError(fills, _costSourceError);
            WorkflowErrorMessage = _costSourceError;
        }
        finally
        {
            if (version == _workflowVersion)
            {
                Phase = ImportWorkflowPhase.FileAnalyzed;
                NotifyCostSources();
            }
        }
    }

    private void RestorePerformanceAnalysis()
    {
        if (_performanceAnalysis is not { } original) return;
        _reconstruction = original.Reconstruction;
        _instrumentResolution = original.Resolution;
        RefreshAnalysisPresentation(original.Resolution);
    }

    private void ClearCostSources()
    {
        _costFills = null;
        _costCash = null;
        _costSourceError = null;
        _fillsFileName = null;
        _cashFileName = null;
        _fillsFileError = null;
        _cashFileError = null;
        ResetCostVerification();
    }

    private void SetCostFileError(bool fills, string message)
    {
        if (fills) _fillsFileError = message;
        else _cashFileError = message;
    }

    private void ResetCostVerification()
    {
        _verifiedSources = null;
        _costReconciliationFailed = false;
        VerifiedCostSummary = null;
        NotifyCostSources();
    }

    private void NotifyCostSources()
    {
        OnPropertyChanged(nameof(MissingSource));
        OnPropertyChanged(nameof(AccountCompatibility));
        BuildPreviewCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(FillsSource));
        OnPropertyChanged(nameof(CashHistorySource));
    }

    private ImportCostSourceRow DescribeCostSource(string label, string? fileName, string? fileError, bool parsed)
    {
        if (fileName is null) return new(label, null, "No file selected");
        if (fileError is not null) return new(label, fileName, fileError, IsError: true);
        if (!parsed) return new(label, fileName, "Reading CSV…");
        if (_costReconciliationFailed)
            return new(label, fileName, "Reconciliation failed. Check the error below.", IsError: true);
        if (_verifiedSources is not null && _preview?.IsReadyForConfirmation == true)
            return new(label, fileName, "Verified", IsVerified: true);
        if (_costFills is null || _costCash is null)
            return new(label, fileName, "Pending · select the other export");
        if (SelectedAccount is null)
            return new(label, fileName, "Pending · select an Account");
        return new(label, fileName, "Pending · build preview to verify");
    }

    private TradovateCostSources? GetCostSources()
    {
        if (_costSourceError is not null) throw new TradovateCostSourceException(_costSourceError);
        if (_costFills is null && _costCash is null) return null;
        if (_costFills is null || _costCash is null)
            throw new TradovateCostSourceException("Select both Fills and Cash History for verified costs, or explicitly use Performance only with unknown Net.");
        return new TradovateCostSources(_costFills, _costCash);
    }

    private void ShowVerifiedCosts(TradovateCostSources sources, TradovateVerifiedCosts costs, int closedTradeCount)
    {
        _verifiedSources = sources;
        string trading = FormattableString.Invariant($"Verified USD · {costs.Start:yyyy-MM-dd}–{costs.End:yyyy-MM-dd} · Gross {costs.Gross:N2} · Costs {costs.Costs:N2} · Trade Net {costs.Net:N2} for {closedTradeCount} reported closed {(closedTradeCount == 1 ? "Trade" : "Trades")}.");
        string cash = costs.ManualAdjustmentCount == 0 ? string.Empty : Environment.NewLine +
            FormattableString.Invariant($"Manual Adjustment ({costs.ManualAdjustmentCount}): {costs.ManualAdjustmentTotal:N2} USD · Total cash movement {costs.TotalCashMovement:N2} USD. Adjustments are shown for reconciliation only and are excluded from Trades and Account Current Balance.");
        string funding = costs.FundingTransactionId is null ? string.Empty : Environment.NewLine +
            FormattableString.Invariant($"Opening Fund Transaction {costs.FundingTransactionId} at {costs.FundingTimestamp:yyyy-MM-dd HH:mm:ss} (source display): +{costs.FundingTotal:N2} USD · Total cash movement {costs.TotalCashMovement:N2} USD · Ending cash balance {costs.EndingCashBalance:N2} USD. Funding is reconciliation only: excluded from Trade Gross/Net, commissions, execution costs and payouts. Account Current Balance and starting capital remain unchanged; funding is not added again.");
        string clock = Environment.NewLine + (costs.UsesFixedOffsetDisplay
            ? "Fills display uses UTC+02:00 throughout this export."
            : "Fills display agrees with Europe/Sofia throughout this export.") +
            " Trade times use the matched Fills UTC instants.";
        string excluded = costs.ExcludedFills.Count == 0 ? string.Empty : Environment.NewLine +
            string.Join(Environment.NewLine, costs.ExcludedFills.Select(day => FormattableString.Invariant(
                $"Excluded Fills on {day.Date:yyyy-MM-dd}: {day.Count} · Fills-column commission {day.Commission:N2} USD."))) +
            Environment.NewLine + "The supplied Performance and Cash History reports show no activity on those dates. These fills and commissions are outside the verified Trade totals.";
        VerifiedCostSummary = trading + excluded + cash + funding + clock + Environment.NewLine +
            "Existing imports keep their saved timestamps and precision. Eligible Trades receive unknown costs only; conflicts block import.";
    }
}

public sealed record ImportCostSourceRow(string Label, string? FileName, string Status,
    bool IsVerified = false, bool IsError = false)
{
    public string ActionLabel => $"{(FileName is null ? "Select" : "Replace")} {Label}";
    public string Announcement => FileName is null ? $"{Label}. {Status}" : $"{Label}, {FileName}. {Status}";
}
