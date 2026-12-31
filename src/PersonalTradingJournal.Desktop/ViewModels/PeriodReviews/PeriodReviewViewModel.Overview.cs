using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;

namespace PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

public sealed partial class PeriodReviewViewModel
{
    private readonly IPeriodGoalRepository? _goals;
    private PeriodGoal? _goal;
    private string _goalText = "";
    private bool _savingGoal, _historyOpen, _goalConflict;
    private CancellationTokenSource? _insightRead;
    private int _topic;
    private bool _detailsOpen, _allMistakes;

    public Action<bool>? SwitchPeriod { get; set; }
    public Func<ReviewTradeContext, Task>? OpenTradesAsync { get; set; }
    public IRelayCommand WeekCommand { get; private set; } = null!;
    public IRelayCommand MonthCommand { get; private set; } = null!;
    public IRelayCommand ToggleMistakesCommand { get; private set; } = null!;
    public IRelayCommand BackCommand { get; private set; } = null!;
    public IAsyncRelayCommand<ReviewTrades> OpenTradesCommand { get; private set; } = null!;
    public IAsyncRelayCommand<ReviewJournalRow> OpenEntryCommand { get; private set; } = null!;
    public IAsyncRelayCommand SaveGoalCommand { get; private set; } = null!;
    public IAsyncRelayCommand UndoGoalCommand { get; private set; } = null!;
    public bool IsWeek => Kind == ReviewPeriodKind.Week;
    public bool IsMonth => !IsWeek;
    public string PeriodLabel => Query is { } q ? PeriodHistoryRow.Dates(q.Kind, q.FirstDate, q.LastDate) : "Choose date";
    public bool ShowOverview => !_historyOpen && Report is null;
    public bool ShowHistory => _historyOpen && Report is null;
    public bool HasReport => Report is not null;
    public bool HasCurrent => Current is not null;
    public string BackLabel => _historyOpen && HasReport ? "‹  Saved reports" : "‹  Back to Review";
    public ReviewInsightViewModel? Insight { get; private set; }
    public string? InsightError { get; private set; }
    public double ScrollOffset { get; set; }
    public bool DetailsOpen { get => _detailsOpen; set => SetProperty(ref _detailsOpen, value); }
    public int Topic { get => _topic; set { if (value is >= 0 and <= 2) SetProperty(ref _topic, value); } }
    public string MistakeLabel => _allMistakes ? "Show fewer  ‹" : "All mistakes  ›";
    public string MistakeTitle => _allMistakes ? "Mistakes on closed trades" : Current?.Overview.Heading ?? "";
    public string EmptyMistakes => _allMistakes && Mistakes.Count > 0 ? "" : Current?.Overview.Empty ?? "";
    public IReadOnlyList<ReviewMistake> Mistakes => (_allMistakes ? Current?.Overview.AllMistakes : Current?.Overview.Highlights) ?? [];
    public bool CanExpandMistakes => Current is { } c && c.Overview.AllMistakes.Count > c.Overview.Highlights.Count;

    private void InitializeOverview()
    {
        WeekCommand = new RelayCommand(() => SwitchPeriod?.Invoke(true));
        MonthCommand = new RelayCommand(() => SwitchPeriod?.Invoke(false));
        ToggleMistakesCommand = new RelayCommand(() => { _allMistakes = !_allMistakes; Notify(); });
        InitializeHistory();
        BackCommand = new RelayCommand(() =>
        {
            if (Report is null) _historyOpen = false;
            ClearDetail();
            Message = null;
            Notify();
        });
        OpenTradesCommand = new AsyncRelayCommand<ReviewTrades>(OpenGroupAsync, group => group?.Count > 0 && !IsBusy);
        OpenEntryCommand = new AsyncRelayCommand<ReviewJournalRow>(row =>
            row is null || Current?.Journals.Contains(row) != true ? Task.CompletedTask :
                OpenJournalCommand.ExecuteAsync(new PeriodCitation(row.Heading, "", Journal: row.Source)),
            row => row is not null && !IsBusy);
        SaveGoalCommand = new AsyncRelayCommand(SaveGoalAsync, CanSaveGoal);
        UndoGoalCommand = new AsyncRelayCommand(async () =>
        {
            if (_savingGoal) return;
            _goalText = _goal?.Text ?? "";
            GoalMessage = null;
            if (_goalConflict) await (LoadTask = LoadAsync());
            else Notify();
        });
    }

    private void ResetScope()
    {
        _page = 1; _historyOpen = _allMistakes = false;
        ScrollOffset = 0;
        ResetGoal();
    }

    private async Task OpenGroupAsync(ReviewTrades? group)
    {
        if (!_active || IsBusy || OpenTradesAsync is null || Query is not { } q || group is not { Count: > 0 }) return;
        if (group.Query != q && group.Query != PeriodComparisonEvidence.PreviousQuery(q)) return;
        try
        {
            await OpenTradesAsync(new(Guid.NewGuid(), new(group.Ids),
                $"{group.Query.FirstDate:dd MMM yyyy} – {group.Query.LastDate:dd MMM yyyy} · {_account.Label}",
                "Closed trades", group.Label));
        }
        catch (Exception) { if (_active && Query == q) { Message = "Could not open these trades. Refresh to retry."; Notify(); } }
    }

    private async Task OnAnalysisSavedAsync()
    {
        if (!_active || Manual?.PendingRequest is not { } savedFor || Manual.SavedId is not { } savedId) return;
        _historyOpen = false;
        var original = new PeriodReviewQuery(Kind, savedFor.Date, savedFor.AccountId);
        if (Query == original)
        {
            _page = 1;
            await (LoadTask = LoadAsync(preferredId: savedId));
        }
        else
        {
            // A resumed prompt belongs to the original period, even if the user was browsing another week.
            await (LoadTask = OpenReportAsync(savedId, original));
        }
    }

    private async Task LoadInsightAsync(PeriodReviewQuery q, Guid? preferredId, long version)
    {
        if (_historyPage?.TotalCount is not > 0 && preferredId is null) return;
        using var cts = new CancellationTokenSource();
        _insightRead = cts;
        bool Valid() => version == _version && !cts.IsCancellationRequested && Query == q;
        try
        {
            var first = _page == 1 ? _historyPage : await _history.BrowseAsync(new(q, 1, 1), cts.Token);
            var latest = first?.Items.FirstOrDefault()?.Id;
            var id = preferredId ?? latest;
            if (id is null) return;
            var saved = await Task.Run(() => _history.GetAsync(id.Value, cts.Token), cts.Token);
            if (saved is null || saved.Summary.Id != id || !PeriodReport.Matches(saved.Summary, q))
                throw new InvalidOperationException();
            var report = await Task.Run(() => PeriodReport.Read(saved), cts.Token);
            if (!Valid()) return;
            var prepared = saved.Summary.GeneratedAtUtc.ToLocalTime();
            ShowInsight(report, $"Prepared {prepared:dd MMM yyyy}");
            if (preferredId.HasValue) Report = report;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception) { if (Valid()) InsightError = "Analysis unavailable. Check saved reports or refresh."; }
        finally { if (_insightRead == cts) _insightRead = null; }
    }

    private void ShowInsight(PeriodReport? report, string prepared)
    {
        var entry = Current?.Journals.Where(j => !j.Source.IsDraft &&
            (!string.IsNullOrWhiteSpace(j.Source.Answers.WentWell) || !string.IsNullOrWhiteSpace(j.Source.Answers.NextTradingDay)
             || !string.IsNullOrWhiteSpace(j.Source.Answers.NeedsImprovement)))
            .OrderByDescending(j => j.Source.TradingDate).ThenByDescending(j => j.Source.UpdatedAtUtc)
            .ThenBy(j => j.Source.JournalId).FirstOrDefault();
        var version = _version;
        Insight = entry is null && report is null ? null :
            new(report, Kind, prepared, entry, new RelayCommand(() =>
            {
                if (!_active || _version != version || report is null) return;
                ClearDetail(); Report = report; Message = null; Notify();
            }), OpenEntryCommand);
    }

    public string CurrentFocusHeading => IsWeek ? "This week’s focus" : "This month’s focus";
    public string? CurrentFocus { get; private set; }
    public bool HasCurrentFocus => CurrentFocus is not null;
    public string? CurrentFocusError { get; private set; }
    public string GoalHeading => IsMonth && Query is { } q && q.LastDate < DateOnly.MaxValue
        ? $"My focus for {q.LastDate.AddDays(1):MMMM}" : IsWeek ? "My focus for next week" : "My focus for next month";
    public bool HasManual => Manual is not null;
    public bool CanAnalyze => Manual is not null && (Manual.HasPending && Manual.SavedId is null || Query is not null && !_account.IsHistorical);
    public bool HasGoalStore => _goals is not null;
    public int GoalMaxLength => PeriodGoal.MaxLength;
    public bool CanEditGoal => _active && _goal is not null && !_account.IsHistorical && !_savingGoal && !_loading;
    public bool IsGoalReadOnly => !CanEditGoal;
    public string GoalActionLabel => _account.IsHistorical ? "Clear focus…" : "Save focus";
    public bool GoalDirty => _goal is not null && _goalText != _goal.Text;
    public bool ShowUndo => GoalDirty || _goalConflict;
    public string UndoLabel => _goalConflict ? "Reload" : "Undo";
    public string? GoalMessage { get; private set; }
    public string GoalText
    {
        get => _goalText;
        set
        {
            if (!CanEditGoal || value is null || value.Length > GoalMaxLength || !SetProperty(ref _goalText, value)) return;
            if (!_goalConflict) GoalMessage = null;
            OnPropertyChanged(nameof(GoalMessage));
            OnPropertyChanged(nameof(GoalDirty));
            OnPropertyChanged(nameof(ShowUndo));
            SaveGoalCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanChangeScope() => CanSelect && (!GoalDirty || _dialogs.Confirm(new("Discard unsaved focus?",
        "Your changes to this period’s focus have not been saved.", "Discard changes", isDestructive: true)));

    private void ResetGoal(bool keepDraft = false)
    {
        CurrentFocus = CurrentFocusError = null;
        if (keepDraft) return;
        _goal = null; _goalText = ""; GoalMessage = null; _goalConflict = false;
    }

    private async Task LoadCurrentFocusAsync(PeriodReviewQuery q, Func<bool> valid, CancellationToken token)
    {
        if (_goals is null) return;
        // A focus is edited in the review immediately before the period it applies to.
        PeriodReviewQuery previous;
        try { previous = PeriodComparisonEvidence.PreviousQuery(q); }
        catch (ArgumentOutOfRangeException) { return; }
        try
        {
            var focus = await Task.Run(() => _goals.GetAsync(previous, token), token);
            if (valid() && !string.IsNullOrWhiteSpace(focus.Text)) CurrentFocus = focus.Text;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { if (valid()) CurrentFocusError = $"{CurrentFocusHeading} unavailable. Refresh to retry."; }
    }

    private async Task LoadGoalAsync(PeriodReviewQuery q, Func<bool> valid, CancellationToken token)
    {
        if (_goals is null || GoalDirty) return;
        try
        {
            var goal = await Task.Run(() => _goals.GetAsync(q, token), token);
            if (valid()) { _goal = goal; _goalText = goal.Text; }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { if (valid()) GoalMessage = "Focus unavailable. Refresh to retry."; }
    }

    private bool CanSaveGoal() => _active && !IsBusy && !_goalConflict && _goal is not null &&
        (_account.IsHistorical
            ? _account.Id.HasValue && !GoalDirty && _goal.Text.Length > 0
            : CanEditGoal && GoalDirty);

    private async Task SaveGoalAsync()
    {
        if (!CanSaveGoal() || _goals is null || _goal is not { } goal || Query is not { } q) return;
        bool historical = _account.IsHistorical;
        if (historical && !_dialogs.Confirm(new("Clear historical focus?",
            $"Clear the saved focus for {_account.Label} from the review for {PeriodLabel}? " +
            "You cannot add a new focus after account deletion. Saved reports are unchanged.",
            "Clear focus", isDestructive: true))) return;
        if (!CanSaveGoal() || Query != q || _goal != goal || _account.IsHistorical != historical) return;
        string text = _goalText;
        _savingGoal = true; GoalMessage = historical ? "Clearing…" : "Saving…"; Notify();
        try
        {
            var saved = await Task.Run(() => historical
                ? _goals.ClearHistoricalAsync(q, goal.Revision)
                : _goals.SaveAsync(q, text, goal.Revision));
            _goal = saved; _goalText = saved.Text;
            GoalMessage = historical ? "Focus cleared" : "Saved";
        }
        catch (PeriodGoalConflictException)
        {
            _goalConflict = true;
            GoalMessage = historical ? "Focus or account changed. Reload before clearing." :
                "Focus changed elsewhere. Copy your edits before reloading.";
        }
        catch (KeyNotFoundException) { GoalMessage = "Account unavailable. Copy your changes before leaving."; }
        catch (Exception) { GoalMessage = historical ? "Could not clear the focus. Refresh to retry." :
            "Save failed. Your changes are still here."; }
        finally { _savingGoal = false; Notify(); }
    }
}
