using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Domain.Journals;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed class JournalHistoryRow : ObservableObject
{
    public JournalHistoryRow(JournalHistoryItem item, string search = "")
    {
        Item = item;
        if (item.Excerpt is not { } excerpt) return;
        ExcerptLabel = excerpt.Field switch
        {
            JournalHistoryField.WentWell => "Went well",
            JournalHistoryField.NeedsImprovement => "Needs improvement",
            JournalHistoryField.NextTradingDay => "Next trading day",
            _ => "Journal text"
        };
        string term = search[..JournalHistoryExcerpt.VisibleLength(search)].Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        int match = term.Length == 0 ? -1 : excerpt.Text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (match < 0) BeforeMatch = excerpt.Text;
        else
        {
            BeforeMatch = excerpt.Text[..match];
            Match = excerpt.Text.Substring(match, term.Length);
            AfterMatch = excerpt.Text[(match + term.Length)..];
        }
    }

    public JournalHistoryItem Item { get; }
    public string UpdatedText => "Updated " + TradingTimePolicy.ConvertUtcToTradingTime(Item.UpdatedAtUtc)
        .ToString("dd MMM yyyy, HH:mm", CultureInfo.CurrentCulture) + " NY";
    public bool HasExcerpt => Item.Excerpt is not null;
    public string ExcerptLabel { get; } = "";
    public string BeforeMatch { get; } = "";
    public string Match { get; } = "";
    public string AfterMatch { get; } = "";
    private JournalHistoryViewModel? _review;
    public JournalHistoryViewModel? Review
    {
        get => _review;
        internal set
        {
            if (!SetProperty(ref _review, value)) return;
            OnPropertyChanged(nameof(IsExpanded));
            OnPropertyChanged(nameof(ActionLabel));
            OnPropertyChanged(nameof(OpenAccessibleName));
        }
    }
    public bool IsExpanded => Review is not null;
    public string ActionLabel => IsExpanded ? "Close entry" : "Open entry";
    public string DateText => Item.TradingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string DisplayDate => Item.TradingDate.ToString("dd MMM yyyy", CultureInfo.CurrentCulture);
    public string StateText => Item.IsDraft ? "Draft" : "Completed";
    public string ScopeText => Item.AccountState switch
    {
        DailyJournalAccountState.AllAccounts => JournalAccountOption.General,
        DailyJournalAccountState.Inactive => $"{Item.AccountName} (inactive)",
        DailyJournalAccountState.Unavailable => "Account unavailable — scope retained",
        _ => Item.AccountName ?? "Account unavailable",
    };
    public string Description => $"{DateText} · {ScopeText} · {StateText}";
    public string OpenAccessibleName => ActionLabel + ": " + Description;
}

public sealed record JournalFieldPreview(string Label, string Text)
{
    public string CompactLabel => Label switch
    {
        "Journal text" => "",
        "What went well?" => "What went well",
        "What needs improvement?" => "Needs improvement",
        "What will I do differently next trading day?" => "Next trading day",
        _ => Label,
    };

    public static IEnumerable<JournalFieldPreview> NonEmpty(string text, DailyReviewAnswers review) =>
        new[]
        {
            new JournalFieldPreview("Journal text", text),
            new JournalFieldPreview("What went well?", review.WentWell),
            new JournalFieldPreview("What needs improvement?", review.NeedsImprovement),
            new JournalFieldPreview("What will I do differently next trading day?", review.NextTradingDay)
        }.Where(p => !string.IsNullOrWhiteSpace(p.Text));

    // Bounded plain-text excerpt; the view additionally limits wrapped text to three lines.
    public static string Excerpt(string text)
    {
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = normalized.Split('\n', 4);
        string excerpt = string.Join("\n", lines.Take(3));
        bool clipped = lines.Length > 3 || excerpt.Length > 240;
        if (excerpt.Length > 240)
        {
            int length = char.IsHighSurrogate(excerpt[239]) ? 239 : 240;
            excerpt = excerpt[..length];
        }
        return excerpt + (clipped ? "…" : "");
    }
}

public sealed record JournalMissingDay(DateOnly Date)
{
    public string Label => Date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture);
}

public sealed class JournalHistoryViewModel : ObservableObject
{
    private readonly IDailyJournalHistoryReader _reader;
    private readonly IDailyJournalRepository? _repository;
    private readonly Func<JournalHistoryItem, bool> _open;
    private readonly TimeProvider _clock;
    private JournalHistoryFilter _filter = new();
    private DailyJournalDetails? _preview;
    private bool _previewLoading, _active, _loading;
    private string? _previewError, _error;
    private Guid? _accountId;
    private bool _updatingAccounts;
    public IReadOnlyList<JournalAccountOption> Accounts { get; private set; } = [new(null, "All accounts")];
    public JournalAccountOption? SelectedAccount
    {
        get => Accounts.FirstOrDefault(a => a.Id == _accountId);
        set
        {
            // A transient null while WPF refreshes ItemsSource must never broaden a scoped search.
            if (_updatingAccounts || value is null || value.Id == _accountId || !Accounts.Contains(value)) return;
            _ = SetScopeAsync(value.Id);
        }
    }

    internal void UpdateAccounts(IReadOnlyList<JournalAccountOption> options)
    {
        _updatingAccounts = true;
        try
        {
            Accounts = options.Any(a => a.Id == _accountId) ? options
                : [.. options, new JournalAccountOption(_accountId, "Unavailable account", false)];
            OnPropertyChanged(nameof(Accounts));
            OnPropertyChanged(nameof(SelectedAccount));
        }
        finally { _updatingAccounts = false; }
    }
    private CancellationTokenSource? _previewCancellation, _listCancellation, _activityCancellation;
    private long _previewGeneration, _listGeneration;
    private int _page = 1, _total;
    private IReadOnlyList<JournalHistoryRow> _entries = [];
    private JournalHistoryRow? _selectedEntry;
    private IReadOnlyList<JournalMissingDay> _missingDays = [];
    private string _search = "", _activity = "";
    private DateTime? _from, _through;
    private int _status, _sort;

    public JournalHistoryViewModel(IDailyJournalHistoryReader reader, Func<JournalHistoryItem, bool> open,
        IDailyJournalRepository? repository = null, TimeProvider? clock = null,
        Func<DateOnly, JournalAccountOption, bool>? openDay = null)
    {
        _reader = reader;
        _open = open;
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
        RefreshCommand = new AsyncRelayCommand(() => RefreshRequested?.Invoke() ?? RefreshAsync(), () => _active,
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        PreviousCommand = new AsyncRelayCommand(() => ChangePageAsync(-1), () => _active && !IsLoading && _page > 1);
        NextCommand = new AsyncRelayCommand(() => ChangePageAsync(1), () => _active && !IsLoading && (long)_page * PageSize < _total);
        OpenCommand = new AsyncRelayCommand<JournalHistoryRow>(OpenAsync, row => _active && row is not null,
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        OpenInEditorCommand = new RelayCommand(() =>
        {
            if (_selectedEntry is { } row && _entries.Any(r => ReferenceEquals(r, row)) && _open(row.Item))
                EditorRequested?.Invoke(this, EventArgs.Empty);
        }, () => _active && HasSelectedEntry);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        CloseReviewCommand = new RelayCommand(() => { ClearSelection(); Notify(); }, () => _active && HasSelectedEntry);
        ApplyCommand = new AsyncRelayCommand(() => ApplyAsync(false), () => _active, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        ResetFiltersCommand = new AsyncRelayCommand(() => ApplyAsync(true), () => _active, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        OpenDayCommand = new AsyncRelayCommand<JournalMissingDay>(async day =>
        {
            if (!_active || day is null || !MissingDays.Any(d => ReferenceEquals(day, d)) ||
                SelectedAccount is not { } account || openDay?.Invoke(day.Date, account) != true) return;
            ClearFilters();
            From = Through = day.Date.ToDateTime(TimeOnly.MinValue);
            EditorRequested?.Invoke(this, EventArgs.Empty);
            await ApplyAsync(false);
        });
        DraftsCommand = new AsyncRelayCommand(() =>
        {
            ClearFilters();
            Status = 1;
            Sort = 1;
            return ApplyAsync(false);
        }, () => _active, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        ActivityCommand = new AsyncRelayCommand(ShowActivityAsync, () => _active && _reader is IJournalActivityReader,
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
    }

    public const int PageSize = 10;
    public string Search { get => _search; set => SetFilter(ref _search, value ?? ""); }
    public DateTime? From { get => _from; set => SetFilter(ref _from, value); }
    public DateTime? Through { get => _through; set => SetFilter(ref _through, value); }
    public int Sort { get => _sort; set => SetFilter(ref _sort, value); }
    public int Status { get => _status; set => SetFilter(ref _status, value); }
    private void SetFilter<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetProperty(ref field, value, name)) OnPropertyChanged(nameof(StatusText));
    }

    private JournalHistoryFilter InputFilter => new(Search.Trim(),
        From is { } start ? DateOnly.FromDateTime(start) : null,
        Through is { } end ? DateOnly.FromDateTime(end) : null,
        Status switch { 1 => true, 2 => false, _ => null }, RecentlyUpdatedFirst: Sort == 1);

    public string Activity { get => _activity; private set => SetProperty(ref _activity, value); }
    public IReadOnlyList<JournalMissingDay> MissingDays { get => _missingDays; private set => SetProperty(ref _missingDays, value); }
    public IAsyncRelayCommand<JournalMissingDay> OpenDayCommand { get; }
    public bool ShowPaging => _total > PageSize && Entries.Count > 0;
    public bool ShowColumns => Entries.Count > 0;
    public string EntryActionLabel => SelectedEntry?.Item.IsDraft == true && _preview?.Entry.IsDraft != false &&
        SelectedEntry?.Item.AccountState != DailyJournalAccountState.Unavailable ? "Continue draft" : "View Journal";
    public IAsyncRelayCommand DraftsCommand { get; }
    public IAsyncRelayCommand ApplyCommand { get; }
    public IAsyncRelayCommand ResetFiltersCommand { get; }
    public IAsyncRelayCommand ActivityCommand { get; }
    public IReadOnlyList<JournalHistoryRow> Entries => _entries;
    public JournalHistoryRow? SelectedEntry => _selectedEntry;
    public bool HasSelectedEntry => _selectedEntry is not null;
    public bool IsLoading => _loading;
    public bool IsBusy => _loading || _previewLoading;
    public IReadOnlyList<JournalFieldPreview> Previews => _preview is null ? [] :
        JournalFieldPreview.NonEmpty(_preview.Entry.Text, _preview.Entry.Review)
            .Select(p => p with { Text = JournalFieldPreview.Excerpt(p.Text) }).ToArray();
    public string? PreviewStatus => _previewLoading ? "Loading entry…" : _previewError
        ?? (_preview is null ? null : "Current content");
    private string ReviewCount => _total == 1 ? "1 entry" : $"{_total} entries";
    public string PageText => $"Page {_page} · {ReviewCount}";
    public string Heading => $"Journal history · {ReviewCount}";
    public string StatusText => From > Through ? "Choose a start date on or before the end date."
        : IsLoading ? "Loading entries…" : _error ?? (InputFilter != _filter
        ? "Select Search to apply your changes."
        : _entries.Count == 0
        ? _filter != new JournalHistoryFilter() ? "No entries match these filters."
        : _accountId is null ? "No saved entries in any Account scope." : "No saved entries in this Account scope."
        : "");
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    public Task PreviewLoadTask { get; private set; } = Task.CompletedTask;
    public IAsyncRelayCommand RefreshCommand { get; }
    public Func<Task>? RefreshRequested { get; set; }
    public IAsyncRelayCommand PreviousCommand { get; }
    public IAsyncRelayCommand NextCommand { get; }
    public IAsyncRelayCommand<JournalHistoryRow> OpenCommand { get; }
    public IRelayCommand OpenInEditorCommand { get; }
    public event EventHandler<EventArgs>? EditorRequested;
    public IRelayCommand CancelCommand { get; }
    public IRelayCommand CloseReviewCommand { get; }
    public Task ActivateAsync(Guid? accountId)
    {
        _active = true;
        return SetScopeAsync(accountId, reload: true);
    }

    public Task SetScopeAsync(Guid? accountId, bool reload = false)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("An explicit Account scope is required.", nameof(accountId));
        if (_accountId == accountId && !reload) return LoadTask;
        if (_accountId != accountId)
        {
            CancelList();
            ClearActivity();
            ClearSelection();
            _accountId = accountId;
            OnPropertyChanged(nameof(SelectedAccount));
            _page = 1;
            _total = 0;
            _entries = [];
        }
        Notify();
        return _active ? LoadTask = LoadAsync() : Task.CompletedTask;
    }

    public void Deactivate()
    {
        _active = false;
        CancelList();
        ClearActivity();
        ClearSelection();
        Notify();
    }

    public void Reset()
    {
        Deactivate();
        ClearFilters();
        _page = 1;
        _total = 0;
        _entries = [];
        _error = null;
        Notify();
    }

    private void ClearFilters()
    {
        Search = "";
        From = Through = null;
        Status = Sort = 0;
        _filter = new();
    }

    private Task ApplyAsync(bool reset)
    {
        if (!_active) return Task.CompletedTask;
        if (reset) ClearFilters();
        if (From > Through) return Task.CompletedTask;
        _filter = InputFilter;
        _page = 1;
        ClearSelection();
        return LoadTask = LoadAsync();
    }

    public async Task RefreshAsync()
    {
        if (!_active) return;
        ClearActivity();
        var loading = LoadTask = LoadAsync();
        await loading;
        if (_active && ReferenceEquals(loading, LoadTask) && _selectedEntry is not null)
            await (PreviewLoadTask = LoadPreviewAsync());
    }

    private void ClearActivity()
    {
        _activityCancellation?.Cancel();
        _activityCancellation = null;
        Activity = "";
        MissingDays = [];
    }

    private async Task ShowActivityAsync()
    {
        if (!_active || _reader is not IJournalActivityReader reader) return;
        ClearActivity();
        using var request = new CancellationTokenSource();
        _activityCancellation = request;
        var account = _accountId;
        var through = DateOnly.FromDateTime(TradingTimePolicy.ConvertUtcToTradingTime(_clock.GetUtcNow()).Date).AddDays(-1);
        Activity = "Checking the last 30 days…";
        try
        {
            var result = await Task.Run(() => reader.ReadActivityAsync(account, through, request.Token), request.Token);
            if (request.IsCancellationRequested) return;
            MissingDays = result.Missing.Select(d => new JournalMissingDay(d)).ToArray();
            Activity = $"Last 30 days through {through:yyyy-MM-dd} · {result.TradingDays} days with closed Trades · " +
                $"Completed streak {result.Streak} · Missing {result.Missing.Count}" +
                (result.Missing.Count == 0 ? "" : ". Choose a date to see its Journal, Trades and matching entries.");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception) { if (!request.IsCancellationRequested) Activity = "Could not check coverage. Try again."; }
        finally { if (ReferenceEquals(request, _activityCancellation)) _activityCancellation = null; }
    }

    private Task ChangePageAsync(int delta)
    {
        _page += delta;
        ClearSelection();
        return LoadTask = LoadAsync();
    }

    private async Task LoadAsync()
    {
        CancelList();
        long generation = _listGeneration;
        Guid? account = _accountId;
        int page = _page;
        var filter = _filter;
        using var cancellation = new CancellationTokenSource();
        _listCancellation = cancellation;
        _loading = true;
        _entries = [];
        _error = null;
        Notify();
        try
        {
            var result = await Task.Run(() => _reader.BrowseAsync(account, page, PageSize, cancellation.Token, filter), cancellation.Token);
            if (!_active || generation != _listGeneration || cancellation.IsCancellationRequested) return;
            _entries = result.Items.Select(i => new JournalHistoryRow(i, filter.Search)).ToArray();
            _total = result.TotalCount;
            int lastPage = Math.Max(1, (int)Math.Ceiling(_total / (double)PageSize));
            if (_page > lastPage) { _page = lastPage; await LoadAsync(); return; }
            if (_selectedEntry is not null && _entries.FirstOrDefault(r => r.Item.Id == _selectedEntry.Item.Id) is { } selected)
                _selectedEntry = selected;
            else if (_selectedEntry is not null) ClearSelection();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (generation == _listGeneration && _active) _error = "Journal history could not be loaded. Refresh to retry; your editor is unchanged.";
        }
        finally
        {
            if (generation == _listGeneration) { _loading = false; _listCancellation = null; Notify(); }
        }
    }

    private Task OpenAsync(JournalHistoryRow? row)
    {
        // Ignore obsolete buttons retained by a disconnected row/template.
        if (row is null || !_active || (_accountId.HasValue && row.Item.AccountId != _accountId)
            || !_entries.Any(current => ReferenceEquals(current, row)))
            return Task.CompletedTask;
        bool closing = ReferenceEquals(_selectedEntry, row);
        ClearSelection();
        if (closing) { Notify(); return Task.CompletedTask; }
        _selectedEntry = row;
        Notify();
        return PreviewLoadTask = LoadPreviewAsync();
    }

    private void ClearSelection()
    {
        CancelPreview();
        _preview = null;
        _previewError = null;
        if (_selectedEntry is not null) _selectedEntry.Review = null;
        _selectedEntry = null;
    }
    private void CancelPreview() { _previewGeneration++; _previewCancellation?.Cancel(); _previewCancellation = null; _previewLoading = false; }
    private void CancelList() { _listGeneration++; _listCancellation?.Cancel(); _listCancellation = null; _loading = false; }
    private void Cancel()
    {
        CancelList();
        ClearSelection();
        _error = "History loading cancelled. Refresh to retry. Your editor is unchanged.";
        Notify();
    }
    private void Notify()
    {
        foreach (var row in _entries) row.Review = ReferenceEquals(row, _selectedEntry) ? this : null;
        OnPropertyChanged(string.Empty);
        RefreshCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        OpenCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        CloseReviewCommand.NotifyCanExecuteChanged();
        OpenInEditorCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();
        ResetFiltersCommand.NotifyCanExecuteChanged();
        ActivityCommand.NotifyCanExecuteChanged();
        DraftsCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadPreviewAsync()
    {
        CancelPreview();
        _preview = null;
        _previewError = null;
        if (_repository is null || _selectedEntry is not { } row) return;
        long generation = _previewGeneration;
        using var cancellation = new CancellationTokenSource();
        _previewCancellation = cancellation;
        _previewLoading = true;
        Notify();
        try
        {
            var result = await Task.Run(() => _repository.GetAsync(row.Item.TradingDate, row.Item.AccountId, cancellation.Token), cancellation.Token);
            if (!_active || generation != _previewGeneration || cancellation.IsCancellationRequested) return;
            _preview = result?.Entry.Id == row.Item.Id ? result : null;
            _previewError = _preview is null ? "Current review is unavailable. Refresh History; your editor is unchanged." : null;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception) { if (generation == _previewGeneration) _previewError = "Current review could not be loaded. Refresh History to retry."; }
        finally { if (generation == _previewGeneration) { _previewLoading = false; _previewCancellation = null; Notify(); } }
    }
}
