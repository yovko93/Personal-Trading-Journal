using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Converters;

namespace PersonalTradingJournal.Desktop.ViewModels.Calendar;

public sealed partial class CalendarDayCell(DateOnly date, bool isInDisplayedMonth, bool isToday, bool isSaturday) : ObservableObject
{
    public DateOnly Date { get; } = date;
    public bool IsInDisplayedMonth { get; } = isInDisplayedMonth;
    public bool IsToday { get; private set; } = isToday;

    internal void UpdateToday(DateOnly localDate)
    {
        bool today = Date == localDate;
        if (IsToday == today) return;
        IsToday = today;
        OnPropertyChanged(nameof(IsToday));
        OnPropertyChanged(nameof(AccessibleName));
    }

    public bool IsSaturday { get; } = isSaturday;
    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        internal set
        {
            if (!SetProperty(ref _isSelected, value)) return;
            OnPropertyChanged(nameof(AccessibleName));
            OnPropertyChanged(nameof(AccessibleStatus));
        }
    }
    public IReadOnlyList<CalendarPnlSummary> DailySummaries { get; private set; } = [];
    public IReadOnlyList<CalendarPnlSummary> WeeklySummaries { get; private set; } = [];
    public bool IsDataLoaded { get; private set; }
    public bool IsBusy { get; private set; }
    public string AccessibleStatus => (IsSelected ? "Selected. " : "") + (IsBusy ? "Loading summary." : IsDataLoaded ? "Summary loaded." : "Summary not loaded.") +
        (JournalAccessibleDescription.Length == 0 ? "" : " " + JournalAccessibleDescription);
    public string WeekLabel { get; private set; } = "";
    public int RevealOrder { get; private set; }

    internal void Update(bool today, bool loaded, bool busy, int gridIndex,
        IReadOnlyList<CalendarPnlSummary> daily, IReadOnlyList<CalendarPnlSummary> weekly)
    {
        IsToday = today;
        IsDataLoaded = loaded;
        IsBusy = busy;
        int row = gridIndex / 7;
        WeekLabel = $"Week {row + 1}";
        RevealOrder = 8 + row + gridIndex % 7;
        DailySummaries = daily;
        WeeklySummaries = weekly;
        // Keep cell/container identity (and keyboard focus) when refreshing the same grid.
        OnPropertyChanged(string.Empty);
    }
    public bool HasDailyTrades => DailySummaries.Count > 0;
    public bool ShowsDailySummary => (!IsSaturday || _journalFilterActive) && IsVisibleInJournalFilter && HasDailyTrades;
    public bool HasEmptyWeek => IsDataLoaded && IsSaturday && WeeklySummaries.Count == 0;
    // Saturday displays its weekly outcome; its daily metrics remain available for day details.
    public PnLOutcome DailyOutcome => IsInDisplayedMonth && !IsSaturday && DailySummaries.Count == 1
        ? DailySummaries[0].Outcome : PnLOutcome.None;
    public string WeeklyDescription => !IsSaturday ? "" : FormattableString.Invariant($"{WeekLabel}, Monday {Date.AddDays(-5):yyyy-MM-dd} through Sunday {Date.AddDays(1):yyyy-MM-dd}. ") +
        (WeeklySummaries.Count > 0 ? string.Join(" ", WeeklySummaries.Select(s => s.Description))
            : IsDataLoaded ? "No closed Trades." : "Summary not loaded.");
    public string DayNumber => Date.Day.ToString(CultureInfo.CurrentCulture);
    public string DailyAccessibleDescription => HasDailyTrades
        ? "Daily: " + string.Join(" ", DailySummaries.Select(s => s.Description))
        : IsDataLoaded ? "No closed Trades on this date." : "Daily results not loaded.";
    public string SelectionHelpText => IsVisibleInJournalFilter
        ? "Use the arrow keys to move by day or week. Press Enter or Space to open this date. " + DailyAccessibleDescription
        : "This date is outside the current journal filter.";
    // Hover is deliberately concise, while accessibility retains provenance and coverage.
    // Saturday's marker describes Saturday, not the weekly total displayed beneath it.
    public string DateTooltip => Date.ToString("dddd, MMMM d, yyyy", CalendarDateFormat.Current) + Environment.NewLine +
        (HasDailyTrades ? string.Join(Environment.NewLine, DailySummaries.Select(s => $"P/L: {s.AmountText}; {s.TradeCountText}"))
            : IsBusy ? "Loading daily results…" : IsDataLoaded ? "0 Trades" : "Daily results not loaded.");
    public string AccessibleName => $"{Date.ToString("dddd, MMMM d, yyyy", CalendarDateFormat.Current)}" +
        (IsToday ? ", today" : "") + (IsInDisplayedMonth ? "" : ", adjacent month") +
        (IsSelected ? ", selected" : "") +
        ". " + (ShowsWeeklySummary ? WeeklyDescription
            : HasDailyTrades ? "Daily: " + string.Join(" ", DailySummaries.Select(s => s.Description))
            : IsDataLoaded ? "No closed Trades on this date." : "Summary not loaded.") +
        (JournalAccessibleDescription.Length == 0 ? "" : " " + JournalAccessibleDescription);
}

public enum CalendarPagePresentation { Idle, Loading, Ready }

public sealed record CalendarWeekRow(IReadOnlyList<CalendarDayCell> Days);
public sealed record CalendarAccountOption(Guid? Id, string Name);

/// <summary>Month navigation and presentation of the reader's currency-specific daily and weekly metrics.</summary>
public sealed partial class CalendarViewModel : ObservableObject
{
    private readonly ITradingCalendarReader _reader;
    private readonly ITradingCalendarDayReader _dayReader;
    private readonly ITradingAccountReader _accountReader;
    private static readonly CalendarAccountOption AllAccounts = new(null, "All accounts");
    private const string AllCurrencies = "All currencies";
    private CalendarAccountOption _selectedAccount = AllAccounts;
    private IReadOnlyList<CalendarAccountOption> _accounts = [AllAccounts];
    private string _selectedCurrency = AllCurrencies;
    private IReadOnlyList<string> _currencies = [AllCurrencies];
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CalendarViewModel> _logger;
    private ReadCancellation? _loadCancellation;
    private long _generation;
    private bool _isActive, _isLoading, _hasPresentedPage;
    private CalendarPagePresentation _pagePresentation;
    internal static readonly DateOnly MinimumMonth = DateOnly.MinValue;
    internal static readonly DateOnly MaximumMonth = new(9999, 11, 1);
    private DateOnly _month;
    private DateOnly _markedDate;
    private DateOnly? _pendingMonth, _failedMonth;
    private bool _visibleFinancialsInvalidated;
    private DateOnly NavigationMonth => _pendingMonth ?? _month;
    private IReadOnlyList<CalendarWeekRow> _weeks = [];
    private TradingCalendarMonth? _monthData;
    private IReadOnlyList<CalendarMonthlyPnlSummary> _monthlySummaries = [];
    private string? _errorMessage;
    private ReadCancellation? _dayCancellation;
    private long _dayGeneration;
    private DateOnly? _selectedDate;
    private bool _isDayLoading;
    private string? _dayErrorMessage;
    private string? _loadNotice, _dayNotice;
    private TradingCalendarDayDetails? _dayDetails;
    private IReadOnlyList<CalendarDayPerformance> _dayPerformance = [];
    private IReadOnlyList<CalendarTradePresentation> _dayTrades = [];
    private IReadOnlyList<CalendarPnlSummary> _daySummaries = [];

    public CalendarViewModel(ITradingCalendarReader reader, TimeProvider timeProvider,
        ITradingCalendarDayReader dayReader, ITradingAccountReader accountReader,
        ILogger<CalendarViewModel>? logger = null,
        PersonalTradingJournal.Desktop.ViewModels.Trades.TradesViewModel? tradeEditor = null,
        IDailyJournalStatusReader? journalStatusReader = null,
        IDailyJournalRepository? journalRepository = null,
        PersonalTradingJournal.Desktop.Dialogs.IDialogService? journalDialogs = null,
        IDailyJournalDayReader? journalDayReader = null,
        PersonalTradingJournal.Desktop.ViewModels.Journals.JournalPreferences? journalPreferences = null,
        PersonalTradingJournal.Desktop.ViewModels.Journals.JournalRecoveryStore? journalRecovery = null)
    {
        _reader = reader;
        _dayReader = dayReader;
        _accountReader = accountReader;
        _timeProvider = timeProvider;
        _logger = logger ?? NullLogger<CalendarViewModel>.Instance;
        _journalStatusReader = journalStatusReader;
        _dayJournalReader = journalDayReader ?? journalRepository as IDailyJournalDayReader;
        InitializeDayJournal(journalRepository, journalDialogs, journalPreferences, journalRecovery);
        DateOnly today = LocalToday;
        _month = new(today.Year, today.Month, 1);
        SetGrid(new TradingCalendarQuery(_month.Year, _month.Month));
        PreviousCommand = new RelayCommand(() => Move(-1), () => NavigationMonth > MinimumMonth);
        NextCommand = new RelayCommand(() => Move(1), () => NavigationMonth < MaximumMonth);
        TodayCommand = new RelayCommand(() => NavigateToMonth(LocalToday));
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        CancelCommand = new RelayCommand(CancelRefresh, () => IsBusy);
        SelectDayCommand = new AsyncRelayCommand<CalendarDayCell>(SelectDayAsync,
            day => day is { IsVisibleInJournalFilter: true } && _isActive && !_pendingMonth.HasValue &&
                Weeks.SelectMany(w => w.Days).Contains(day),
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        RetryDayCommand = new AsyncRelayCommand(RefreshDayAsync, () => SelectedDate.HasValue,
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        CancelDayCommand = new RelayCommand(CancelDay, () => IsDayLoading);
        ViewTradeCommand = new AsyncRelayCommand<TradeListItem>(ViewTradeAsync,
            item => item is not null && _isActive && !IsDayLoading && !HasInlineWork && DayTrades.Any(row => row.Trade.Id == item.Id));
        InitializeInlineEditor(tradeEditor);
    }

    public DateOnly SelectedMonth => _month;
    public IReadOnlyList<CalendarAccountOption> Accounts { get => _accounts; private set => SetProperty(ref _accounts, value); }
    public CalendarAccountOption SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            if (HasInlineWork || value is null || value.Id == _selectedAccount.Id) return;
            if (!TryCloseInlineJournal()) { OnPropertyChanged(); return; }
            SetProperty(ref _selectedAccount, value);
            FiltersChanged();
        }
    }
    public IReadOnlyList<string> Currencies { get => _currencies; private set => SetProperty(ref _currencies, value); }
    public string SelectedCurrency
    {
        get => _selectedCurrency;
        set
        {
            if (HasInlineWork || string.IsNullOrWhiteSpace(value) || !SetProperty(ref _selectedCurrency, value)) return;
            FiltersChanged();
        }
    }
    public string MonthLabel => _month.ToString("MMMM yyyy", CalendarDateFormat.Current);
    public IReadOnlyList<CalendarWeekRow> Weeks { get => _weeks; private set => SetProperty(ref _weeks, value); }
    public TradingCalendarMonth? MonthData => _monthData;
    public IReadOnlyList<CalendarMonthlyPnlSummary> MonthlySummaries => _monthlySummaries;

    private void ClearMonthData()
    {
        if (_monthData is null) return;
        _monthData = null;
        _monthlySummaries = [];
        NotifyMonthDataChanged();
    }

    private void NotifyMonthDataChanged()
    {
        OnPropertyChanged(nameof(MonthData));
        OnPropertyChanged(nameof(MonthlySummaries));
        OnPropertyChanged(nameof(MonthlyStatusText));
        OnPropertyChanged(nameof(IsMonthEmpty));
    }
    public string MonthlyStatusText => MonthData is null ? "—" : MonthlySummaries.Count == 0 ? "No closed Trades" : "";
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (!SetProperty(ref _isLoading, value)) return;
            NotifyBusy();
            OnPropertyChanged(nameof(IsMonthEmpty));
        }
    }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public CalendarPagePresentation PagePresentation
    {
        get => _pagePresentation;
        private set => SetProperty(ref _pagePresentation, value);
    }
    public bool IsBusy => IsLoading || IsDayLoading || IsJournalLoading;
    public string AccessibleStatus => IsBusy ? "Loading Calendar data." : "Calendar ready.";
    public bool IsMonthEmpty => (!IsLoading || _pendingMonth.HasValue) && MonthData is { } month && !month.Currencies
        .SelectMany(c => c.Weeks).SelectMany(w => w.Days).Any(d => d.IsInDisplayedMonth && d.ClosedTradeCount > 0);
    public string? StatusMessage => IsLoading && !_pendingMonth.HasValue ? "Loading Calendar…" : _loadNotice;
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    public IRelayCommand PreviousCommand { get; }
    public IRelayCommand NextCommand { get; }
    public IRelayCommand TodayCommand { get; }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public IAsyncRelayCommand<CalendarDayCell> SelectDayCommand { get; }
    public IAsyncRelayCommand RetryDayCommand { get; }
    public IRelayCommand CancelDayCommand { get; }
    public IAsyncRelayCommand<TradeListItem> ViewTradeCommand { get; }
    public Task DayLoadTask { get; private set; } = Task.CompletedTask;
    public DateOnly? SelectedDate => _selectedDate;
    public bool HasSelectedDate => SelectedDate.HasValue;
    public string SelectedSession => SelectedDate is { } date && date != DateOnly.MaxValue
        ? CalendarDateFormat.SessionRange(new(date)) : "";
    public string SelectedDateLabel => SelectedDate?.ToString("dddd, MMMM d, yyyy", CalendarDateFormat.Current) ?? "";
    public TradingCalendarDayDetails? DayDetails { get => _dayDetails; private set => SetProperty(ref _dayDetails, value); }
    public IReadOnlyList<CalendarDayPerformance> DayPerformance { get => _dayPerformance; private set => SetProperty(ref _dayPerformance, value); }
    public IReadOnlyList<CalendarTradePresentation> DayTrades { get => _dayTrades; private set => SetProperty(ref _dayTrades, value); }
    public IReadOnlyList<CalendarPnlSummary> DaySummaries { get => _daySummaries; private set => SetProperty(ref _daySummaries, value); }
    public string? DayErrorMessage { get => _dayErrorMessage; private set => SetProperty(ref _dayErrorMessage, value); }
    public bool IsDayLoading
    {
        get => _isDayLoading;
        private set
        {
            if (!SetProperty(ref _isDayLoading, value)) return;
            CancelDayCommand.NotifyCanExecuteChanged();
            ViewTradeCommand.NotifyCanExecuteChanged();
            NotifyBusy();
            NotifyDayStatus();
        }
    }
    public string? DayStatusMessage => IsDayLoading ? "Loading day Trades…" : _dayNotice;
    public string DayTradeCountText => DayDetails is { } details ? $"{details.ClosedTradeCount} closed {(details.ClosedTradeCount == 1 ? "Trade" : "Trades")}" : "";
    public bool IsSelectedDayEmpty => !IsDayLoading && DayDetails?.ClosedTradeCount == 0;

    public Task ActivateAsync()
    {
        _isActive = true;
        return RefreshAsync(presentPage: !_hasPresentedPage);
    }
    public void Deactivate() { _isActive = false; ReleaseInlineJournal(); Cancel(); CancelDay(); CancelDayJournals(); }
    public Task RefreshAsync() => RefreshAsync(presentPage: true);
    private Task RefreshAsync(bool presentPage) => LoadTask = RefreshAllAsync(presentPage);
    public void OnDataCommitted()
    {
        if (!_isActive) return;
        if (_pendingMonth.HasValue || _failedMonth.HasValue) _visibleFinancialsInvalidated = true;
        _ = RefreshAsync(presentPage: false);
    }

    private Task RefreshAllAsync(bool presentPage)
    {
        if (HasInlineWork) { _inlineRefreshPending = true; return Task.CompletedTask; }
        DateOnly? target = _pendingMonth ?? _failedMonth;
        Task month = LoadAsync(target, presentPage: presentPage);
        long generation = _generation;
        // A navigation retry already reads the destination's journal markers in LoadAsync.
        Task page = target.HasValue ? month : Task.WhenAll(month, RefreshJournalStatusesAsync(includeDay: false));
        if (presentPage) page = CompletePagePresentationAsync(page, generation);
        return !target.HasValue && SelectedDate.HasValue ? Task.WhenAll(page, RefreshDayAsync()) : page;
    }

    private async Task CompletePagePresentationAsync(Task page, long generation)
    {
        try { await page; }
        finally
        {
            if (_isActive && _generation == generation && PagePresentation == CalendarPagePresentation.Loading)
            {
                bool ready = page.IsCompletedSuccessfully && MonthData is not null && ErrorMessage is null && JournalErrorMessage is null;
                if (ready) _hasPresentedPage = true;
                PagePresentation = ready ? CalendarPagePresentation.Ready : CalendarPagePresentation.Idle;
            }
        }
    }

    private void FiltersChanged()
    {
        _failedMonth = null;
        CancelDayJournals();
        CancelDay();
        ClearDayResults();
        ClearMonthData();
        SetGrid(new TradingCalendarQuery(_month.Year, _month.Month, SelectedAccount.Id));
        if (_isActive) _ = RefreshAsync(presentPage: false);
    }

    private void PublishAccounts(IReadOnlyList<AccountListItem> accounts, CalendarAccountOption requested)
    {
        var options = accounts.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Id)
            .Select(a => new CalendarAccountOption(a.Id, a.Name + (a.IsActive ? "" : " (inactive)"))).Prepend(AllAccounts).ToList();
        CalendarAccountOption? selected = options.FirstOrDefault(a => a.Id == requested.Id);
        if (selected is null)
        {
            selected = new(requested.Id, requested.Name.Replace(" (unavailable)", "", StringComparison.Ordinal) + " (unavailable)");
            options.Add(selected);
        }
        // Publish without invoking the selection setter and starting a second request.
        _selectedAccount = selected;
        Accounts = options;
        OnPropertyChanged(nameof(SelectedAccount));
    }

    private static string UnavailableAccountMessage => "The selected account is no longer available. Choose another account or All accounts.";

    // The marker follows the device calendar. Trade attribution stays with the trading session.
    private DateOnly LocalToday => DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);

    internal void RefreshTodayMarker()
    {
        var today = LocalToday;
        if (_markedDate == today) return;
        _markedDate = today;
        foreach (var week in Weeks)
            foreach (var day in week.Days)
                day.UpdateToday(today);
    }

    private void Move(int months)
    {
        DateOnly origin = NavigationMonth;
        if (months < 0 && origin == MinimumMonth) return;
        if (months > 0 && origin >= MaximumMonth) return;
        NavigateToMonth(origin.AddMonths(months));
    }

    public void NavigateToMonth(DateOnly month)
    {
        DateOnly first = new(month.Year, month.Month, 1);
        if (first > MaximumMonth || HasInlineWork || !TryCloseInlineJournal()) return;
        if (SelectedDate.HasValue)
        {
            CloseInlineDetails();
            ClearDaySelection();
        }
        if (_isActive)
        {
            if (first == _month && MonthData is not null && _pendingMonth.HasValue)
            {
                Cancel();
                LoadTask = ReconcileVisibleMonthAsync();
                return;
            }
            // Month navigation loads only the destination. Keep the published month intact until it is ready.
            LoadTask = LoadAsync(first, refreshAccounts: MonthData is null);
            return;
        }
        if (_month != first) ClearMonthData();
        _month = first;
        SetGrid(new TradingCalendarQuery(first.Year, first.Month), MonthData);
        NotifyMonthChanged();
    }

    private void NotifyMonthChanged()
    {
        OnPropertyChanged(nameof(SelectedMonth));
        OnPropertyChanged(nameof(MonthLabel));
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private void SetPendingMonth(DateOnly? month)
    {
        if (_pendingMonth == month) return;
        _pendingMonth = month;
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        SelectDayCommand.NotifyCanExecuteChanged();
    }

    private void SetGrid(TradingCalendarQuery query, TradingCalendarMonth? data = null)
    {
        EnsureJournalGrid(query);
        DateOnly today = LocalToday;
        _markedDate = today;
        var existing = Weeks.SelectMany(w => w.Days).ToDictionary(d => d.Date);
        var daily = data?.Currencies.SelectMany(c => c.Weeks.SelectMany(w => w.Days)
            .Where(d => d.Metrics is not null)
            .Select(d => (d.Date, Summary: new CalendarPnlSummary(c.Currency, d.Metrics!,
                d.IsInDisplayedMonth))))
            .ToLookup(d => d.Date);
        var weekly = data?.Currencies.SelectMany(c => c.Weeks.Where(w => w.Metrics is not null)
            .Select(w => (w.Monday, Summary: new CalendarPnlSummary(c.Currency, w.Metrics!))))
            .ToLookup(w => w.Monday);
        CalendarDayCell[] cells = Enumerable.Range(0, query.GridEnd.DayNumber - query.GridStart.DayNumber + 1)
            .Select(offset =>
            {
                DateOnly date = query.GridStart.AddDays(offset);
                bool inMonth = date.Year == query.MonthStart.Year && date.Month == query.MonthStart.Month;
                CalendarDayCell cell = existing.TryGetValue(date, out var previous) && previous.IsInDisplayedMonth == inMonth
                    ? previous : new(date, inMonth, date == today, date.DayOfWeek == DayOfWeek.Saturday);
                cell.SetJournalFilter(OnlyDaysWithoutCompletedJournal);
                cell.IsSelected = date == SelectedDate;
                cell.Update(date == today, data is not null, IsLoading && !_pendingMonth.HasValue, offset,
                    daily?[date].Select(d => d.Summary).OrderBy(s => s.Currency, StringComparer.Ordinal).ToArray() ?? [],
                    cell.IsSaturday ? weekly?[date.AddDays(-5)].Select(w => w.Summary)
                        .OrderBy(s => s.Currency, StringComparer.Ordinal).ToArray() ?? [] : []);
                cell.UpdateJournal(_journalStatuses.GetValueOrDefault(date), _journalStatusesLoaded);
                return cell;
            }).ToArray();
        if (!Weeks.SelectMany(w => w.Days).SequenceEqual(cells))
            Weeks = Enumerable.Range(0, cells.Length / 7)
                .Select(row => new CalendarWeekRow(Array.AsReadOnly(cells.Skip(row * 7).Take(7).ToArray())))
                .ToArray();
        OnPropertyChanged(nameof(JournalFilterStatus));
    }

    private Task ReconcileVisibleMonthAsync()
    {
        // A filter change clears the visible financials, and an account change also clears its journal markers.
        Task markers = Task.CompletedTask;
        if (IsJournalLoading) markers = _visibleJournalLoad;
        else if (MonthData is null && !_journalStatusesLoaded)
            markers = RefreshJournalStatusesAsync(includeDay: false);

        Task financials = MonthData is null || _visibleFinancialsInvalidated
            ? LoadAsync(reconcileVisible: true) : Task.CompletedTask;
        return Task.WhenAll(financials, markers);
    }

    private async Task LoadAsync(DateOnly? navigationMonth = null, bool refreshAccounts = true, bool presentPage = false,
        bool reconcileVisible = false)
    {
        long generation = ++_generation;
        PagePresentation = presentPage && _isActive ? CalendarPagePresentation.Loading : CalendarPagePresentation.Idle;
        _loadCancellation?.Cancel();
        using var cancellation = new ReadCancellation();
        _loadCancellation = cancellation;
        SetPendingMonth(navigationMonth);
        if (!reconcileVisible) _failedMonth = null;
        DateOnly requestedMonth = navigationMonth ?? _month;
        CalendarAccountOption requestedAccount = SelectedAccount;
        string requestedCurrency = SelectedCurrency;
        _loadNotice = null;
        var query = new TradingCalendarQuery(requestedMonth.Year, requestedMonth.Month, requestedAccount.Id);
        IsLoading = true;
        if (!navigationMonth.HasValue && !reconcileVisible)
        {
            ClearMonthData();
            SetGrid(query);
        }
        if (!reconcileVisible) ErrorMessage = null;
        OnPropertyChanged(nameof(StatusMessage));
        try
        {
            // SQLite's async provider can perform synchronous work; keep it off the dispatcher.
            var loaded = await Task.Run(async () =>
            {
                var accounts = refreshAccounts || requestedAccount.Id.HasValue
                    ? await _accountReader.GetAllAsync(cancellation.Token) : null;
                TradingCalendarMonth? month = requestedAccount.Id is { } id && accounts is not null && !accounts.Any(a => a.Id == id)
                    ? null : await _reader.GetAsync(query, cancellation.Token);
                var markers = navigationMonth.HasValue && month is not null && _journalStatusReader is not null
                    ? await ReadJournalGridAsync(query, cancellation.Token) : null;
                return (accounts, month, markers);
            }, cancellation.Token);
            if (generation != _generation || cancellation.IsCancellationRequested || !_isActive) return;
            if (loaded.accounts is not null && (refreshAccounts || loaded.month is null))
                PublishAccounts(loaded.accounts, requestedAccount);
            if (loaded.month is not { } source)
            {
                if (navigationMonth.HasValue || reconcileVisible)
                {
                    ClearMonthData();
                    CancelJournalStatuses();
                    SetGrid(new TradingCalendarQuery(_month.Year, _month.Month));
                }
                ErrorMessage = UnavailableAccountMessage;
                PagePresentation = CalendarPagePresentation.Idle;
                return;
            }
            TradingCalendarMonth result = requestedCurrency == AllCurrencies ? source
                : source with { Currencies = source.Currencies.Where(c => c.Currency == requestedCurrency).ToArray() };
            // Monthly totals can overflow. Calculate them before changing the displayed month or its markers.
            var summaries = TradingCalendarMonthlyPnl.From(result).Select(s => new CalendarMonthlyPnlSummary(s)).ToArray();
            _monthData = result;
            _monthlySummaries = summaries;
            _visibleFinancialsInvalidated = false;
            if (navigationMonth.HasValue)
            {
                // In-flight marker refreshes belong to the still-visible month until this commit.
                CancelJournalStatuses(preserveMarkers: true);
                _month = requestedMonth;
                _journalGridStart = query.GridStart;
                _journalGridEnd = query.GridEnd;
                _journalAccountId = requestedAccount.Id;
                _journalStatuses = loaded.markers ?? [];
                _journalStatusesLoaded = loaded.markers is not null;
                JournalErrorMessage = null;
            }
            SetGrid(query, result);
            NotifyMonthDataChanged();
            Currencies = source.Currencies.Select(c => c.Currency)
                .Concat(requestedCurrency == AllCurrencies ? [] : new[] { requestedCurrency })
                .Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).Prepend(AllCurrencies).ToArray();
            OnPropertyChanged(nameof(SelectedCurrency));
            if (navigationMonth.HasValue) NotifyMonthChanged();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (generation != _generation || !_isActive) return;
            _logger.LogError(exception, "Calendar month load failed");
            PagePresentation = CalendarPagePresentation.Idle;
            if (reconcileVisible) ClearMonthData();
            else _failedMonth = navigationMonth;
            ErrorMessage = _failedMonth is { } target
                ? $"{target.ToString("MMMM yyyy", CalendarDateFormat.Current)} could not be loaded. Select Refresh to retry."
                : "Calendar could not be loaded. Select Refresh to retry.";
        }
        finally
        {
            if (generation == _generation)
            {
                _loadCancellation = null;
                SetPendingMonth(null);
                IsLoading = false;
                if (!navigationMonth.HasValue)
                    SetGrid(new TradingCalendarQuery(_month.Year, _month.Month), MonthData);
                OnPropertyChanged(nameof(StatusMessage));
            }
        }
        if (generation == _generation && navigationMonth.HasValue && _failedMonth.HasValue)
            await ReconcileVisibleMonthAsync();
    }

    private void Cancel()
    {
        PagePresentation = CalendarPagePresentation.Idle;
        if (!_pendingMonth.HasValue || !_isActive) CancelJournalStatuses();
        SetPendingMonth(null);
        _failedMonth = null;
        _generation++;
        _loadCancellation?.Cancel();
        _loadCancellation = null;
        IsLoading = false;
        SetGrid(new TradingCalendarQuery(_month.Year, _month.Month), MonthData);
        OnPropertyChanged(nameof(StatusMessage));
    }

    private void CancelRefresh()
    {
        bool cancellingNavigation = _pendingMonth.HasValue;
        CancelDayJournals();
        Cancel();
        CancelDay();
        if (cancellingNavigation) LoadTask = ReconcileVisibleMonthAsync();
        _loadNotice = cancellingNavigation
            ? $"Month change cancelled. Showing {MonthLabel}. Choose the destination month again to retry."
            : "Calendar refresh cancelled. Select Refresh to retry.";
        OnPropertyChanged(nameof(StatusMessage));
    }

    private void NotifyBusy()
    {
        CancelCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(AccessibleStatus));
    }

    private Task SelectDayAsync(CalendarDayCell? day)
    {
        if (HasInlineWork || _pendingMonth.HasValue || day is not { IsVisibleInJournalFilter: true } || !_isActive ||
            !Weeks.SelectMany(w => w.Days).Contains(day)) return Task.CompletedTask;
        if (day.Date != SelectedDate && !TryCloseInlineJournal()) return Task.CompletedTask;
        PagePresentation = CalendarPagePresentation.Idle;
        if (_failedMonth.HasValue)
        {
            _failedMonth = null;
            ErrorMessage = null;
        }
        CloseInlineDetails();
        _selectedDate = day.Date;
        NotifySelection();
        return RefreshDayAsync();
    }

    private Task RefreshDayAsync()
    {
        if (HasInlineWork) { _inlineRefreshPending = true; return Task.CompletedTask; }
        return DayLoadTask = SelectedDate is { } date ? Task.WhenAll(LoadDayAsync(date), RefreshDayJournalsAsync()) : Task.CompletedTask;
    }

    private async Task LoadDayAsync(DateOnly date)
    {
        long generation = ++_dayGeneration;
        _dayCancellation?.Cancel();
        using var cancellation = new ReadCancellation();
        _dayCancellation = cancellation;
        Guid? requestedAccount = SelectedAccount.Id;
        string requestedCurrency = SelectedCurrency;
        ClearDayResults();
        IsDayLoading = true;
        try
        {
            TradingCalendarDayDetails? source = await Task.Run(async () =>
            {
                if (requestedAccount is { } id && !(await _accountReader.GetAllAsync(cancellation.Token)).Any(a => a.Id == id)) return null;
                return await _dayReader.GetAsync(TradingCalendarDayQuery.ForTradingDate(date, requestedAccount), cancellation.Token);
            }, cancellation.Token);
            if (generation != _dayGeneration || cancellation.IsCancellationRequested || !_isActive || SelectedDate != date) return;
            if (source is null)
            {
                DayErrorMessage = UnavailableAccountMessage;
                return;
            }
            TradingCalendarDayDetails result = requestedCurrency == AllCurrencies ? source : source with
            {
                Trades = source.Trades.Where(t => t.Currency == requestedCurrency).ToArray(),
                Currencies = source.Currencies.Where(c => c.Currency == requestedCurrency).ToArray(),
            };
            IReadOnlyList<CalendarDayPerformance> performance = CalendarDayPerformance.From(result.Trades);
            DayDetails = result;
            DayPerformance = performance;
            DayTrades = result.Trades.Select(t => new CalendarTradePresentation(t,
                result.Classifications.GetValueOrDefault(t.Id)) { Editor = TradeEditor, IsExpanded = t.Id == _inlineTradeId }).ToArray();
            if (_inlineTradeId.HasValue && !DayTrades.Any(t => t.Trade.Id == _inlineTradeId))
            {
                CloseInlineDetails();
                _dayNotice = "The edited Trade is no longer in this date or filter selection.";
            }
            DaySummaries = result.Currencies.Select(c => new CalendarPnlSummary(c.Currency, c.Metrics)).ToArray();
            ViewTradeCommand.NotifyCanExecuteChanged();
            await ReloadExpandedTradeAsync(generation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (generation != _dayGeneration || !_isActive) return;
            _logger.LogError(exception, "Calendar day load failed");
            DayErrorMessage = "Day Trades could not be loaded. Reopen this date to try again.";
        }
        finally
        {
            if (generation == _dayGeneration)
            {
                _dayCancellation = null;
                IsDayLoading = false;
                NotifyDayStatus();
            }
        }
    }

    private void CancelDay()
    {
        if (IsDayLoading) _dayNotice = "Day read cancelled. Reopen this date to try again.";
        _dayGeneration++;
        _dayCancellation?.Cancel();
        _dayCancellation = null;
        IsDayLoading = false;
        NotifyDayStatus();
    }

    private void ClearDayResults()
    {
        _dayNotice = null;
        DayDetails = null;
        DayPerformance = [];
        DayTrades = [];
        DaySummaries = [];
        DayErrorMessage = null;
        ViewTradeCommand.NotifyCanExecuteChanged();
        NotifyDayStatus();
    }

    private void ClearDaySelection()
    {
        CancelDayJournals();
        CancelDay();
        _selectedDate = null;
        ClearDayResults();
        NotifySelection();
    }

    private void NotifySelection()
    {
        foreach (CalendarDayCell cell in Weeks.SelectMany(w => w.Days)) cell.IsSelected = cell.Date == SelectedDate;
        OnPropertyChanged(nameof(SelectedDate));
        OnPropertyChanged(nameof(HasSelectedDate));
        OnPropertyChanged(nameof(SelectedDateLabel));
        OnPropertyChanged(nameof(SelectedSession));
        RetryDayCommand.NotifyCanExecuteChanged();
        NotifyJournalDay();
    }

    private void NotifyDayStatus()
    {
        OnPropertyChanged(nameof(DayStatusMessage));
        OnPropertyChanged(nameof(DayTradeCountText));
        OnPropertyChanged(nameof(IsSelectedDayEmpty));
    }
}
