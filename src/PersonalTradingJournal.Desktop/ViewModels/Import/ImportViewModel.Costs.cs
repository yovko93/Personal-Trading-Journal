using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Desktop.Imports;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    private ITradovateCostCsvParser? _costCsvParser;
    private IReadOnlyList<TradovateCostFill>? _costFills;
    private IReadOnlyList<TradovateCashEntry>? _costCash;
    private TradovateCostSources? _selectedCostSources;
    private TradovateCostSources? _verifiedSources;
    private string? _costSourceError;
    private string? _fillsFileName;
    private string? _cashFileName;
    private string? _fillsFileError;
    private string? _cashFileError;
    private bool _costReconciliationFailed;
    private string? _verifiedCostSummary;
    private string? _verificationDetails;

    public IAsyncRelayCommand SelectFillsCommand { get; private set; } = null!;
    public IAsyncRelayCommand SelectCashHistoryCommand { get; private set; } = null!;
    public IRelayCommand ClearCostSourcesCommand { get; private set; } = null!;
    public ImportCostSourceRow FillsSource => DescribeCostSource("Fills", _fillsFileName, _fillsFileError, _costFills is not null);
    public ImportCostSourceRow CashHistorySource => DescribeCostSource("Cash History", _cashFileName, _cashFileError, _costCash is not null);
    public string? VerifiedCostSummary { get => _verifiedCostSummary; private set => SetProperty(ref _verifiedCostSummary, value); }
    public string? VerificationDetails { get => _verificationDetails; private set => SetProperty(ref _verificationDetails, value); }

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
        DiscardCostPair();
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
            var nextFills = _costFills;
            var nextCash = _costCash;
            await using (selection)
            {
                if (fills)
                    nextFills = await Task.Run(() => _costCsvParser!.ParseFillsAsync(selection.Content, token), token);
                else
                    nextCash = await Task.Run(() => _costCsvParser!.ParseCashAsync(selection.Content, token), token);
            }
            if (version != _workflowVersion) return;
            token.ThrowIfCancellationRequested();
            _costFills = nextFills;
            _costCash = nextCash;
            _costSourceError = null;
            WorkflowErrorMessage = null;
            if (_costFills is not null && _costCash is not null)
            {
                _selectedCostSources = new TradovateCostSources(_costFills, _costCash);
                SelectAccountFromFiles();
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

    private void DiscardCostPair()
    {
        _selectedCostSources = null;
        if (_accountSelectedFromFiles) SelectedAccount = null;
    }

    private void ClearCostSources()
    {
        DiscardCostPair();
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
        VerificationDetails = null;
        NotifyCostSources();
    }

    private void NotifyCostSources()
    {
        OnPropertyChanged(nameof(MissingSource));
        NotifyAccountCompatibility();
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
        if (ShowAccountLink)
            return new(label, fileName, "Pending · link account to verify");
        return new(label, fileName, "Pending · build preview to verify");
    }

    private TradovateCostSources? GetCostSources()
    {
        if (_costSourceError is not null) throw new TradovateCostSourceException(_costSourceError);
        if (_costFills is null && _costCash is null) return null;
        return _selectedCostSources ?? throw new TradovateCostSourceException(
            "Select both Fills and Cash History for verified costs, or explicitly use Performance only with unknown Net.");
    }

    private void ShowVerifiedCosts(TradovateCostSources sources, TradovateVerifiedCosts costs, int closedTradeCount)
    {
        _verifiedSources = sources;
        var summary = FormattableString.Invariant($"File total · {closedTradeCount} closed {(closedTradeCount == 1 ? "trade" : "trades")} · Net {costs.Net:N2} USD") +
            Environment.NewLine + FormattableString.Invariant($"Gross {costs.Gross:N2} USD  ·  Costs {costs.Costs:N2} USD");
        if (costs.ExcludedFills.Count > 0) summary += Environment.NewLine + ExcludedFillsNotice(costs);
        VerifiedCostSummary = summary;

        var details = new List<string>
        {
            FormattableString.Invariant($"{costs.Start:yyyy-MM-dd} – {costs.End:yyyy-MM-dd} · Display clock {(costs.UsesFixedOffsetDisplay ? "UTC+02:00" : "Europe/Sofia")} · Saved in UTC")
        };
        if (costs.FundingTransactionId is not null)
            details.Add(FormattableString.Invariant($"Opening funding +{costs.FundingTotal:N2} USD · {costs.FundingTimestamp:yyyy-MM-dd HH:mm:ss} · ID {costs.FundingTransactionId}"));
        if (costs.ManualAdjustmentCount > 0)
            details.Add(FormattableString.Invariant($"Manual adjustments ({costs.ManualAdjustmentCount}) · {costs.ManualAdjustmentTotal:N2} USD"));
        if (costs.FundingTransactionId is not null || costs.ManualAdjustmentCount > 0)
        {
            details.Add("Funding and adjustments are excluded from trade P&L and account balance.");
            details.Add(FormattableString.Invariant($"Cash movement {costs.TotalCashMovement:N2} USD · Ending balance {costs.EndingCashBalance:N2} USD"));
        }
        foreach (var day in costs.ExcludedFills)
            details.Add(FormattableString.Invariant($"{day.Date:yyyy-MM-dd} · {day.Count} fills excluded · {day.Commission:N2} USD commission"));
        VerificationDetails = string.Join(Environment.NewLine, details);
    }

    private static string ExcludedFillsNotice(TradovateVerifiedCosts costs)
    {
        int count = costs.ExcludedFills.Sum(d => d.Count);
        return FormattableString.Invariant($"Excluded {count} {(count == 1 ? "fill" : "fills")} and {costs.ExcludedFills.Sum(d => d.Commission):N2} USD in commissions.");
    }
}

public sealed record ImportCostSourceRow(string Label, string? FileName, string Status,
    bool IsVerified = false, bool IsError = false)
{
    public string ActionLabel => $"{(FileName is null ? "Select" : "Replace")} {Label}";
    public string Announcement => FileName is null ? $"{Label}. {Status}" : $"{Label}, {FileName}. {Status}";
}
