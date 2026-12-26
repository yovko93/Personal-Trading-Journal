using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Domain.Rules;
using PersonalTradingJournal.Application.TradingPlans;

namespace PersonalTradingJournal.Desktop.ViewModels.DailyReview;

/// <summary>Local browsing plus explicit-only generation through the validated atomic-save boundary.</summary>
public sealed class DailyReviewViewModel : ObservableObject
{
    private readonly IDailyReviewEvidenceReader _reader;
    private readonly ICoachingAnalysisRepository _history;
    private readonly ITradingAccountReader _accounts;
    private readonly IDialogService _dialogs;
    private readonly TimeProvider _clock;
    private CancellationTokenSource? _read, _detailRead;
    private long _generation, _detailGeneration;
    private bool _active, _loading, _deleting;
    private DateTime? _date;
    private ReviewAccount _account = new(null, "All accounts");
    private int _page = 1;
    private CoachingAnalysisHistoryPage? _historyPage;
    private IReadOnlyList<ReviewAccount> _liveAccounts = [];
    private IReadOnlyList<ReviewAccount> _historicalAccounts = [];
    private HistoricalCoachingAccountPage? _scopePage;
    private int _historicalPage = 1;
    private CancellationTokenSource? _scopeRead;
    private long _scopeGeneration;
    private bool _scopeLoading;
    private readonly GenerateAndSaveCoachingService? _generator;
    private CancellationTokenSource? _generationRequest;
    private long _requestVersion;
    private bool _generating;
    private readonly ICoachingCredentials? _credentials;
    public bool NeedsAiConfiguration { get; private set; }
    public Action? OpenAiSettings { get; set; }
    public IRelayCommand AssessDayCommand { get; }
    public IRelayCommand ConfigureAiCommand { get; }
    public string ScopeHeading => SelectedDate is { } date
        ? $"{date:dd MMM yyyy} · New York · {SelectedAccount.Label}" : "Select a New York date";
    public string ProviderSummary => (_credentials as ICoachingConfiguration)?.SelectedProvider switch
    {
        CoachingProviderKind.Groq => "Only Generate sends this scope's Trade facts and Journal text and saved preparation to Groq.",
        CoachingProviderKind.Unavailable => "Choose an AI provider in Settings before generating. Nothing is sent automatically.",
        _ => "Only Generate sends this scope's Trade facts and Journal text and saved preparation to OpenAI.",
    };
    public string ProviderDisclosure => (_credentials as ICoachingConfiguration)?.SelectedProvider switch
    {
        CoachingProviderKind.Groq => "Generate sends the selected Trade facts and Journal text to Groq. No chart images are sent. Groq Free tier has limits; usage may be billed if your account is upgraded. Only an explicit click sends a request. Cancelling locally may not prevent charges.",
        CoachingProviderKind.Unavailable => "AI provider configuration cannot be read. Choose a provider in Settings before generating. No fallback provider will be used.",
        _ => "Generate sends the selected Trade facts and Journal text to OpenAI and may incur usage charges. No chart images are sent. Only an explicit click sends a request. Cancelling locally may not prevent charges.",
    };

    public DailyReviewViewModel(IDailyReviewEvidenceReader reader, ICoachingAnalysisRepository history,
        ITradingAccountReader accounts, IDialogService dialogs, TimeProvider clock,
        GenerateAndSaveCoachingService? generator = null, ICoachingCredentials? credentials = null,
        IManualReviewService? manualReviews = null, IReviewClipboard? clipboard = null,
        IRuleAssessmentDialog? ruleAssessments = null)
    {
        _reader = reader; _history = history; _accounts = accounts; _dialogs = dialogs; _clock = clock;
        _generator = generator;
        _credentials = credentials;
        if (manualReviews is not null)
            Manual = new(manualReviews, ManualReviewKind.Daily,
                () => SelectedDate is { } d && !SelectedAccount.IsHistorical ? new(ManualReviewKind.Daily, DateOnly.FromDateTime(d), SelectedAccount.Id, SelectedAccount.Label) : null,
                dialogs, clipboard ?? new Views.DailyReview.WpfReviewClipboard(), OnManualSavedAsync);
        ToggleDayDetailsCommand = new RelayCommand(() => ToggleSection(DaySection.Details));
        ToggleReportsCommand = new RelayCommand(() => ToggleSection(DaySection.Reports));
        bool CanAssess() => ruleAssessments is not null && _active && !IsLoading && !_generating && !_deleting &&
            SelectedDate.HasValue && !SelectedAccount.IsHistorical && Current is not null;
        AssessDayCommand = new RelayCommand(() =>
        {
            if (!CanAssess() || SelectedDate is not DateTime day) return;
            var scope = SelectedAccount.Id is Guid id ? TradingRuleAccountScope.ForAccount(id) : TradingRuleAccountScope.AllAccounts;
            ruleAssessments!.ShowTarget(TradingRuleAssessmentTarget.ForNewYorkDay(DateOnly.FromDateTime(day), scope));
        }, CanAssess);
        ConfigureAiCommand = new RelayCommand(() => OpenAiSettings?.Invoke());
        OpenPreparationCommand = new AsyncRelayCommand<ReviewPlanRevision>(async p =>
        {
            if (p is null || IsLoading || _deleting || OpenPreparationAsync is null) return;
            try { if (!await OpenPreparationAsync(p)) CurrentError = "The exact Ready revision could not be opened or navigation was cancelled. Saved preparation is unchanged."; }
            catch (Exception) { CurrentError = "Preparation navigation failed. Saved evidence and editor input are unchanged."; }
            Notify();
        });
        GenerateCommand = new AsyncRelayCommand(GenerateAsync, CanGenerate);
        CancelGenerationCommand = new RelayCommand(CancelGeneration, () => IsGenerating && _generationRequest?.IsCancellationRequested == false);
        _date = Today.ToDateTime(TimeOnly.MinValue);
        RefreshCommand = new AsyncRelayCommand(() => StartLoadAsync(false), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        TodayCommand = new RelayCommand(() => SelectedDate = Today.ToDateTime(TimeOnly.MinValue));
        CancelLoadCommand = new RelayCommand(() =>
        {
            CancelLoad(); DetailMessage = "Loading cancelled. Refresh to load the selected day."; Notify();
        }, () => IsLoading);
        PreviousCommand = new AsyncRelayCommand(() => ChangePageAsync(-1), () => !IsLoading && _historyPage?.HasPrevious == true);
        NextCommand = new AsyncRelayCommand(() => ChangePageAsync(1), () => !IsLoading && _historyPage?.HasNext == true);
        PreviousHistoricalAccountsCommand = new AsyncRelayCommand(() => ChangeScopePageAsync(-1),
            () => !IsLoading && !_scopeLoading && _scopePage?.HasPrevious == true);
        NextHistoricalAccountsCommand = new AsyncRelayCommand(() => ChangeScopePageAsync(1),
            () => !IsLoading && !_scopeLoading && _scopePage?.HasNext == true);
        OpenAnalysisCommand = new AsyncRelayCommand<ReviewAnalysisRow>(OpenAnalysisAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        CloseAnalysisCommand = new RelayCommand(CloseAnalysis);
        DeleteAnalysisCommand = new AsyncRelayCommand<ReviewAnalysisRow>(DeleteAnalysisAsync, row => row is not null && !_deleting);
        OpenTradeCommand = new AsyncRelayCommand<ReviewTradeRow>(async row =>
        {
            if (row is null || OpenTradeAsync is null) return;
            try { await OpenTradeAsync(row.Id); }
            catch (Exception) { CurrentError = "Trade navigation failed. Refresh current evidence and try again."; Notify(); }
        });
        OpenJournalCommand = new AsyncRelayCommand<ReviewJournalRow>(async row =>
        {
            if (row is null || OpenJournalAsync is null) return;
            try { await OpenJournalAsync(row.Source); }
            catch (Exception) { CurrentError = "Journal navigation failed. Your journal has not been changed."; Notify(); }
        });
    }

    private DateOnly Today => DateOnly.FromDateTime(TradingTimePolicy.ConvertUtcToTradingTime(_clock.GetUtcNow()).DateTime);
    public DateTime? SelectedDate
    {
        get => _date;
        set
        {
            if (!SetProperty(ref _date, value)) return;
            _page = _historicalPage = 1;
            _historicalAccounts = []; _scopePage = null; RebuildAccounts();
            LoadTask = StartLoadAsync(false);
        }
    }
    public ReviewAccount SelectedAccount
    {
        get => _account;
        set { if (value is not null && SetProperty(ref _account, value)) { _page = 1; LoadTask = StartLoadAsync(false); } }
    }
    public IReadOnlyList<ReviewAccount> Accounts { get; private set; } = [new(null, "All accounts")];
    public ReviewEvidencePresentation? Current { get; private set; }
    public IReadOnlyList<ReviewAnalysisRow> Analyses { get; private set; } = [];
    public ReviewSnapshot? Snapshot { get; private set; }
    public string? CurrentError { get; private set; }
    public string? HistoryError { get; private set; }
    public string? DetailMessage { get; private set; }
    public string? AccountNotice { get; private set; }
    public string? ScopeError { get; private set; }
    public string HistoricalAccountsLabel => _scopeLoading ? "Finding historical Accounts for this date…"
        : _scopePage?.TotalCount > 0 ? $"Historical/unavailable Accounts · {_scopePage.TotalCount} scopes · page {_historicalPage}. Choose one in Account above."
        : "";
    public bool ShowHistoricalAccountPaging => _scopePage?.TotalCount > 25;
    public Task ScopeLoadTask { get; private set; } = Task.CompletedTask;
    public bool IsLoading => _loading;
    public bool IsGenerating => _generating;
    public string? GenerationMessage { get; private set; }
    public string? GenerationDiagnostics { get; private set; }
    public string GenerationAvailability => SelectedAccount.IsHistorical
        ? "Generation is unavailable for historical/deleted Accounts. Saved snapshots remain readable." : "";
    public IAsyncRelayCommand GenerateCommand { get; }
    public IRelayCommand CancelGenerationCommand { get; }
    public string LoadingText => IsLoading ? "Loading selected day…" : "";
    public string HistoryLabel => $"Saved AI analysis history · {_historyPage?.TotalCount.ToString() ?? "—"} analyses · page {_page}";
    public string HistoryEmptyText => !IsLoading && HistoryError is null && _historyPage?.TotalCount == 0
        ? "No saved AI analyses for this date and analysis scope." : "";
    public string HistoryScope => ReportAccount.Id is null
        ? "All accounts history contains aggregate analyses only. Select an account for its exact-account analyses."
        : "Exact-account analysis history. Original scope and names are retained in each snapshot.";
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    public Func<Guid, Task>? OpenTradeAsync { get; set; }
    public Func<ReviewPlanRevision, Task<bool>>? OpenPreparationAsync { get; set; }
    public IAsyncRelayCommand<ReviewPlanRevision> OpenPreparationCommand { get; }
    public Func<DailyReviewJournalEvidence, Task>? OpenJournalAsync { get; set; }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand TodayCommand { get; }
    public IRelayCommand CancelLoadCommand { get; }
    public IAsyncRelayCommand PreviousCommand { get; }
    public IAsyncRelayCommand NextCommand { get; }
    public IAsyncRelayCommand PreviousHistoricalAccountsCommand { get; }
    public IAsyncRelayCommand NextHistoricalAccountsCommand { get; }
    public IAsyncRelayCommand<ReviewAnalysisRow> OpenAnalysisCommand { get; }
    public IRelayCommand CloseAnalysisCommand { get; }
    public IAsyncRelayCommand<ReviewAnalysisRow> DeleteAnalysisCommand { get; }
    public IAsyncRelayCommand<ReviewTradeRow> OpenTradeCommand { get; }
    public IAsyncRelayCommand<ReviewJournalRow> OpenJournalCommand { get; }

    public ManualReviewViewModel? Manual { get; }
    public bool TryLeave() => Manual?.TryLeave() != false;

    // The Journal owns the date and live Account. A historical selection is deliberately
    // local to saved reports and must never retarget rules or a new ChatGPT prompt.
    private enum DaySection { None, Details, Reports }
    private DaySection _section;
    private ReviewAccount? _historicalReportAccount;
    public bool IsJournalContext { get; private set; }
    public bool ShowToolbar => !IsJournalContext;
    public bool ShowDetails => !IsJournalContext || (_section == DaySection.Details && Snapshot is null);
    public bool ShowReports => !IsJournalContext || (_section == DaySection.Reports && Snapshot is null);
    public string DayDetailsLabel => ShowDetails ? "Close details" : "Day details  ›";
    public string ReportsLabel => _historicalReportAccount is null
        ? $"Saved reports ({_historyPage?.TotalCount.ToString() ?? "—"})" : "Saved reports · historical";
    public bool HasReportPages => _historyPage is { HasNext: true } or { HasPrevious: true };
    public IReadOnlyList<ReviewAccount> ReportAccounts { get; private set; } = [];
    public bool CanChooseHistoricalReports => IsJournalContext && ReportAccounts.Count > 1;
    public ReviewAccount ReportAccount
    {
        get => _historicalReportAccount ?? SelectedAccount;
        set
        {
            if (!IsJournalContext || value is null || value.Id == ReportAccount.Id ||
                !ReportAccounts.Contains(value) || IsLoading) return;
            _historicalReportAccount = value.Id == SelectedAccount.Id ? null : value;
            _page = 1;
            LoadTask = StartLoadAsync(true);
        }
    }
    public IRelayCommand ToggleDayDetailsCommand { get; }
    public IRelayCommand ToggleReportsCommand { get; }

    private void ToggleSection(DaySection section)
    {
        _section = Snapshot is null && _section == section ? DaySection.None : section;
        CloseAnalysis();
    }

    internal Task ActivateForJournalAsync(DateOnly date, ReviewAccount account)
    {
        _date = date.ToDateTime(TimeOnly.MinValue);
        _account = account;
        _historicalAccounts = [];
        _scopePage = null;
        _page = _historicalPage = 1;
        _section = DaySection.None;
        _historicalReportAccount = null;
        ReportAccounts = [account];
        return ActivateCoreAsync(inJournal: true);
    }

    public Task ActivateAsync() => ActivateCoreAsync(inJournal: false);

    private async Task ActivateCoreAsync(bool inJournal)
    {
        IsJournalContext = inJournal;
        if (!inJournal) _historicalReportAccount = null;
        _active = true;
        OnPropertyChanged(nameof(ProviderDisclosure));
        NeedsAiConfiguration = Manual is null && _credentials?.GetSource() is CoachingCredentialSource.None or CoachingCredentialSource.Unreadable;
        await (LoadTask = StartLoadAsync(false));
        if (_active && Manual is not null) await Manual.LoadAsync();
    }
    public void Deactivate() => Deactivate(false);
    public void Deactivate(bool retainForPreparation)
    {
        _active = false;
        CancelGeneration();
        if (!retainForPreparation)
        {
            if (Manual?.IsOpen == true && Manual.CloseCommand.CanExecute(null)) Manual.CloseCommand.Execute(null);
            CancelLoad();
        }
    }
    public void ResumeFromPreparation() { _active = true; Notify(); }
    public void OnDataCommitted() { if (_active) LoadTask = StartLoadAsync(false); }

    private void CancelLoad()
    {
        _generation++; _read?.Cancel(); _read = null; _loading = false;
        _scopeGeneration++; _scopeRead?.Cancel(); _scopeRead = null; _scopeLoading = false;
        CloseAnalysis(); Notify();
    }
    private void CloseAnalysis()
    {
        _detailGeneration++; _detailRead?.Cancel(); _detailRead = null;
        Snapshot = null; DetailMessage = null; Notify();
    }
    private Task ChangePageAsync(int delta)
    {
        _page += delta;
        return LoadTask = StartLoadAsync(true);
    }

    private async Task StartLoadAsync(bool historyOnly, bool fromGeneration = false)
    {
        if (!fromGeneration)
        {
            if (!_generating) { GenerationMessage = null; GenerationDiagnostics = null; }
            CancelGeneration();
        }
        CancelLoad();
        if (!historyOnly) Current = null;
        Analyses = []; _historyPage = null; HistoryError = null;
        if (!historyOnly) CurrentError = AccountNotice = null;
        if (!_active) { Notify(); return; }
        if (SelectedDate is not { } selected)
        {
            CurrentError = "Select a valid New York date."; Notify(); return;
        }
        long generation = _generation;
        Guid? account = SelectedAccount.Id;
        Guid? historyAccount = ReportAccount.Id;
        int page = _page;
        using var cancellation = new CancellationTokenSource();
        _read = cancellation; _loading = true; Notify();
        bool IsCurrent() => generation == _generation && _active && !cancellation.IsCancellationRequested;
        try
        {
            var query = new DailyReviewQuery(DateOnly.FromDateTime(selected), account);
            async Task CurrentAsync()
            {
                if (historyOnly) return;
                try
                {
                    var result = await Task.Run(async () =>
                    {
                        var evidence = await _reader.GetAsync(query, cancellation.Token);
                        var statistics = DailyReviewStatisticsCalculator.Calculate(evidence, cancellation.Token);
                        return (evidence, statistics);
                    }, cancellation.Token);
                    if (!IsCurrent()) return;
                    Current = new(result.evidence, result.statistics, canNavigate: true);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                catch (Exception) { if (IsCurrent()) CurrentError = "Current evidence could not be loaded. Refresh to retry; saved history is independent."; }
            }
            async Task HistoryAsync()
            {
                try
                {
                    var result = await Task.Run(async () =>
                    {
                        var loaded = await _history.BrowseAsync(new(query.Date, new(historyAccount), page, 10), cancellation.Token);
                        if (page > 1 && loaded.Items.Count == 0)
                            loaded = await _history.BrowseAsync(new(query.Date, new(historyAccount), Math.Max(1, (loaded.TotalCount + 9) / 10), 10), cancellation.Token);
                        return loaded;
                    }, cancellation.Token);
                    if (!IsCurrent()) return;
                    _historyPage = result; _page = result.Page;
                    Analyses = result.Items.Select(a => new ReviewAnalysisRow(a)).ToArray();
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                catch (Exception) { if (IsCurrent()) HistoryError = "Saved history could not be loaded. Refresh to retry."; }
            }
            await Task.WhenAll(CurrentAsync(), HistoryAsync(), historyOnly ? Task.CompletedTask :
                (ScopeLoadTask = LoadScopesAsync(query.Date)));
        }
        catch (ArgumentOutOfRangeException) { if (IsCurrent()) CurrentError = "Select a supported New York date."; }
        finally
        {
            if (generation == _generation) { _read = null; _loading = false; Notify(); }
        }
    }

    private bool CanGenerate() => Manual is null && _active && _generator is not null && !_generating && !_loading &&
        !_scopeLoading && SelectedDate.HasValue && !SelectedAccount.IsHistorical &&
        (SelectedAccount.Id is null || _liveAccounts.Any(a => a.Id == SelectedAccount.Id));

    private void CancelGeneration()
    {
        if (_generationRequest is null || _generationRequest.IsCancellationRequested) return;
        _requestVersion++;
        _generationRequest.Cancel();
        GenerationMessage = "Generation cancelled locally. An accepted request may still be charged. If cancellation coincided with saving, check the original date/scope history. No automatic retry.";
        Notify();
    }

    private async Task GenerateAsync()
    {
        // Enforce the gate here too: ICommand.ExecuteAsync can be invoked without CanExecute.
        if (!CanGenerate()) return;
        var generator = _generator!.Capture();
        var query = new DailyReviewQuery(DateOnly.FromDateTime(SelectedDate!.Value), SelectedAccount.Id);
        long version = ++_requestVersion;
        using var cancellation = new CancellationTokenSource();
        _generationRequest = cancellation; _generating = true;
        GenerationDiagnostics = null;
        GenerationMessage = $"Reading current evidence for {query.Date:dd MMM yyyy} · New York · {SelectedAccount.Label}…";
        Notify();
        bool IsCurrent() => _active && version == _requestVersion && !cancellation.IsCancellationRequested &&
            SelectedDate == query.Date.ToDateTime(TimeOnly.MinValue) && SelectedAccount.Id == query.TradingAccountId;
        try
        {
            var prepared = await Task.Run(async () =>
            {
                // Revalidate availability at click time, not only from a potentially stale selector.
                if (query.TradingAccountId is { } id &&
                    !(await _accounts.GetAllAsync(cancellation.Token)).Any(a => a.Id == id))
                    return (Packet: (CoachingEvidencePacket?)null, Message: "The Account is no longer available. Refresh to browse its historical snapshots; nothing was sent.", AccountUnavailable: true);
                var evidence = await _reader.GetAsync(query, cancellation.Token);
                if (evidence.Query != query)
                    return (Packet: (CoachingEvidencePacket?)null, Message: "Evidence did not match the requested date/scope. Refresh before generating; nothing was sent.", AccountUnavailable: false);
                if (evidence.Trades.Count == 0 && !evidence.Journals.Any(j =>
                    new[] { j.Text, j.Answers.WentWell, j.Answers.NeedsImprovement, j.Answers.NextTradingDay }
                        .Any(t => !string.IsNullOrWhiteSpace(t))))
                    return (Packet: (CoachingEvidencePacket?)null, Message: "No usable Trade or Journal evidence for this date and scope. Nothing was sent.", AccountUnavailable: false);
                var built = CoachingEvidencePacketBuilder.Build(evidence, cancellation.Token);
                return (built.Packet, Message: built.Status == CoachingPacketBuildStatus.TooLarge
                    ? "Complete evidence is too large. Choose a narrower Account scope; nothing was truncated or sent."
                    : "Evidence could not be validated or calculated. Refresh and check source records; nothing was sent.", AccountUnavailable: false);
            }, cancellation.Token);
            if (!IsCurrent()) return;
            if (prepared.Packet is null)
            {
                GenerationMessage = prepared.Message;
                if (prepared.AccountUnavailable)
                {
                    _liveAccounts = _liveAccounts.Where(a => a.Id != query.TradingAccountId).ToArray();
                    RebuildAccounts();
                }
                return;
            }
            GenerationMessage = $"Generating, validating and saving review for {query.Date:dd MMM yyyy} · New York…";
            Notify();
            var result = await Task.Run(() => generator.GenerateAsync(prepared.Packet, cancellation.Token), cancellation.Token);
            if (!IsCurrent()) return;
            GenerationDiagnostics = CoachingSafeDiagnostics.Format(result.Diagnostics);
            // Orchestration messages are allowlisted; raw provider/DB exception text is never displayed.
            if (result.Status != SavedCoachingGenerationStatus.Saved || result.Analysis is null)
            {
                NeedsAiConfiguration = _credentials?.GetSource() is CoachingCredentialSource.None or CoachingCredentialSource.Unreadable;
                GenerationMessage = result.Message; return;
            }
            GenerationMessage = "Review saved. Loading matching history and saved evidence…";
            _page = 1;
            await (LoadTask = StartLoadAsync(true, fromGeneration: true));
            if (!IsCurrent()) return;
            try
            {
                var snapshot = await Task.Run(() => ReviewSnapshot.Read(result.Analysis), cancellation.Token);
                if (!IsCurrent()) return;
                Snapshot = snapshot;
                GenerationMessage = "AI review saved and opened. Monetary cost unknown: no verified pricing configuration.";
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception)
            { if (IsCurrent()) GenerationMessage = "The review was saved but could not be displayed. Refresh history to reopen it; do not regenerate automatically."; }
        }
        catch (OperationCanceledException)
        { if (IsCurrent()) GenerationMessage = "Generation cancelled. No automatic retry; an accepted request may still be charged."; }
        catch (Exception)
        { if (IsCurrent()) GenerationMessage = "Current evidence could not be prepared. Refresh and try again; no automatic retry was made."; }
        finally
        {
            _generationRequest = null; _generating = false; Notify();
        }
    }

    private Task ChangeScopePageAsync(int delta)
    {
        _historicalPage += delta;
        return ScopeLoadTask = SelectedDate is { } date ? LoadScopesAsync(DateOnly.FromDateTime(date)) : Task.CompletedTask;
    }

    private async Task LoadScopesAsync(DateOnly date)
    {
        _scopeRead?.Cancel();
        long generation = _generation, scopeGeneration = ++_scopeGeneration;
        int page = _historicalPage;
        using var cancellation = new CancellationTokenSource();
        _scopeRead = cancellation; _scopeLoading = true; ScopeError = null; Notify();
        bool IsCurrent() => _active && generation == _generation && scopeGeneration == _scopeGeneration && !cancellation.IsCancellationRequested;
        // Independent from the evidence reader: a Trade/projection failure cannot hide saved scopes.
        try
        {
            var loaded = await Task.Run(async () =>
            {
                var historical = await _history.BrowseHistoricalAccountsAsync(new(date, page), cancellation.Token);
                if (page > 1 && historical.Items.Count == 0)
                    historical = await _history.BrowseHistoricalAccountsAsync(new(date, Math.Max(1, (historical.TotalCount + 24) / 25)), cancellation.Token);
                return historical;
            }, cancellation.Token);
            if (!IsCurrent()) return;
            _scopePage = loaded; _historicalPage = loaded.Page;
            _historicalAccounts = loaded.Items.Select(a => new ReviewAccount(a.AccountId,
                $"{a.SavedAccountName ?? "Name not supplied"} · {a.AccountId} (historical / unavailable)", true)).ToArray();
            RebuildAccounts();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception) { if (IsCurrent()) ScopeError = "Historical Accounts could not be discovered. Refresh to retry; the selected scope is unchanged."; }
        try
        {
            cancellation.Token.ThrowIfCancellationRequested();
            var live = await Task.Run(() => _accounts.GetAllAsync(cancellation.Token), cancellation.Token);
            if (!IsCurrent()) return;
            _liveAccounts = live.OrderBy(a => a.Name, StringComparer.CurrentCulture).ThenBy(a => a.Id)
                .Select(a => new ReviewAccount(a.Id, a.Name + (a.IsActive ? "" : " (inactive)"))).ToArray();
            RebuildAccounts();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (IsCurrent()) ScopeError = (ScopeError is null ? "" : ScopeError + " ") +
                "Current Accounts could not be loaded. Historical scopes remain available; Refresh to retry.";
        }
        finally
        {
            if (scopeGeneration == _scopeGeneration) { _scopeRead = null; _scopeLoading = false; Notify(); }
        }
    }

    private void RebuildAccounts()
    {
        var options = new List<ReviewAccount> { new(null, "All accounts") };
        options.AddRange(_liveAccounts);
        options.AddRange(_historicalAccounts.Where(h => options.All(a => a.Id != h.Id)));
        if (_account.Id.HasValue && options.All(a => a.Id != _account.Id))
            options.Add(_account.IsHistorical ? _account : new(_account.Id,
                $"{_account.Label} · {_account.Id} (unavailable)", true));
        Accounts = options;
        _account = options.Single(a => a.Id == _account.Id);
        if (IsJournalContext)
        {
            var reportScopes = new List<ReviewAccount> { _account };
            reportScopes.AddRange(options.Where(a => a.IsHistorical && a.Id != _account.Id));
            if (_historicalReportAccount is { } selected && !reportScopes.Contains(selected))
                reportScopes.Add(selected);
            ReportAccounts = reportScopes;
        }
        AccountNotice = _account.IsHistorical
            ? $"{_account.Label}. Current evidence is queried only for this original ID; an empty current day does not remove its saved snapshots."
            : null;
    }

    private async Task OnManualSavedAsync()
    {
        if (!_active || Manual?.PendingRequest is not { } request || Manual.SavedId is not { } id) return;
        if (SelectedDate != request.Date.ToDateTime(TimeOnly.MinValue) || SelectedAccount.Id != request.AccountId)
        {
            DetailMessage = $"Report saved for {request.Date:dd MMM yyyy} · {request.AccountLabel}.";
            Notify();
            return;
        }
        _historicalReportAccount = null;
        _section = DaySection.Reports;
        _page = 1;
        var refresh = LoadTask = StartLoadAsync(true);
        await refresh;
        if (_active && ReferenceEquals(refresh, LoadTask)) await OpenSnapshotAsync(id);
    }

    private Task OpenAnalysisAsync(ReviewAnalysisRow? row) =>
        row is not null && Analyses.Contains(row) && _active ? OpenSnapshotAsync(row.Source.Id) : Task.CompletedTask;

    private async Task OpenSnapshotAsync(Guid id)
    {
        CloseAnalysis();
        long generation = _generation, detail = _detailGeneration;
        using var cancellation = new CancellationTokenSource();
        _detailRead = cancellation; DetailMessage = "Loading saved snapshot…"; Notify();
        try
        {
            var saved = await Task.Run(() => _history.GetAsync(id, cancellation.Token), cancellation.Token);
            if (saved is not null && (saved.Summary.Id != id || saved.Summary.Scope.AccountId != ReportAccount.Id ||
                saved.Summary.ReviewDate.ToDateTime(TimeOnly.MinValue) != SelectedDate))
                throw new InvalidDataException("A saved report did not match the requested day or Account.");
            var snapshot = saved is null ? null : await Task.Run(() => ReviewSnapshot.Read(saved), cancellation.Token);
            if (generation != _generation || detail != _detailGeneration || !_active || cancellation.IsCancellationRequested) return;
            Snapshot = snapshot;
            DetailMessage = saved is null ? "This saved analysis no longer exists. Refresh history." : null;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (generation == _generation && detail == _detailGeneration && _active)
                DetailMessage = "Saved snapshot could not be opened (unavailable, damaged, or unsupported contract). Current records were not substituted. Refresh and try again.";
        }
        finally { if (detail == _detailGeneration) { _detailRead = null; Notify(); } }
    }

    private async Task DeleteAnalysisAsync(ReviewAnalysisRow? row)
    {
        if (row is null || !Analyses.Contains(row) || !_active || _deleting) return;
        if (!_dialogs.Confirm(new("Delete saved AI analysis?",
            $"Permanently delete analysis {row.Source.Id} for {row.Source.ReviewDate:dd MMM yyyy} New York?\n{row.Scope}\n{row.Heading}\nThis removes the saved response, evidence snapshot and any matching local working copy. Other drafts, Trades and Journals are unchanged.",
            "Delete analysis", isDestructive: true))) return;
        long generation = _generation;
        _deleting = true; DeleteAnalysisCommand.NotifyCanExecuteChanged();
        try
        {
            bool removed = await Task.Run(() => _history.DeleteAsync(row.Source.Id));
            Manual?.OnReportDeleted(row.Source.Id);
            if (generation != _generation || !_active) return;
            await (LoadTask = StartLoadAsync(true));
            // A selection change during refresh must not receive this operation's message.
            if (_active && _generation == generation + 1)
                DetailMessage = removed ? "Saved analysis deleted. Source Trades and Journals are unchanged." : "Analysis was already removed. History refreshed.";
        }
        catch (ManualReviewException ex) { if (generation == _generation && _active) DetailMessage = ex.Message; }
        catch (Exception) { if (generation == _generation && _active) DetailMessage = "Deletion failed. The analysis may still exist; refresh history before trying again."; }
        finally { _deleting = false; DeleteAnalysisCommand.NotifyCanExecuteChanged(); Notify(); }
    }

    private void Notify()
    {
        // One coherent publish after each generation; no old rows remain under a new date/scope.
        OnPropertyChanged(string.Empty);
        AssessDayCommand?.NotifyCanExecuteChanged();
        PreviousCommand?.NotifyCanExecuteChanged(); NextCommand?.NotifyCanExecuteChanged(); CancelLoadCommand?.NotifyCanExecuteChanged();
        PreviousHistoricalAccountsCommand?.NotifyCanExecuteChanged(); NextHistoricalAccountsCommand?.NotifyCanExecuteChanged();
        GenerateCommand?.NotifyCanExecuteChanged(); CancelGenerationCommand?.NotifyCanExecuteChanged();
    }
}
