using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed class DashboardLoadingTests
{
    [Fact]
    public async Task FirstReadShowsSkeletonUntilAnalyticsAndRecentTradesComplete()
    {
        var recent = new FakeTradeListReader();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = new TaskCompletionSource<IReadOnlyList<TradeListItem>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        recent.EnqueueBehavior(_ => { entered.SetResult(); return page.Task; });
        var vm = new DashboardViewModel(new FakeDashboardAnalyticsReader(), TimeProvider.System, recent, new FakeTradingAccountReader());

        Assert.False(vm.ShowLoadingSkeleton);
        Task load = vm.ActivateAsync();
        await entered.Task;
        Assert.True(vm.ShowLoadingSkeleton);
        Assert.True(vm.CancelCommand.CanExecute(null));
        Assert.False(vm.HasSnapshot);
        Assert.Null(vm.Selected);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.HasNoRecentTrades);

        page.SetResult([]);
        await load;
        Assert.True(vm.HasSnapshot);
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.False(vm.IsLoading);
        Assert.True(vm.IsEmpty);
        Assert.True(vm.HasNoRecentTrades);
    }

    [Fact]
    public async Task RefreshRetainsOnlyTheSameScopeWhileReadingAndFailureCanBeRetried()
    {
        var snapshot = DashboardMetricCalculator.Calculate([DashboardViewModelTests.Fact(10m)]);
        var reader = new FakeDashboardAnalyticsReader { Read = (_, _) => Task.FromResult(snapshot) };
        var vm = new DashboardViewModel(reader, TimeProvider.System, new FakeTradeListReader(), new FakeTradingAccountReader());
        await vm.ActivateAsync();
        var previous = Assert.IsType<DashboardCurrencyPresentation>(vm.Selected);

        var refresh = new TaskCompletionSource<DashboardAnalyticsSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Read = (_, _) => refresh.Task;
        Task load = vm.RefreshAsync();
        Assert.True(vm.IsLoading);
        Assert.True(vm.HasSnapshot);
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.Same(previous, vm.Selected);
        Assert.Contains("previous results", vm.StatusMessage);

        refresh.SetException(new InvalidOperationException("test failure"));
        await load;
        Assert.False(vm.HasSnapshot);
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.Null(vm.Selected);
        Assert.False(vm.IsEmpty);
        Assert.NotNull(vm.ErrorMessage);

        var retry = new TaskCompletionSource<DashboardAnalyticsSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Read = (_, _) => retry.Task;
        load = vm.RefreshAsync();
        Assert.Null(vm.ErrorMessage);
        Assert.True(vm.ShowLoadingSkeleton);
        retry.SetResult(snapshot);
        await load;
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.True(vm.HasSnapshot);
        Assert.Equal(10m, vm.Selected!.Source!.Metrics.Net.Total);
    }

    [Fact]
    public async Task ChangedFiltersHidePreviousDataAndCancellationCannotPublishLateResults()
    {
        var snapshot = DashboardMetricCalculator.Calculate([DashboardViewModelTests.Fact(10m)]);
        var reader = new FakeDashboardAnalyticsReader { Read = (_, _) => Task.FromResult(snapshot) };
        var vm = new DashboardViewModel(reader, TimeProvider.System, new FakeTradeListReader(), new FakeTradingAccountReader());
        await vm.ActivateAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new TaskCompletionSource<DashboardAnalyticsSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Read = (_, _) => { entered.SetResult(); return late.Task; };
        vm.Period = DashboardPeriod.Month;
        Task loading = vm.LoadTask;
        await entered.Task;
        Assert.True(vm.ShowLoadingSkeleton);
        Assert.False(vm.HasSnapshot);
        Assert.Null(vm.Selected);
        vm.CancelCommand.Execute(null);
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.Contains("cancelled", vm.StatusMessage);
        late.SetResult(snapshot);
        await loading;
        Assert.False(vm.HasSnapshot);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.HasNoRecentTrades);
        Assert.Null(vm.Selected);
    }
}
