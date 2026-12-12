using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Journals;
using Microsoft.Extensions.Logging;

namespace PersonalTradingJournal.Desktop.ViewModels.Calendar;

public sealed partial class CalendarDayCell
{
    public int JournalCount { get; private set; }
    public int DraftJournalCount { get; private set; }
    public DailyJournalStatus? JournalStatus { get; private set; }
    public bool HasJournal => JournalStatus is not null;
    public string JournalStatusText => JournalStatus is { IsDraft: true } ? "Draft" : HasJournal ? "Completed" : "";
    public string JournalIndicatorText => JournalStatus is { IsDraft: true } ? "Draft" : HasJournal ? "✓" : "";
    private bool _journalStatusLoaded;
    public string JournalAccessibleDescription => JournalCount > 1
        ? $"{JournalCount} Daily Journals across all Account scopes: {DraftJournalCount} Draft, {JournalCount - DraftJournalCount} Completed."
        : JournalStatus is { } status
        ? $"Daily Journal {JournalStatusText.ToLowerInvariant()}, revision {status.Revision}, " +
            (status.TradingAccountId is null ? "in the explicit All accounts journal scope." : $"in Account scope {status.TradingAccountId}.")
        : _journalStatusLoaded ? "No Daily Journal for this date in the current Account scope." : "";

    internal void UpdateJournal(IReadOnlyList<DailyJournalStatus>? statuses, bool loaded)
    {
        JournalCount = statuses?.Count ?? 0;
        DraftJournalCount = statuses?.Count(s => s.IsDraft) ?? 0;
        // Any Draft takes precedence; stable identity order avoids source-order dependence.
        JournalStatus = statuses?.OrderByDescending(s => s.IsDraft).ThenBy(s => s.JournalId).FirstOrDefault();
        _journalStatusLoaded = loaded;
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class CalendarViewModel
{
    private readonly IDailyJournalStatusReader? _journalStatusReader;
    private ReadCancellation? _journalCancellation;
    private Task _visibleJournalLoad = Task.CompletedTask;
    private long _journalGeneration;
    private DateOnly? _journalGridStart, _journalGridEnd;
    private Guid? _journalAccountId;
    private IReadOnlyDictionary<DateOnly, IReadOnlyList<DailyJournalStatus>> _journalStatuses = new Dictionary<DateOnly, IReadOnlyList<DailyJournalStatus>>();
    private bool _journalStatusesLoaded, _isJournalLoading;
    private string? _journalErrorMessage;

    /// <summary>Optional targeted standalone navigation. Day Performance uses its own inline editor.</summary>
    public Func<DateOnly, CalendarAccountOption, Task>? OpenJournalAsync { get; set; }
    public Task JournalNavigationTask { get; private set; } = Task.CompletedTask;
    public Task JournalLoadTask { get; private set; } = Task.CompletedTask;
    public DailyJournalStatus? SelectedDayJournalStatus => SelectedDate is { } date
        ? _journalStatuses.GetValueOrDefault(date)?.SingleOrDefault(s => s.TradingAccountId == SelectedAccount.Id) : null;
    public bool CanOpenDayJournal => _isActive && SelectedDate.HasValue && _journalStatusesLoaded &&
        !IsJournalLoading && JournalErrorMessage is null;
    public string DayJournalActionText => SelectedDayJournalStatus is { IsDraft: true } ? "Continue Journal"
        : SelectedDayJournalStatus is not null ? "Open Journal" : "Add Journal";
    public string? JournalErrorMessage
    {
        get => _journalErrorMessage;
        private set
        {
            if (SetProperty(ref _journalErrorMessage, value)) NotifyJournalDay();
        }
    }
    public bool IsJournalLoading
    {
        get => _isJournalLoading;
        private set
        {
            if (!SetProperty(ref _isJournalLoading, value)) return;
            NotifyBusy();
            NotifyJournalDay();
        }
    }

    public Task NavigateToJournalAsync(DateOnly date, CalendarAccountOption account)
    {
        // Preserve the request captured before protected modal closure. Never infer a scope
        // from the first Trade, currency, a changed selection, or an unavailable Account.
        if (!CanOpenDayJournal || date != SelectedDate || account.Id != SelectedAccount.Id || OpenJournalAsync is null)
            return Task.CompletedTask;
        return JournalNavigationTask = OpenJournalAsync(date, account);
    }

    public void OnJournalCommitted()
    {
        PagePresentation = CalendarPagePresentation.Idle;
        if (!_isActive)
        {
            CancelJournalStatuses();
            return;
        }
        Task visible = RefreshJournalStatusesAsync(preserveMarkers: true);
        if (_pendingMonth is { } target)
        {
            // A cancellation can keep the visible month, so reconcile both date ranges after a write.
            LoadTask = LoadAsync(target, refreshAccounts: MonthData is null);
            JournalLoadTask = Task.WhenAll(visible, LoadTask);
        }
    }

    private void EnsureJournalGrid(TradingCalendarQuery query)
    {
        if (_journalGridStart == query.GridStart && _journalGridEnd == query.GridEnd && _journalAccountId == SelectedAccount.Id) return;
        CancelJournalStatuses();
        _journalGridStart = query.GridStart;
        _journalGridEnd = query.GridEnd;
        _journalAccountId = SelectedAccount.Id;
    }

    private Task RefreshJournalStatusesAsync(bool includeDay = true, bool preserveMarkers = false)
    {
        _visibleJournalLoad = LoadJournalStatusesAsync(preserveMarkers);
        return JournalLoadTask = includeDay ? Task.WhenAll(_visibleJournalLoad, RefreshDayJournalsAsync()) : _visibleJournalLoad;
    }

    private async Task LoadJournalStatusesAsync(bool preserveMarkers)
    {
        if (_journalStatusReader is null || !_isActive) return;
        long generation = ++_journalGeneration;
        _journalCancellation?.Cancel();
        using var cancellation = new ReadCancellation();
        _journalCancellation = cancellation;
        var query = new TradingCalendarQuery(_month.Year, _month.Month, SelectedAccount.Id);
        Guid? accountId = SelectedAccount.Id;
        if (!preserveMarkers)
        {
            _journalStatusesLoaded = false;
            _journalStatuses = new Dictionary<DateOnly, IReadOnlyList<DailyJournalStatus>>();
        }
        JournalErrorMessage = null;
        IsJournalLoading = true;
        PublishJournalStatuses();
        try
        {
            var statuses = await Task.Run(async () =>
            {
                if (accountId is { } id && !(await _accountReader.GetAllAsync(cancellation.Token)).Any(a => a.Id == id))
                    return null;
                return await ReadJournalGridAsync(query, cancellation.Token);
            }, cancellation.Token);
            if (generation != _journalGeneration || cancellation.IsCancellationRequested || !_isActive ||
                _month != query.MonthStart || SelectedAccount.Id != accountId) return;
            if (statuses is null) MarkJournalGridUnavailable(UnavailableAccountMessage);
            else
            {
                _journalStatuses = statuses;
                _journalStatusesLoaded = true;
                PublishJournalStatuses();
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (generation != _journalGeneration || !_isActive) return;
            _logger.LogError(exception, "Calendar Journal status load failed");
            MarkJournalGridUnavailable("Journal status could not be loaded. Select Refresh to retry.");
        }
        finally
        {
            if (generation == _journalGeneration)
            {
                _journalCancellation = null;
                IsJournalLoading = false;
                NotifyJournalDay();
            }
        }
    }

    private void MarkJournalGridUnavailable(string message)
    {
        if (_pendingMonth is null) PagePresentation = CalendarPagePresentation.Idle;
        _journalStatusesLoaded = false;
        _journalStatuses = new Dictionary<DateOnly, IReadOnlyList<DailyJournalStatus>>();
        JournalErrorMessage = message;
        PublishJournalStatuses();
    }

    private async Task<Dictionary<DateOnly, IReadOnlyList<DailyJournalStatus>>> ReadJournalGridAsync(
        TradingCalendarQuery query, CancellationToken token)
    {
        var statuses = await _journalStatusReader!.GetAsync(query.GridStart, query.GridEnd, query.TradingAccountId, token);
        return statuses.GroupBy(status => status.TradingDate)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<DailyJournalStatus>)group.ToArray());
    }

    private void CancelJournalStatuses(bool preserveMarkers = false)
    {
        _journalGeneration++;
        _journalCancellation?.Cancel();
        _journalCancellation = null;
        IsJournalLoading = false;
        if (preserveMarkers) return;
        _journalStatusesLoaded = false;
        _journalStatuses = new Dictionary<DateOnly, IReadOnlyList<DailyJournalStatus>>();
        JournalErrorMessage = null;
        PublishJournalStatuses();
    }

    private void PublishJournalStatuses()
    {
        foreach (CalendarDayCell cell in Weeks.SelectMany(week => week.Days))
            cell.UpdateJournal(_journalStatuses.GetValueOrDefault(cell.Date), _journalStatusesLoaded);
        NotifyJournalDay();
    }

    private void NotifyJournalDay()
    {
        OnPropertyChanged(nameof(JournalFilterStatus));
        NotifyDayJournals();
        OpenInlineJournalCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(SelectedDayJournalStatus));
        OnPropertyChanged(nameof(CanOpenDayJournal));
        OnPropertyChanged(nameof(DayJournalActionText));
        OnPropertyChanged(nameof(DayJournalStatusMessage));
    }
}
