using System.Globalization;
using System.IO;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Converters;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Trades;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Trades;

public sealed partial class TradesViewModelTests
{
    [Fact]
    public async Task ListFiltersRespectStatusAndSurviveScopeAndRefresh()
    {
        var reader = new FakeTradeListReader();
        var mistakes = new FakeTradingMistakeReader();
        var option = CreateTradingMistakeListItem(CreateTradingMistake("Late entry", active: false));
        mistakes.EnqueueResult([option]);
        mistakes.EnqueueResult([option with { Name = "Chasing" }]);
        mistakes.EnqueueResult([]);
        for (int n = 0; n < 14; n++) reader.EnqueuePage([CreateTradeListItem()], 45);
        var vm = CreateViewModel(tradeListReader: reader, tradingMistakeReader: mistakes);
        await vm.EnsureLoadedAsync();
        vm.FilterPeriod = TradePeriodFilter.Week;
        vm.FilterOutcome = TradeOutcomeFilter.Profit;
        vm.FilterDirection = TradeDirection.Short;
        vm.FilterMistake = vm.FilterMistakes.Single(m => m.Filter?.MistakeId == option.Id);
        vm.FilterStatus = TradeStatus.Open;
        await vm.FilterLoad;
        Assert.False(vm.CanFilterClosedTrades);
        Assert.Equal(TradeOutcomeFilter.All, vm.FilterOutcome);
        Assert.False(vm.HasClosurePeriod);
        await vm.NextTradePageCommand.ExecuteAsync(null);
        var filtered = reader.RequestedQueries[^1];
        Assert.Equal(2, filtered.PageNumber);
        Assert.Equal(TradeDirection.Short, filtered.Direction);
        Assert.Equal(TradeStatus.Open, filtered.Status);
        Assert.Equal(option.Id, filtered.Mistake!.MistakeId);
        Assert.True(vm.SetBreakdownScope(CohortContext(Guid.NewGuid())));
        await vm.EnsureLoadedAsync();
        var scoped = reader.RequestedQueries[^1];
        Assert.Null(scoped.Direction);
        Assert.Null(scoped.Status);
        Assert.Null(scoped.Mistake);
        await vm.ExitBreakdownScopeAsync();
        Assert.Equal(filtered, reader.RequestedQueries[^1]);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Chasing", vm.FilterMistake.Label);
        vm.InvalidateMistakeCatalog();
        await vm.EnsureLoadedAsync();
        Assert.Null(reader.RequestedQueries[^1].Mistake);
        Assert.Equal(1, vm.CurrentPage);
        vm.ClearFiltersCommand.Execute(null);
        await vm.FilterLoad;
        Assert.True(vm.CanFilterClosedTrades);
        Assert.False(vm.HasListFilters);
        Assert.Null(reader.RequestedQueries[^1].Status);
        Assert.Null(reader.RequestedQueries[^1].Direction);
    }

    [Theory]
    [InlineData(false, TradeListSortDirection.Ascending)]
    [InlineData(true, TradeListSortDirection.Descending)]
    public async Task FilterChangesKeepThePendingSizeSort(bool toggle, TradeListSortDirection expected)
    {
        var reader = new FakeTradeListReader();
        var row = CreateTradeListItem();
        reader.EnqueuePage([row], 40);
        var vm = CreateViewModel(tradeListReader: reader);
        await vm.EnsureLoadedAsync();
        if (toggle)
        {
            reader.EnqueuePage([row], 40);
            await vm.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Size);
        }
        reader.EnqueuePage([row], 40);
        await vm.NextTradePageCommand.ExecuteAsync(null);

        var sortRead = new TaskCompletionSource<TradeListPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var filteredRead = new TaskCompletionSource<TradeListPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.EnqueuePageBehavior((_, _) => sortRead.Task);
        reader.EnqueuePageBehavior((_, _) => { started.SetResult(); return filteredRead.Task; });
        reader.EnqueueResult([row]);

        var sorting = vm.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Size);
        vm.FilterDirection = TradeDirection.Long;
        var firstFilter = vm.FilterLoad;
        sortRead.SetResult(new([row], 1, 20, 40));
        await sorting;
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.FilterStatus = TradeStatus.Closed;
        filteredRead.SetResult(new([row], 1, 20, 40));
        await Task.WhenAll(firstFilter, vm.FilterLoad);

        Assert.Equal(new TradeListQuery(1, 20, TradeListSortColumn.Size, expected,
            direction: TradeDirection.Long, status: TradeStatus.Closed), reader.RequestedQueries[^1]);
        Assert.Equal(TradeListSortColumn.Size, vm.CurrentSortColumn);
        Assert.Equal(expected, vm.CurrentSortDirection);
        Assert.False(vm.IsTradeListLoading);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PendingSizeSortSurvivesExternalChangeDuringFilteredRead(bool staleReadFails)
    {
        var reader = new FakeTradeListReader();
        var row = CreateTradeListItem();
        reader.EnqueueResult([row]);
        var vm = CreateViewModel(tradeListReader: reader);
        await vm.EnsureLoadedAsync();

        var sortRead = new TaskCompletionSource<TradeListPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.EnqueuePageBehavior((_, _) => sortRead.Task);
        reader.EnqueuePageBehavior((_, _) =>
        {
            vm.InvalidateLoadedDataAfterExternalChange();
            return staleReadFails
                ? Task.FromException<TradeListPage>(new IOException("stale read"))
                : Task.FromResult(new TradeListPage([], 1, 20, 0));
        });
        reader.EnqueueResult([row]);

        var sorting = vm.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Size);
        vm.FilterDirection = TradeDirection.Long;
        sortRead.SetResult(new([row], 1, 20, 1));
        await Task.WhenAll(sorting, vm.FilterLoad);

        Assert.Equal(4, reader.CallCount);
        Assert.Equal(new TradeListQuery(1, 20, TradeListSortColumn.Size, TradeListSortDirection.Ascending,
            direction: TradeDirection.Long), reader.RequestedQueries[^2]);
        Assert.Equal(reader.RequestedQueries[^2], reader.RequestedQueries[^1]);
        Assert.Equal("↑", vm.SizeSortIndicator);
        Assert.Equal(row, Assert.Single(vm.RecentTrades));
        Assert.False(vm.IsTradeListLoading);
        Assert.False(vm.HasTradeListError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PendingSizeSortWaitsForAnchorUntilNavigation(bool navigateAway)
    {
        var reader = new FakeTradeListReader();
        var row = CreateTradeListItem();
        reader.EnqueueResult([row]);
        reader.EnqueueResult([row]);
        var vm = CreateViewModel(tradeListReader: reader);
        await vm.EnsureLoadedAsync();
        vm.FilterPeriod = TradePeriodFilter.Week;
        await vm.FilterLoad;

        var pending = new TaskCompletionSource<TradeListPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.EnqueuePageBehavior((_, _) => pending.Task);
        var sorting = vm.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Size);
        vm.AnchorDate = null;
        pending.SetResult(new([row], 1, 20, 1));
        await Task.WhenAll(sorting, vm.FilterLoad);
        Assert.False(vm.IsTradeListLoading);
        Assert.Empty(vm.RecentTrades);
        Assert.Contains("Select an anchor date", vm.EmptyTradeListMessage);
        if (navigateAway)
        {
            vm.DeactivateBrowse();
            vm.ActivateBrowse();
            await vm.EnsureLoadedAsync();
        }
        Assert.Equal(3, reader.CallCount);
        reader.EnqueueResult([row]);
        vm.AnchorDate = new DateTime(2026, 12, 15);
        await vm.FilterLoad;

        var restored = reader.RequestedQueries[^1];
        Assert.Equal(new DateOnly(2026, 12, 14), restored.ClosurePeriod!.First);
        Assert.Equal(navigateAway ? TradeListSortColumn.OpenedAtUtc : TradeListSortColumn.Size, restored.SortColumn);
        Assert.Equal(navigateAway ? TradeListSortDirection.Descending : TradeListSortDirection.Ascending, restored.SortDirection);
        Assert.Equal(restored.SortColumn, vm.CurrentSortColumn);
        Assert.False(vm.IsTradeListLoading);
    }

    [Fact]
    public void RMultipleUsesVerifiedNetAndPositiveRiskOnly()
    {
        var item = CreateTradeListItem() with { NetPnL = -75m, InitialRisk = 50m };
        Assert.Equal(-1.5m, item.RMultiple);
        Assert.Equal(0m, (item with { NetPnL = 0m }).RMultiple);
        Assert.Null((item with { NetPnL = null }).RMultiple);
        Assert.Null((item with { InitialRisk = null }).RMultiple);
        Assert.Null((item with { InitialRisk = 0m }).RMultiple);
        Assert.Null((item with { Status = TradeStatus.Open }).RMultiple);
        Assert.Null((item with { NetPnL = decimal.MaxValue, InitialRisk = 0.1m }).RMultiple);
    }

    [Fact]
    public async Task EditingInitialRiskUpdatesRowAndDetailTogether()
    {
        var row = CreateTradeListItem() with { NetPnL = 50m };
        var list = new FakeTradeListReader();
        list.EnqueueResult([row]);
        var details = new FakeTradeDetailReader();
        details.EnqueueResult(CreateTradeDetail(row));
        var vm = CreateViewModel(tradeListReader: list, tradeDetailReader: details, initialRiskStore: new RecordingRiskStore());
        await vm.EnsureLoadedAsync();
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        vm.OpenInitialRiskEditorCommand.Execute(null);
        vm.InitialRiskText = "25";
        await vm.SaveInitialRiskCommand.ExecuteAsync(null);
        Assert.Equal(2m, vm.SelectedTradeDetail!.RMultiple);
        Assert.Equal(2m, Assert.Single(vm.RecentTrades).RMultiple);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RiskSaveRejectsPreSaveSnapshotAndRetriesFailedReadOnReturn(bool refreshFails)
    {
        var row = CreateTradeListItem() with { NetPnL = 50m, InitialRisk = 50m };
        var updated = row with { InitialRisk = 25m };
        var list = new FakeTradeListReader();
        list.EnqueueResult([row]);
        var details = new FakeTradeDetailReader();
        details.EnqueueResult(CreateTradeDetail(row) with { InitialRisk = row.InitialRisk });
        var store = new RecordingRiskStore();
        var vm = CreateViewModel(tradeListReader: list, tradeDetailReader: details, initialRiskStore: store);
        await vm.EnsureLoadedAsync();
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        vm.OpenInitialRiskEditorCommand.Execute(null);
        vm.InitialRiskText = "25";

        var pending = new TaskCompletionSource<TradeListPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        list.EnqueuePageBehavior((_, _) => pending.Task);
        if (refreshFails) list.EnqueueException(new IOException("refresh failed"));
        list.EnqueueResult([updated]);
        var published = new List<decimal?>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.RecentTrades))
                published.AddRange(vm.RecentTrades.Select(item => item.RMultiple));
        };
        var sorting = vm.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Size);
        var saving = vm.SaveInitialRiskCommand.ExecuteAsync(null);
        Assert.Single(store.Writes);
        Assert.Equal(2m, vm.SelectedTradeDetail!.RMultiple);
        pending.SetResult(new([row], 1, 20, 1));
        await Task.WhenAll(sorting, saving);

        Assert.Equal(3, list.CallCount);
        Assert.Equal(list.RequestedQueries[1], list.RequestedQueries[2]);
        Assert.Equal(refreshFails, vm.HasTradeListError);
        Assert.Equal(2m, Assert.Single(vm.RecentTrades).RMultiple);
        Assert.DoesNotContain(1m, published);
        vm.DeactivateBrowse();
        vm.ActivateBrowse();
        vm.ResetTransientState();
        await vm.EnsureLoadedAsync();
        Assert.Equal(refreshFails ? 4 : 3, list.CallCount);
        Assert.Equal(2m, Assert.Single(vm.RecentTrades).RMultiple);
        Assert.False(vm.HasTradeListError);
        Assert.Single(store.Writes);
    }

    [Fact]
    public void DurationSpansClockChangesAndUsesTheCurrentInstantOnlyWhileOpen()
    {
        var start = new DateTimeOffset(2026, 11, 1, 1, 30, 0, TimeSpan.FromHours(-4));
        var end = new DateTimeOffset(2026, 11, 1, 1, 30, 0, TimeSpan.FromHours(-5));
        object Format(DateTimeOffset? close, DateTimeOffset now) =>
            new TradeDurationConverter().Convert([start, close!, now], typeof(string), null!, CultureInfo.InvariantCulture);
        Assert.Equal("01:00:00", Format(end, end.AddHours(3)));
        Assert.Equal("1d 01:00:01", Format(null, end.AddDays(1).AddSeconds(1)));
        Assert.Equal("00:00:00", Format(start, end));
        Assert.Equal("—", Format(null, start.AddMinutes(-1)));
    }

    [Fact]
    public void HiddenColumnsPersistAndResetIndependentlyOfTheme()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "TestResults", Guid.NewGuid().ToString("N")));
        try
        {
            var columns = new TradeColumns(directory.FullName);
            Assert.Equal(888d, columns.MinimumWidth);
            columns.Entry.IsVisible = false;
            columns.RMultiple.IsVisible = false;
            var restored = new TradeColumns(directory.FullName);
            Assert.False(restored.Entry.IsVisible);
            Assert.False(restored.RMultiple.IsVisible);
            Assert.Equal(750d, restored.MinimumWidth);
            restored.ResetCommand.Execute(null);
            Assert.All(new TradeColumns(directory.FullName).Options, o => Assert.True(o.IsVisible));
            File.WriteAllText(Path.Combine(directory.FullName, "trade-columns.json"), "{");
            var invalid = new TradeColumns(directory.FullName);
            Assert.NotNull(invalid.Warning);
            Assert.All(invalid.Options, o => Assert.True(o.IsVisible));
        }
        finally
        {
            File.Delete(Path.Combine(directory.FullName, "trade-columns.json"));
            directory.Delete();
        }
    }
}
