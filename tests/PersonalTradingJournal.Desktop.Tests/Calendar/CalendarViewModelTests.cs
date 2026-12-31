using System.Collections.Concurrent;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Domain.Accounts;

namespace PersonalTradingJournal.Desktop.Tests.CalendarPage;

public sealed class CalendarViewModelTests
{
    [Theory]
    [InlineData(2021, 2, 4, "2021-02-01", "2021-02-28")]
    [InlineData(2026, 9, 5, "2026-08-31", "2026-10-04")]
    [InlineData(2026, 8, 6, "2026-07-27", "2026-09-06")]
    public async Task CompleteMonthGridHasFourFiveOrSixMondaySundayRows(
        int year, int month, int rows, string first, string last)
    {
        var vm = new CalendarViewModel(new ImmediateReader(), new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero)), new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
        while (vm.SelectedMonth.Year * 12 + vm.SelectedMonth.Month < year * 12 + month)
            vm.NextCommand.Execute(null);
        while (vm.SelectedMonth.Year * 12 + vm.SelectedMonth.Month > year * 12 + month)
            vm.PreviousCommand.Execute(null);
        await vm.ActivateAsync();

        Assert.Equal(rows, vm.Weeks.Count);
        Assert.Equal(DateOnly.Parse(first), vm.Weeks[0].Days[0].Date);
        Assert.Equal(DateOnly.Parse(last), vm.Weeks[^1].Days[^1].Date);
        Assert.All(vm.Weeks, week =>
        {
            Assert.Equal(7, week.Days.Count);
            Assert.Equal(DayOfWeek.Monday, week.Days[0].Date.DayOfWeek);
            Assert.Equal(DayOfWeek.Sunday, week.Days[6].Date.DayOfWeek);
            Assert.Single(week.Days, day => day.IsSaturday);
        });
        Assert.NotNull(vm.MonthData);
        Assert.Null(vm.ErrorMessage);
    }

    [Theory]
    [InlineData("Europe/Sofia", 30)]
    [InlineData("America/New_York", 29)]
    [InlineData("Asia/Tokyo", 30)]
    public void TodayFollowsTheLocalCalendarIndependentlyOfTheTradingSession(string zoneId, int localDay)
    {
        var clock = new CalendarTestClock(new(2026, 12, 29, 22, 33, 0, TimeSpan.Zero), zoneId);
        var vm = new CalendarViewModel(new ImmediateReader(), clock, new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());

        Assert.Equal(new DateOnly(2026, 12, 29), TradingTimePolicy.TradingDate(clock.Instant));
        var today = Assert.Single(vm.Weeks.SelectMany(w => w.Days), day => day.IsToday);
        Assert.Equal(new DateOnly(2026, 12, localDay), today.Date);
    }

    [Fact]
    public async Task TodayUsesLocalDateAndRestoresCurrentMonth()
    {
        // Already October in Sofia, still the September 30 session in New York.
        var clock = new CalendarTestClock(new(2026, 9, 30, 21, 30, 0, TimeSpan.Zero), "Europe/Sofia");
        var accounts = new FakeTradingAccountReader();
        var vm = new CalendarViewModel(new ImmediateReader(), clock, new FakeTradingCalendarDayReader(), accounts);
        Assert.Equal(new DateOnly(2026, 10, 1), vm.SelectedMonth);
        Assert.Single(vm.Weeks.SelectMany(w => w.Days), day => day.IsToday && day.Date.Day == 1);
        await vm.ActivateAsync();
        vm.PreviousCommand.Execute(null);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2026, 9, 1), vm.SelectedMonth);
        vm.TodayCommand.Execute(null);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2026, 10, 1), vm.SelectedMonth);
        Assert.Equal(vm.SelectedMonth.ToString("MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture), vm.MonthLabel);
        Assert.Equal(1, accounts.CallCount);
    }

    [Fact]
    public async Task MonthNavigationChecksTheSelectedAccountAndKeepsUnavailableDistinctFromEmpty()
    {
        var account = new AccountListItem(Guid.NewGuid(), "Historical", TradingAccountType.Personal, null, null, "USD", 0m, false);
        var accounts = new FakeTradingAccountReader();
        var clock = new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero));
        var vm = new CalendarViewModel(new ImmediateReader(), clock, new FakeTradingCalendarDayReader(), accounts);
        accounts.EnqueueResult([account]);
        await vm.ActivateAsync();
        accounts.EnqueueResult([account]);
        vm.SelectedAccount = vm.Accounts.Single(a => a.Id == account.Id);
        await vm.LoadTask;

        var options = vm.Accounts;
        accounts.EnqueueResult([account]);
        vm.NextCommand.Execute(null);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2026, 10, 1), vm.SelectedMonth);
        Assert.True(vm.IsMonthEmpty);
        Assert.Same(options, vm.Accounts);

        accounts.EnqueueResult([]);
        vm.NextCommand.Execute(null);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2026, 10, 1), vm.SelectedMonth);
        Assert.Equal(account.Id, vm.SelectedAccount.Id);
        Assert.Contains("(unavailable)", vm.SelectedAccount.Name);
        Assert.Contains("no longer available", vm.ErrorMessage);
        Assert.Null(vm.MonthData);
        Assert.False(vm.IsMonthEmpty);
    }

    [Fact]
    public void TodayRefreshesHighlightAfterLocalMidnightWithinSameMonth()
    {
        var clock = new CalendarTestClock(new(2026, 12, 29, 21, 59, 59, TimeSpan.Zero), "Europe/Sofia");
        var vm = new CalendarViewModel(new ImmediateReader(), clock, new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
        Assert.Single(vm.Weeks.SelectMany(w => w.Days), day => day.IsToday && day.Date.Day == 29);
        clock.Instant = clock.Instant.AddSeconds(1);
        vm.TodayCommand.Execute(null);
        Assert.Single(vm.Weeks.SelectMany(w => w.Days), day => day.IsToday && day.Date.Day == 30);
    }

    [Fact]
    public async Task RapidMonthChangeKeepsGridAndDiscardsLateOldResult()
    {
        var reader = new DelayedReader();
        var vm = new CalendarViewModel(reader, new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero)), new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
        Task september = vm.ActivateAsync();
        await reader.Seen(new(2026, 9, 1));
        Assert.True(vm.IsLoading);
        Assert.Equal(CalendarPagePresentation.Loading, vm.PagePresentation);
        Assert.Equal(5, vm.Weeks.Count);
        Assert.Null(vm.MonthData);

        vm.NextCommand.Execute(null);
        Assert.Equal(CalendarPagePresentation.Idle, vm.PagePresentation);
        Task october = vm.LoadTask;
        await reader.Seen(new(2026, 10, 1));
        Assert.Equal(new DateOnly(2026, 9, 1), vm.SelectedMonth);
        Assert.Equal(new DateOnly(2026, 8, 31), vm.Weeks[0].Days[0].Date);
        Assert.Null(vm.MonthData);
        vm.NextCommand.Execute(null); // The next click advances from the pending October request.
        Task november = vm.LoadTask;
        await reader.Seen(new(2026, 11, 1));
        reader.Complete(new(2026, 11, 1));
        await november;
        reader.Complete(new(2026, 10, 1));
        await october;
        Assert.Equal(new DateOnly(2026, 11, 1), vm.SelectedMonth);
        Assert.Equal(vm.SelectedMonth, vm.MonthData!.MonthStart);
        reader.Complete(new(2026, 9, 1));
        await september;
        Assert.Equal(CalendarPagePresentation.Idle, vm.PagePresentation);
        Assert.Equal(new DateOnly(2026, 11, 1), vm.MonthData!.MonthStart);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task EmptyErrorCancellationAndRetryRetainUsableDates()
    {
        var reader = new DelayedReader();
        var vm = new CalendarViewModel(reader, new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero)), new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
        Task first = vm.ActivateAsync();
        await reader.Seen(new(2026, 9, 1));
        vm.CancelCommand.Execute(null);
        Assert.False(vm.IsLoading);
        Assert.Equal(5, vm.Weeks.Count);
        reader.Complete(new(2026, 9, 1));
        await first;
        Assert.Null(vm.MonthData);
        Assert.Equal(CalendarPagePresentation.Idle, vm.PagePresentation);
        vm.Deactivate();
        await vm.ActivateAsync();
        Assert.Equal(CalendarPagePresentation.Ready, vm.PagePresentation);

        vm.NextCommand.Execute(null);
        await reader.Seen(new(2026, 10, 1));
        reader.Fail(new(2026, 10, 1));
        await vm.LoadTask;
        Assert.NotNull(vm.ErrorMessage);
        Assert.Equal(new DateOnly(2026, 9, 1), vm.SelectedMonth);
        Assert.NotEmpty(vm.Weeks);
        Assert.Equal(CalendarPagePresentation.Idle, vm.PagePresentation);

        var recovered = new CalendarViewModel(new ImmediateReader(), new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero)), new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
        await recovered.ActivateAsync();
        Assert.Empty(recovered.MonthData!.Currencies);
        Assert.Null(recovered.ErrorMessage);
        Assert.Equal(5, recovered.Weeks.Count);
    }

    [Fact]
    public async Task OnlyFirstSuccessfulActivationAndManualRefreshPresentThePage()
    {
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync(journalStatusReader: new FakeDailyJournalRepository());
        Assert.Equal(CalendarPagePresentation.Ready, vm.PagePresentation);
        var changes = new ConcurrentQueue<CalendarPagePresentation>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.PagePresentation)) changes.Enqueue(vm.PagePresentation);
        };

        vm.OnlyDaysWithoutCompletedJournal = true;
        await vm.SelectDayCommand.ExecuteAsync(CalendarDayDetailsTests.Cell(vm, new(2026, 9, 8)));
        vm.SelectedCurrency = "EUR";
        await vm.LoadTask;
        vm.OnDataCommitted();
        await vm.LoadTask;
        vm.OnJournalCommitted();
        await vm.JournalLoadTask;
        vm.Deactivate();
        await vm.ActivateAsync();
        Assert.Equal(new[] { CalendarPagePresentation.Idle }, changes.ToArray());

        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(new[] { CalendarPagePresentation.Idle, CalendarPagePresentation.Loading, CalendarPagePresentation.Ready },
            changes.ToArray());
    }

    // Keep cancellation in flight while the obsolete load completes and releases
    // its owner. A second Deactivate must never cancel a disposed source.
    [Fact]
    public async Task CompletedLoadCannotDisposeCancellationStillOwnedByDeactivate()
    {
        using var releaseCancel = new ManualResetEventSlim();
        var cancelEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new CompletingDuringCancelReader(cancelEntered, releaseCancel);
        var vm = new CalendarViewModel(reader, new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero)),
            new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
        Task load = vm.ActivateAsync();
        await reader.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Task deactivate = Task.Run(vm.Deactivate);
        Exception? secondDeactivate = null;
        try
        {
            await cancelEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(reader.Token.IsCancellationRequested);
            reader.Complete();
            await load.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Null(vm.MonthData); // Obsolete completed data must not publish.
            secondDeactivate = Record.Exception(vm.Deactivate);
        }
        finally
        {
            releaseCancel.Set();
            await deactivate.WaitAsync(TimeSpan.FromSeconds(10));
            reader.Registration.Dispose();
        }
        Assert.Null(secondDeactivate);
        await vm.ActivateAsync();
        Assert.NotNull(vm.MonthData);
        Assert.False(vm.IsLoading);
        vm.Deactivate();
    }

    private sealed class CompletingDuringCancelReader(TaskCompletionSource entered, ManualResetEventSlim release) : ITradingCalendarReader
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<TradingCalendarMonth> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TradingCalendarQuery? _query;
        internal CancellationToken Token;
        internal CancellationTokenRegistration Registration;
        public Task<TradingCalendarMonth> GetAsync(TradingCalendarQuery query, CancellationToken cancellationToken = default)
        {
            if (_query is not null) return Task.FromResult(Empty(query));
            _query = query; Token = cancellationToken;
            Registration = cancellationToken.Register(() =>
            {
                entered.TrySetResult();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)), "Controlled cancellation was not released.");
            });
            Started.TrySetResult();
            return _result.Task; // Explicitly completes after cancellation, as a store may do.
        }
        internal void Complete() => _result.SetResult(Empty(_query!));
    }

    private static TradingCalendarMonth Empty(TradingCalendarQuery query)
    {
        DateOnly[] dates = Enumerable.Range(0, query.GridEnd.DayNumber - query.GridStart.DayNumber + 1)
            .Select(i => query.GridStart.AddDays(i)).ToArray();
        return new(query.MonthStart, query.GridStart, query.GridEnd, dates, []);
    }

    private sealed class ImmediateReader : ITradingCalendarReader
    {
        public Task<TradingCalendarMonth> GetAsync(TradingCalendarQuery query, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(Empty(query)); }
    }

    private sealed class DelayedReader : ITradingCalendarReader
    {
        private readonly ConcurrentDictionary<DateOnly, TaskCompletionSource<TradingCalendarMonth>> _results = new();
        private readonly ConcurrentDictionary<DateOnly, TaskCompletionSource> _started = new();
        private readonly ConcurrentDictionary<DateOnly, TradingCalendarQuery> _queries = new();
        public Task Seen(DateOnly month) => _started.GetOrAdd(month, _ => NewSignal()).Task.WaitAsync(TimeSpan.FromSeconds(10));
        public Task<TradingCalendarMonth> GetAsync(TradingCalendarQuery query, CancellationToken cancellationToken = default)
        {
            _queries[query.MonthStart] = query;
            var result = _results.GetOrAdd(query.MonthStart, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
            _started.GetOrAdd(query.MonthStart, _ => NewSignal()).TrySetResult();
            // A store may finish after cancellation: the ViewModel generation guard must still reject it.
            return result.Task;
        }
        public void Complete(DateOnly month) => _results[month].TrySetResult(Empty(_queries[month]));
        public void Fail(DateOnly month) => _results[month].TrySetException(new IOException("Synthetic failure"));
        private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class FixedClock(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }
}

internal sealed class CalendarTestClock(DateTimeOffset instant, string zoneId) : TimeProvider
{
    public DateTimeOffset Instant { get; set; } = instant;
    public override DateTimeOffset GetUtcNow() => Instant;
    public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
}
