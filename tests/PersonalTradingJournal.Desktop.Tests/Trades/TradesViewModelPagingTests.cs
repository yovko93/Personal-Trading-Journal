using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Trades;

public sealed partial class TradesViewModelTests
{
    [Fact]
    public async Task SetupFilterRetainsIdentityAcrossImportAndBreakdownAndClearsDeletedSetup()
    {
        var setups = new FakeTradingSetupReader();
        var legacy = new PersonalTradingJournal.Application.Setups.TradingSetupListItem(
            Guid.NewGuid(), "Legacy", null, false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        setups.EnqueueResult([legacy]);
        setups.EnqueueResult([legacy with { Name = "Renamed" }]);
        setups.EnqueueResult([]);
        var reader = new FakeTradeListReader();
        reader.EnqueuePage([], 42);
        reader.EnqueuePage([], 42);
        var vm = CreateViewModel(tradeListReader: reader, tradingSetupReader: setups);
        await vm.EnsureLoadedAsync();
        await vm.NextTradePageCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.CurrentPage);
        vm.FilterSetup = vm.FilterSetups.Single(s => s.Id == legacy.Id);
        await vm.FilterLoad;
        Assert.Equal(1, vm.CurrentPage);
        Assert.Equal(legacy.Id, reader.RequestedQueries[^1].Setup!.SetupId);
        vm.InvalidateLoadedDataAfterExternalChange();
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Renamed", vm.FilterSetup.Label);
        Assert.Equal(legacy.Id, reader.RequestedQueries[^1].Setup!.SetupId);
        Assert.True(vm.SetBreakdownScope(CohortContext(Guid.NewGuid())));
        await vm.EnsureLoadedAsync();
        Assert.Null(reader.RequestedQueries[^1].Setup);
        await vm.ExitBreakdownScopeAsync();
        Assert.Equal(legacy.Id, reader.RequestedQueries[^1].Setup!.SetupId);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("All setups", vm.FilterSetup.Label);
        Assert.False(vm.HasListFilters);
        Assert.Null(reader.RequestedQueries[^1].Setup);
        vm.FilterSetup = vm.FilterSetups.Single(s => s.Label == "No setup assigned");
        await vm.FilterLoad;
        Assert.Equal(new TradeSetupFilter(null), reader.RequestedQueries[^1].Setup);
        vm.ClearFiltersCommand.Execute(null);
        await vm.FilterLoad;
        Assert.Null(reader.RequestedQueries[^1].Setup);
    }

    [Fact]
    public async Task InitialBrowseStateRequestsFirstTwentyTradesOpenedDescending()
    {
        var reader = new FakeTradeListReader();
        reader.EnqueuePage([], totalCount: 0);
        TradesViewModel viewModel = CreateViewModel(tradeListReader: reader);

        await viewModel.EnsureLoadedAsync();

        TradeListQuery query = Assert.Single(reader.RequestedQueries);
        Assert.Equal(1, viewModel.CurrentPage);
        Assert.Equal(20, viewModel.PageSize);
        Assert.Equal(0, viewModel.TotalPages);
        Assert.Equal(TradeListSortColumn.OpenedAtUtc, viewModel.CurrentSortColumn);
        Assert.Equal(TradeListSortDirection.Descending, viewModel.CurrentSortDirection);
        Assert.Equal(
            new TradeListQuery(
                1,
                20,
                TradeListSortColumn.OpenedAtUtc,
                TradeListSortDirection.Descending),
            query);
        Assert.False(viewModel.CanGoPrevious);
        Assert.False(viewModel.CanGoNext);
    }

    [Fact]
    public async Task NextAndPreviousLoadRequestedPagesAndRespectBoundaries()
    {
        var reader = new FakeTradeListReader();
        reader.EnqueuePage([CreateTradeListItem()], 45, pageNumber: 1);
        reader.EnqueuePage([CreateTradeListItem()], 45, pageNumber: 2);
        reader.EnqueuePage([CreateTradeListItem()], 45, pageNumber: 1);
        TradesViewModel viewModel = CreateViewModel(tradeListReader: reader);
        await viewModel.EnsureLoadedAsync();

        Assert.False(viewModel.CanGoPrevious);
        Assert.True(viewModel.CanGoNext);
        await viewModel.NextTradePageCommand.ExecuteAsync(null);
        Assert.Equal(2, viewModel.CurrentPage);
        Assert.True(viewModel.CanGoPrevious);
        Assert.True(viewModel.CanGoNext);

        await viewModel.PreviousTradePageCommand.ExecuteAsync(null);
        Assert.Equal(1, viewModel.CurrentPage);
        Assert.Equal([1, 2, 1], reader.RequestedQueries.Select(x => x.PageNumber));
    }

    [Fact]
    public async Task PagingAndSortingCommandsAreDisabledWhilePageLoads()
    {
        var reader = new FakeTradeListReader();
        reader.EnqueuePage([CreateTradeListItem()], 45);
        TradesViewModel viewModel = CreateViewModel(tradeListReader: reader);
        await viewModel.EnsureLoadedAsync();
        var release = new TaskCompletionSource<TradeListPage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        reader.EnqueuePageBehavior((_, cancellationToken) =>
            release.Task.WaitAsync(cancellationToken));

        Task load = viewModel.NextTradePageCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsTradeListLoading);
        Assert.False(viewModel.NextTradePageCommand.CanExecute(null));
        Assert.False(viewModel.PreviousTradePageCommand.CanExecute(null));
        Assert.False(viewModel.SortTradesCommand.CanExecute(
            TradeListSortColumn.Account));

        release.SetResult(new TradeListPage(
            [CreateTradeListItem()], 2, 20, 45));
        await load;
    }

    [Fact]
    public async Task FilterChangeRejectsPendingPageAndPausesDuringBreakdown()
    {
        var reader = new FakeTradeListReader();
        var initial = CreateTradeListItem();
        var stale = CreateTradeListItem();
        var current = CreateTradeListItem();
        reader.EnqueuePage([initial], 40);
        var vm = CreateViewModel(tradeListReader: reader);
        await vm.EnsureLoadedAsync();
        var pending = new TaskCompletionSource<TradeListPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.EnqueuePageBehavior((_, _) => pending.Task);
        Task next = vm.NextTradePageCommand.ExecuteAsync(null);
        var publishedIds = new List<Guid>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.RecentTrades))
                publishedIds.AddRange(vm.RecentTrades.Select(t => t.Id));
        };
        reader.EnqueuePage([current], 1);
        vm.FilterOutcome = TradeOutcomeFilter.Profit;
        pending.SetResult(new([stale], 2, 20, 40));
        await next;
        await vm.FilterLoad;
        Assert.Equal(1, vm.CurrentPage);
        Assert.DoesNotContain(stale.Id, publishedIds);
        Assert.Equal(current.Id, Assert.Single(vm.RecentTrades).Id);
        Assert.Equal(TradeOutcomeFilter.Profit, reader.RequestedQueries[^1].Outcome);

        var scope = CohortContext(initial.Id);
        Assert.True(vm.SetBreakdownScope(scope));
        await vm.EnsureLoadedAsync();
        Assert.Same(scope.Cohort, reader.RequestedQueries[^1].Cohort);
        Assert.Equal(TradeOutcomeFilter.All, reader.RequestedQueries[^1].Outcome);
        Assert.False(vm.ShowListFilters);
        await vm.ExitBreakdownScopeAsync();
        Assert.True(vm.ShowListFilters);
        Assert.Equal(TradeOutcomeFilter.Profit, reader.RequestedQueries[^1].Outcome);
        vm.ClearFiltersCommand.Execute(null);
        await vm.FilterLoad;
        Assert.False(vm.HasListFilters);
        Assert.Equal(TradeOutcomeFilter.All, reader.RequestedQueries[^1].Outcome);
    }

    [Fact]
    public async Task SortingUsesColumnDefaultsThenTogglesAndReturnsToPageOne()
    {
        var reader = new FakeTradeListReader();
        for (int index = 0; index < 5; index++)
        {
            reader.EnqueuePage([CreateTradeListItem()], 45);
        }

        TradesViewModel viewModel = CreateViewModel(tradeListReader: reader);
        await viewModel.EnsureLoadedAsync();
        await viewModel.NextTradePageCommand.ExecuteAsync(null);
        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Account);
        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Account);
        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.NetPnL);

        Assert.Equal(1, viewModel.CurrentPage);
        Assert.Equal(TradeListSortColumn.NetPnL, viewModel.CurrentSortColumn);
        Assert.Equal(TradeListSortDirection.Descending, viewModel.CurrentSortDirection);
        Assert.Equal(
            [
                new TradeListQuery(1, 20, TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Descending),
                new TradeListQuery(2, 20, TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Descending),
                new TradeListQuery(1, 20, TradeListSortColumn.Account, TradeListSortDirection.Ascending),
                new TradeListQuery(1, 20, TradeListSortColumn.Account, TradeListSortDirection.Descending),
                new TradeListQuery(1, 20, TradeListSortColumn.NetPnL, TradeListSortDirection.Descending),
            ],
            reader.RequestedQueries);
        Assert.Equal("↓", viewModel.NetPnLSortIndicator);
        Assert.Equal(string.Empty, viewModel.AccountSortIndicator);
    }

    [Fact]
    public async Task SizeSortTogglesAndSurvivesFiltersPagingAndScopeChanges()
    {
        var reader = new FakeTradeListReader();
        for (int i = 0; i < 8; i++) reader.EnqueuePage([CreateTradeListItem()], 45);
        var vm = CreateViewModel(tradeListReader: reader);
        await vm.EnsureLoadedAsync();
        await vm.NextTradePageCommand.ExecuteAsync(null);
        await vm.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Size);
        Assert.Equal(1, vm.CurrentPage);
        Assert.Equal("↑", vm.SizeSortIndicator);
        Assert.Empty(vm.OpenedAtUtcSortIndicator);
        await vm.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Size);
        Assert.Equal("↓", vm.SizeSortIndicator);
        vm.FilterOutcome = TradeOutcomeFilter.Profit;
        await vm.FilterLoad;
        await vm.NextTradePageCommand.ExecuteAsync(null);
        Assert.True(vm.SetBreakdownScope(CohortContext(Guid.NewGuid())));
        await vm.EnsureLoadedAsync();
        Assert.Empty(vm.SizeSortIndicator);
        await vm.ExitBreakdownScopeAsync();
        Assert.Equal("↓", vm.SizeSortIndicator);
        Assert.Equal(new TradeListQuery(2, 20, TradeListSortColumn.Size, TradeListSortDirection.Descending,
            outcome: TradeOutcomeFilter.Profit), reader.RequestedQueries[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingCatalogFilterOnScopeExitReturnsToFirstPage(bool account)
    {
        var references = new FakeManualTradeReferenceDataReader();
        references.EnqueueResult(CreateReferenceData());
        references.EnqueueResult(new([], []));
        var reader = new FakeTradeListReader();
        for (int i = 0; i < 5; i++) reader.EnqueuePage([CreateTradeListItem()], 45);
        var vm = CreateViewModel(references, tradeListReader: reader);
        await vm.EnsureLoadedAsync();
        if (account) vm.FilterAccount = vm.FilterAccounts[1];
        else vm.FilterInstrument = vm.FilterInstruments[1];
        await vm.FilterLoad;
        await vm.NextTradePageCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.CurrentPage);
        Assert.True(vm.SetBreakdownScope(CohortContext(Guid.NewGuid())));
        await vm.RefreshCommand.ExecuteAsync(null);
        await vm.ExitBreakdownScopeAsync();
        Assert.False(vm.HasListFilters);
        Assert.Equal(1, reader.RequestedQueries[^1].PageNumber);
    }

    [Fact]
    public async Task ClearingDatePromptsForInputWithoutReportingAnEmptySearch()
    {
        var reader = new FakeTradeListReader();
        var vm = CreateViewModel(tradeListReader: reader);
        await vm.EnsureLoadedAsync();
        vm.FilterPeriod = TradePeriodFilter.Week;
        await vm.FilterLoad;
        int calls = reader.CallCount;
        vm.AnchorDate = null;
        await vm.FilterLoad;
        Assert.Equal(calls, reader.CallCount);
        Assert.Empty(vm.ClosureSummary);
        Assert.Contains("Select an anchor date", vm.EmptyTradeListMessage);
        vm.AnchorDate = new DateTime(2026, 12, 15);
        await vm.FilterLoad;
        Assert.Equal(calls + 1, reader.CallCount);
        Assert.Contains("No Trades match", vm.EmptyTradeListMessage);
    }

    [Fact]
    public async Task RefreshPreservesCurrentPageAndSort()
    {
        var reader = new FakeTradeListReader();
        for (int index = 0; index < 5; index++)
        {
            reader.EnqueuePage([CreateTradeListItem()], 45);
        }

        TradesViewModel viewModel = CreateViewModel(tradeListReader: reader);
        await viewModel.EnsureLoadedAsync();
        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.NetPnL);
        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.NetPnL);
        await viewModel.NextTradePageCommand.ExecuteAsync(null);

        await viewModel.RefreshCommand.ExecuteAsync(null);

        TradeListQuery refresh = reader.RequestedQueries[^1];
        Assert.Equal(2, refresh.PageNumber);
        Assert.Equal(TradeListSortColumn.NetPnL, refresh.SortColumn);
        Assert.Equal(TradeListSortDirection.Ascending, refresh.SortDirection);
    }

    [Fact]
    public async Task SuccessfulCreateResetsBrowseToFirstPageOpenedDescending()
    {
        ManualTradeSaveFixture fixture = CreateSaveFixture();
        fixture.TradeListReader.EnqueuePage([CreateTradeListItem()], 45);
        fixture.TradeListReader.EnqueuePage([CreateTradeListItem()], 45);
        fixture.TradeListReader.EnqueuePage([CreateTradeListItem()], 45, pageNumber: 2);
        fixture.TradeListReader.EnqueuePage([CreateTradeListItem()], 45, pageNumber: 3);
        fixture.TradeListReader.EnqueuePage([CreateTradeListItem()], 46, pageNumber: 1);
        await fixture.ViewModel.EnsureLoadedAsync();
        await fixture.ViewModel.SortTradesCommand.ExecuteAsync(
            TradeListSortColumn.Account);
        await fixture.ViewModel.NextTradePageCommand.ExecuteAsync(null);
        await fixture.ViewModel.NextTradePageCommand.ExecuteAsync(null);

        await fixture.ViewModel.SaveManualTradeCommand.ExecuteAsync(null);

        TradeListQuery reload = fixture.TradeListReader.RequestedQueries[^1];
        Assert.Equal(1, fixture.ViewModel.CurrentPage);
        Assert.Equal(TradeListSortColumn.OpenedAtUtc, reload.SortColumn);
        Assert.Equal(TradeListSortDirection.Descending, reload.SortDirection);
    }

    [Fact]
    public async Task SuccessfulCloseReloadsCurrentPageAndSort()
    {
        CloseTradeFixture fixture = await CreateCloseTradeFixtureAsync();
        fixture.ListReader.EnqueuePage([fixture.OpenListItem], 45);
        fixture.ListReader.EnqueuePage([fixture.OpenListItem], 45, pageNumber: 2);
        await fixture.ViewModel.SortTradesCommand.ExecuteAsync(
            TradeListSortColumn.NetPnL);
        await fixture.ViewModel.NextTradePageCommand.ExecuteAsync(null);
        ShowValidCloseForm(fixture.ViewModel);
        fixture.DetailReader.EnqueueResult(fixture.OpenDetail with
        {
            Status = PersonalTradingJournal.Domain.Trades.TradeStatus.Closed,
            ClosedAtUtc = CloseExecutedAtUtc,
            OpenQuantity = 0m,
        });
        fixture.ListReader.EnqueuePage([], 45, pageNumber: 2);

        await fixture.ViewModel.SaveCloseTradeCommand.ExecuteAsync(null);

        TradeListQuery reload = fixture.ListReader.RequestedQueries[^1];
        Assert.Equal(2, reload.PageNumber);
        Assert.Equal(TradeListSortColumn.NetPnL, reload.SortColumn);
        Assert.Equal(TradeListSortDirection.Descending, reload.SortDirection);
    }

    [Fact]
    public async Task FailedSortLoadRetainsPriorBrowseStateAndRows()
    {
        TradeListItem initial = CreateTradeListItem();
        var reader = new FakeTradeListReader();
        reader.EnqueuePage([initial], 45);
        reader.EnqueueException(new IOException("database unavailable"));
        TradesViewModel viewModel = CreateViewModel(tradeListReader: reader);
        await viewModel.EnsureLoadedAsync();
        IReadOnlyList<TradeListItem> rows = viewModel.RecentTrades;

        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Account);

        Assert.Equal(1, viewModel.CurrentPage);
        Assert.Equal(45, viewModel.TotalCount);
        Assert.Equal(TradeListSortColumn.OpenedAtUtc, viewModel.CurrentSortColumn);
        Assert.Equal(TradeListSortDirection.Descending, viewModel.CurrentSortDirection);
        Assert.Same(rows, viewModel.RecentTrades);
        Assert.True(viewModel.HasTradeListError);

        reader.EnqueueResult([initial]);
        viewModel.FilterOutcome = TradeOutcomeFilter.Profit;
        await viewModel.FilterLoad;
        Assert.Equal(TradeListSortColumn.OpenedAtUtc, reader.RequestedQueries[^1].SortColumn);
        Assert.Equal(TradeListSortDirection.Descending, reader.RequestedQueries[^1].SortDirection);
    }

    [Fact]
    public async Task DeleteReloadCorrectsAnInvalidLastPage()
    {
        TradeListItem deleted = CreateTradeListItem();
        TradeListItem remaining = CreateTradeListItem();
        var reader = new FakeTradeListReader();
        reader.EnqueuePage([remaining], 41, pageNumber: 1);
        reader.EnqueuePage([remaining], 41, pageNumber: 2);
        reader.EnqueuePage([deleted], 41, pageNumber: 3);
        reader.EnqueuePage([], 40, pageNumber: 3);
        reader.EnqueuePage([remaining], 40, pageNumber: 2);
        var deletionStore = new FakeTradeDeletionStore
        {
            Result = new TradeDeletionInfo(deleted.Id, []),
        };
        var dialog = new FakeDialogService { ConfirmationResult = true };
        TradesViewModel viewModel = CreateViewModel(
            tradeListReader: reader,
            tradeDeletionStore: deletionStore,
            dialogService: dialog);
        await viewModel.EnsureLoadedAsync();
        await viewModel.NextTradePageCommand.ExecuteAsync(null);
        await viewModel.NextTradePageCommand.ExecuteAsync(null);

        await viewModel.DeleteTradeCommand.ExecuteAsync(deleted);

        Assert.Equal(2, viewModel.CurrentPage);
        Assert.Equal(40, viewModel.TotalCount);
        Assert.Equal([3, 2], reader.RequestedQueries
            .TakeLast(2)
            .Select(query => query.PageNumber));
    }

    [Fact]
    public async Task ResetTransientStatePreservesLoadedBrowseState()
    {
        TradeListItem thirdPageItem = CreateTradeListItem();
        var reader = new FakeTradeListReader();
        reader.EnqueuePage([thirdPageItem], 45);
        reader.EnqueuePage([thirdPageItem], 45);
        reader.EnqueuePage([thirdPageItem], 45);
        reader.EnqueuePage([thirdPageItem], 45);
        reader.EnqueuePage([thirdPageItem], 45);
        TradesViewModel viewModel = CreateViewModel(tradeListReader: reader);
        await viewModel.EnsureLoadedAsync();
        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Account);
        await viewModel.SortTradesCommand.ExecuteAsync(TradeListSortColumn.Account);
        await viewModel.NextTradePageCommand.ExecuteAsync(null);
        await viewModel.NextTradePageCommand.ExecuteAsync(null);
        IReadOnlyList<TradeListItem> rows = viewModel.RecentTrades;
        viewModel.ShowManualEntryCommand.Execute(null);

        viewModel.ResetTransientState();

        Assert.Equal(3, viewModel.CurrentPage);
        Assert.Equal(TradeListSortColumn.Account, viewModel.CurrentSortColumn);
        Assert.Equal(TradeListSortDirection.Descending, viewModel.CurrentSortDirection);
        Assert.Same(rows, viewModel.RecentTrades);
        Assert.False(viewModel.IsManualEntryVisible);
    }
}
