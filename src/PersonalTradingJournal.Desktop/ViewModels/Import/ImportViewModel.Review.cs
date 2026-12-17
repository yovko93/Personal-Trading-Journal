using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Topstep;
using PersonalTradingJournal.Application.Imports.Tradovate;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    private const int PageSize = 20;
    private sealed record Row(int Index, IReadOnlyList<int> Records, string Contract, decimal? Gross,
        decimal? Net, string? Currency, ImportChange? Change);
    private Row[] _rows = [], _filtered = [];
    private int _page;
    private string _status = "All", _search = "";
    private string? _reviewSummary;
    private int _updatedCostCount;
    private IReadOnlyList<Guid> _savedIds = [];
    private int _savedIndex;

    public IReadOnlyList<string> ReviewStatuses { get; } = ["All", "New", "Duplicate", "Enrich", "Conflict"];
    public string ReviewStatus
    {
        get => _status;
        set { if (SetProperty(ref _status, value)) FilterReview(); }
    }
    public string ReviewSearch
    {
        get => _search;
        set { if (SetProperty(ref _search, value)) FilterReview(); }
    }
    public string? ReviewSummary
    {
        get => _reviewSummary;
        private set => SetProperty(ref _reviewSummary, value);
    }
    public string ReviewPage => _filtered.Length == 0 ? "No matching trades" :
        $"{_page * PageSize + 1}–{Math.Min((_page + 1) * PageSize, _filtered.Length)} of {_filtered.Length}";
    public IRelayCommand PreviousReviewPageCommand { get; }
    public IRelayCommand NextReviewPageCommand { get; }
    public int UpdatedCostCount { get => _updatedCostCount; private set => SetProperty(ref _updatedCostCount, value); }
    public string? MissingSource => _costSourceError is not null || (_costFills is null) != (_costCash is null)
        ? $"Select {(_costFills is null ? "Fills" : "Cash History")} or use Performance only." : null;
    public string? AccountCompatibility
    {
        get
        {
            if (SelectedSource?.Format == ImportCsvFormat.Topstep)
                return $"TopstepX requires provider Topstep and USD. Compatible accounts: {Compatible(a => IncompatibilityReason(a) is null)}";
            if (_costFills is not null || _costCash is not null)
            {
                string? id = _costFills?.FirstOrDefault()?.Account ?? _costCash?.FirstOrDefault()?.Account;
                return $"Verified costs require USD and the export's external ID. Matching accounts: {Compatible(a => a.Currency == "USD" && a.ExternalAccountId == id)}";
            }
            return null;
        }
    }

    private string Compatible(Func<ImportAccountOption, bool> predicate)
    {
        var names = Accounts.Where(predicate).Select(a => a.Name).Take(6).ToArray();
        return names.Length == 0 ? "none" : string.Join(", ", names.Take(5)) + (names.Length > 5 ? " …" : "");
    }

    private void FilterReview()
    {
        string filter = ReviewSearch.Trim();
        bool numeric = int.TryParse(filter, out int record);
        _filtered = _rows.Where(r => (ReviewStatus == "All" || r.Change?.Action.ToString() == ReviewStatus) &&
            (filter.Length == 0 || (numeric ? r.Records.Contains(record) :
                r.Contract.Contains(filter, StringComparison.OrdinalIgnoreCase)))).ToArray();
        ShowPage(0);
    }

    private void ShowPage(int page)
    {
        _page = Math.Clamp(page, 0, Math.Max(0, (_filtered.Length - 1) / PageSize));
        var rows = _filtered.Skip(_page * PageSize).Take(PageSize);
        Trades = _preview is { } tradovate ? rows.Select(row =>
            ToTradeItem(tradovate.Trades[row.Index]) with { Change = row.Change, Costs = tradovate.VerifiedCosts }).ToArray() : [];
        TopstepCandidates = _topstepPreview is { } topstep ? rows.Select(row =>
            new TopstepCandidatePresentation(topstep.Candidates[row.Index], row.Change)).ToArray() : [];
        OnPropertyChanged(nameof(TopstepCandidates));
        OnPropertyChanged(nameof(ReviewPage));
        PreviousReviewPageCommand.NotifyCanExecuteChanged();
        NextReviewPageCommand.NotifyCanExecuteChanged();
    }

    private void ResetReview()
    {
        ReviewSummary = null;
        _rows = _filtered = [];
        ReviewSearch = "";
        ReviewStatus = "All";
    }

    private sealed record ReviewPresentation(Row[] Candidates, string? Summary, ImportImpact? Impact);

    private static ReviewPresentation BuildReview(TradovateImportPreview? tradovate, TopstepImportPreview? topstep)
    {
        var impact = tradovate?.Impact ?? topstep?.Impact;
        var changes = impact?.Rows.ToDictionary(c => c.Record);
        var candidates = tradovate is not null
            ? tradovate.Trades.Select((t, i) => new Row(i, t.Records, t.BrokerSymbol, t.CalculatedGross,
                t.Net, t.Currency, changes?.GetValueOrDefault(t.Records.Min()))).ToArray()
            : topstep!.Candidates.Select((t, i) => new Row(i, [t.SourceRecordIndex], t.ContractName,
                t.CalculatedGross, t.CalculatedNet, t.Currency, changes?.GetValueOrDefault(t.SourceRecordIndex))).ToArray();
        if (impact is null) return new(candidates, null, null);
        var rows = impact.Rows;
        var enrich = rows.Where(c => c.Action == ImportAction.Enrich).ToArray();
        var conflicts = rows.Where(c => c.Action == ImportAction.Conflict).ToArray();
        var additions = candidates.Where(r => r.Change?.Action == ImportAction.New).ToArray();
        var start = tradovate?.Summary.PeriodStartNewYork?.ToUniversalTime() ?? topstep?.Candidates.Min(c => c.EnteredAtUtc);
        var end = tradovate?.Summary.PeriodEndNewYork?.ToUniversalTime() ?? topstep?.Candidates.Max(c => c.ExitedAtUtc);
        string mode = topstep is not null ? "TopstepX" : tradovate!.VerifiedCosts is null ? "Performance" : "Verified costs";
        int duplicates = rows.Count(c => c.Action == ImportAction.Duplicate);
        var changesToShow = new List<string> { $"New {additions.Length}" };
        if (duplicates > 0) changesToShow.Add($"Duplicate {duplicates}");
        if (enrich.Length > 0) changesToShow.Add($"Enrich {enrich.Length} ({enrich.Sum(c => c.AdditionalCosts):G29} USD)");
        if (conflicts.Length > 0) changesToShow.Add($"Conflict {conflicts.Length}");
        if (impact.Blocked || additions.Length != candidates.Length) changesToShow.Add($"File {Totals(candidates)}");
        if (impact.Blocked) changesToShow.Add("Entire import blocked");
        else if (additions.Length > 0) changesToShow.Add($"To add {Totals(additions)}");
        string summary = $"{mode} · {start:yyyy-MM-dd} – {end:yyyy-MM-dd} UTC\n" +
            string.Join(" · ", changesToShow) +
            (impact.HasOtherProvider ? "\nThis account has imports from another provider. Overlapping trades may count twice." : "");
        return new(candidates, summary, impact);
    }

    private void PresentReview(ReviewPresentation presentation)
    {
        _rows = _filtered = presentation.Candidates;
        ShowPage(0);
        if (presentation.Impact is not { } impact) return;
        ReviewSummary = $"{SelectedAccount?.DisplayText} · {presentation.Summary}";
        if (impact.Blocked)
        {
            var conflict = impact.Rows.First(c => c.Action == ImportAction.Conflict);
            ReviewStatus = "Conflict";
            string code = IsTopstep ? TopstepImportConflictCodes.SourceIdentityConflict :
                conflict.TradeId.HasValue ? "COST_RECONCILIATION_BLOCKED" : TradovateImportConflictCodes.DeduplicationConflict;
            ImportErrorMessage = $"{code}: {conflict.Conflict}";
            Phase = ImportWorkflowPhase.Blocked;
        }
        else if (impact.Unchanged)
        {
            ImportResultStatus = !IsTopstep ? "No changes" : "NoChanges";
            ImportSuccessMessage = "All reviewed trades already exist. Nothing to import.";
            SkippedDuplicateTradeCount = impact.Rows.Count;
            // Keep the read-only rows available for inspection, clear the completed destination.
            SetProperty(ref _selectedAccount, null, nameof(SelectedAccount));
            Phase = ImportWorkflowPhase.Completed;
        }
    }

    private static string Totals(Row[] rows)
    {
        if (rows.Length == 0) return "Gross 0";
        return string.Join(" / ", rows.GroupBy(r => r.Currency).Select(g =>
            $"Gross {g.Sum(r => r.Gross):G29} " + (g.All(r => r.Net.HasValue) ? $"· Net {g.Sum(r => r.Net):G29} " : "") + g.Key));
    }

    public Func<Guid, Task>? OpenSavedTradeAsync { get; set; }
    public IAsyncRelayCommand OpenSavedTradeCommand { get; }
    public IReadOnlyList<Guid> SavedTradeIds => _savedIds;
    public bool HasSavedTrades => _savedIds.Count != 0;
    public int SavedIndex { get => _savedIndex; set => SetProperty(ref _savedIndex, value); }

    private void SetSavedTrades(IReadOnlyList<Guid> ids)
    {
        _savedIds = ids;
        OnPropertyChanged(nameof(SavedTradeIds));
        OnPropertyChanged(nameof(HasSavedTrades));
        SavedIndex = ids.Count > 0 ? 0 : -1;
    }

    private Task OpenSavedAsync() =>
        SavedIndex >= 0 && SavedIndex < _savedIds.Count && OpenSavedTradeAsync is { } open
            ? open(_savedIds[SavedIndex]) : Task.CompletedTask;
}
