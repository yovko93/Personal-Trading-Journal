using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Desktop.Tests.Dashboard;
using PersonalTradingJournal.Desktop.Tests.Breakdown;

namespace PersonalTradingJournal.Desktop.Tests.Navigation;

public sealed partial class MainWindowViewModelTests
{
    [Fact]
    public async Task SetupWorkspaceTripsPreserveFiltersAndChooseExactBreakdownGroup()
    {
        using var breakdown = new BreakdownFixture();
        breakdown.Reader.MakeResult = query => Composition(query);
        var f = CreateFixture(breakdown: breakdown.Vm);
        using var main = f.Main;
        main.NavigateCommand.Execute(NavigationDestination.Trades);
        f.Trades.FilterOutcome = Application.Trades.TradeOutcomeFilter.Profit;
        await f.Trades.FilterLoad;
        main.NavigateCommand.Execute(NavigationDestination.Setups);
        var id = new Guid(2, 0, 0, new byte[8]);
        var now = DateTimeOffset.UnixEpoch;
        f.SetupReader.DetailsToReturn = new(id, "Liquidity sweep", null, true, now, now) { TradeCount = 36 };
        f.Setups.Search = "sweep";
        await f.Setups.ViewCommand.ExecuteAsync(id);
        Assert.True(f.Setups.ViewTradesCommand.CanExecute(null));
        await f.Setups.ViewTradesCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Trades, main.CurrentDestination);
        Assert.Equal("Back to Trading Setups", f.Trades.ReturnLabel);
        var query = f.TradeListReader.RequestedQueries.Last();
        Assert.Equal(id, query.Setup?.SetupId);
        Assert.Null(query.Cohort);
        Assert.Null(query.TradingAccountId);
        Assert.Null(query.ClosurePeriod);
        Assert.Null(query.Status);
        Assert.Equal(Application.Trades.TradeOutcomeFilter.All, query.Outcome);
        f.Trades.ShowManualEntryCommand.Execute(null);
        await f.Trades.BackToBreakdownCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Trades, main.CurrentDestination);
        f.Trades.ResetTransientState();
        await f.Trades.BackToBreakdownCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Setups, main.CurrentDestination);
        Assert.Equal("sweep", f.Setups.Search);
        Assert.Equal(id, f.Setups.SelectedTradingSetup?.Id);
        Assert.False(f.Trades.HasAnalyticsScope);
        Assert.Equal(Application.Trades.TradeOutcomeFilter.Profit, f.Trades.FilterOutcome);
        await f.Setups.AnalyzeCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Breakdown, main.CurrentDestination);
        Assert.Equal(BreakdownGroupKey.ForSetup(id), breakdown.Vm.SelectedGroupKey);
        breakdown.Vm.Currency = "JPY";
        main.NavigateCommand.Execute(NavigationDestination.Setups);
        f.Setups.ShowCreateCommand.Execute(null);
        f.Setups.NameText = "Another setup";
        await f.Setups.CreateCommand.ExecuteAsync(null);
        Assert.True(breakdown.Vm.IsStale);
        Assert.Equal("JPY", breakdown.Vm.Currency);
        f.SetupReader.DetailsToReturn = new(Guid.NewGuid(), "New", null, true, now, now);
        await f.Setups.ViewCommand.ExecuteAsync(f.SetupReader.DetailsToReturn.Id);
        await f.Setups.AnalyzeCommand.ExecuteAsync(null);
        Assert.Null(breakdown.Vm.SelectedGroup);
        Assert.Contains("No closed trades for New", breakdown.Vm.StatusMessage);
    }

    [Fact]
    public async Task SetupWorkspaceRetrySelectsRequestedIdAndRespectsLaterSelection()
    {
        using var breakdown = new BreakdownFixture();
        var f = CreateFixture(breakdown: breakdown.Vm);
        using var main = f.Main;
        main.NavigateCommand.Execute(NavigationDestination.Setups);
        var id = new Guid(2, 0, 0, new byte[8]);
        var now = DateTimeOffset.UnixEpoch;
        f.SetupReader.DetailsToReturn = new(id, "Liquidity sweep", null, true, now, now);
        await f.Setups.ViewCommand.ExecuteAsync(id);
        breakdown.Reader.MakeResult = _ => throw new IOException();
        await f.Setups.AnalyzeCommand.ExecuteAsync(null);
        Assert.NotNull(breakdown.Vm.ErrorMessage);

        breakdown.Reader.MakeResult = query => Composition(query);
        await breakdown.Vm.RefreshAsync();
        Assert.Equal(BreakdownGroupKey.ForSetup(id), breakdown.Vm.SelectedGroupKey);
        var other = breakdown.Vm.GroupRows.First(row => row.Key != breakdown.Vm.SelectedGroupKey);
        breakdown.Vm.SelectedGroup = other;
        await breakdown.Vm.RefreshAsync();
        Assert.Equal(other.Key, breakdown.Vm.SelectedGroupKey);
    }

    [Fact]
    public async Task DashboardLinkNavigatesDirectlyToTheDisplayedSetupScope()
    {
        using var breakdown = new BreakdownFixture();
        var f = CreateFixture(breakdown: breakdown.Vm);
        using var main = f.Main;
        f.DashboardReader.Read = (_, _) => Task.FromResult(DashboardMetricCalculator.Calculate([
            DashboardViewModelTests.Fact(8m) with { Currency = "JPY" }]));
        await f.Dashboard.ActivateAsync();
        Assert.True(f.Dashboard.OpenSetupBreakdownCommand.CanExecute(null));
        await f.Dashboard.OpenSetupBreakdownCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Breakdown, main.CurrentDestination);
        Assert.Same(breakdown.Vm, main.CurrentContentViewModel);
        var request = Assert.Single(breakdown.Reader.Calls).Query;
        Assert.Equal(new BreakdownQuery("JPY", grouping: BreakdownGrouping.TradingSetup), request);
        Assert.Equal(request, breakdown.Vm.Result!.Query);
        Assert.False(breakdown.Vm.HasUnappliedChanges);
    }

    [Fact]
    public async Task DrillDownAndBackKeepDraftAndRefreshAppliedQueryThroughShell()
    {
        using var breakdown = new BreakdownFixture();
        var f = CreateFixture(breakdown: breakdown.Vm); using var main = f.Main;
        main.NavigateCommand.Execute(NavigationDestination.Breakdown); await breakdown.Vm.LoadTask;
        var applied = breakdown.Vm.Result!.Query;
        var row = Assert.Single(breakdown.Vm.GroupRows);
        breakdown.Vm.SelectedGroup = row; breakdown.Vm.Currency = "JPY";
        await breakdown.Vm.ViewTradesCommand.ExecuteAsync(row);
        Assert.Equal(NavigationDestination.Trades, main.CurrentDestination);
        Assert.Equal(row.Source.Metrics.TradeIds, Assert.Single(f.TradeListReader.RequestedQueries).Cohort!.TradeIds);
        Assert.True(f.Trades.HasBreakdownScope);
        f.Trades.ShowManualEntryCommand.Execute(null); f.Trades.QuantityText = "7";
        await f.Trades.BackToBreakdownCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Trades, main.CurrentDestination); Assert.Equal("7", f.Trades.QuantityText);
        Assert.False(main.CanCloseWindow());
        f.Trades.ResetTransientState();
        await f.Trades.BackToBreakdownCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Breakdown, main.CurrentDestination);
        Assert.Same(applied, breakdown.Reader.Calls.Last().Query);
        Assert.Equal("JPY", breakdown.Vm.Currency); Assert.True(breakdown.Vm.HasUnappliedChanges);
        Assert.Equal(row.Key, breakdown.Vm.SelectedGroupKey);
    }

    [Fact]
    public async Task BreakdownNavigationRetainsDraftAndResultAndHonorsJournalVeto()
    {
        using var breakdown = new BreakdownFixture();
        var f = CreateFixture(breakdown: breakdown.Vm);
        using var main = f.Main;
        main.NavigateCommand.Execute(NavigationDestination.Breakdown); await breakdown.Vm.LoadTask;
        Assert.Same(breakdown.Vm, main.CurrentContentViewModel);
        var result = breakdown.Vm.Result;
        breakdown.Vm.Currency = "USD";
        main.NavigateCommand.Execute(NavigationDestination.Dashboard);
        main.NavigateCommand.Execute(NavigationDestination.Breakdown); await breakdown.Vm.LoadTask;
        Assert.Same(result, breakdown.Vm.Result); Assert.Equal("USD", breakdown.Vm.Currency); Assert.Single(breakdown.Reader.Calls);
        main.NavigateCommand.Execute(NavigationDestination.Journal); await f.Journal.LoadTask;
        f.Journal.OpenEditorCommand.Execute(null); f.Journal.Text = "Synthetic unsaved Journal";
        main.NavigateCommand.Execute(NavigationDestination.Breakdown);
        Assert.Equal(NavigationDestination.Journal, main.CurrentDestination); Assert.Single(breakdown.Reader.Calls);
    }

    [Fact]
    public async Task BreakdownAcceptedOwnerCloseCancelsReadAndNeverPublishesLateResult()
    {
        using var breakdown = new BreakdownFixture();
        var f = CreateFixture(breakdown: breakdown.Vm); using var main = f.Main;
        breakdown.Reader.Hold = true;
        main.NavigateCommand.Execute(NavigationDestination.Breakdown);
        var call = await breakdown.Reader.Next();
        Assert.True(main.TryCloseWindow()); Assert.True(call.Token.IsCancellationRequested);
        call.Completion.SetResult(BreakdownFixture.Snapshot(call.Query)); await breakdown.Vm.LoadTask;
        Assert.Null(breakdown.Vm.Result); Assert.False(breakdown.Vm.IsLoading);
    }
}
