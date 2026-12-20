using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.Breakdown;
using PersonalTradingJournal.Desktop.Tests.Performance;

namespace PersonalTradingJournal.Desktop.Tests.Navigation;

public sealed partial class MainWindowViewModelTests
{
    [Fact]
    public async Task PerformanceAndBreakdownReplaceScopesAndRestoreSetupAfterExitAndBack()
    {
        using var performance = new PerformanceFixture().Create();
        using var breakdown = new BreakdownFixture();
        var f = CreateFixture(breakdown: breakdown.Vm, performance: performance);
        using var shell = f.Main;
        shell.NavigateCommand.Execute(NavigationDestination.Trades);
        await f.Trades.EnsureLoadedAsync();
        f.Trades.FilterSetup = f.Trades.FilterSetups.Single(s => s.Label == "No setup assigned");
        await f.Trades.FilterLoad;
        shell.NavigateCommand.Execute(NavigationDestination.Breakdown);
        await breakdown.Vm.LoadTask;
        await breakdown.Vm.ViewTradesCommand.ExecuteAsync(Assert.Single(breakdown.Vm.GroupRows));
        Assert.True(f.Trades.HasBreakdownScope);

        shell.NavigateCommand.Execute(NavigationDestination.Performance);
        await performance.LoadTask;
        Assert.Same(performance, shell.CurrentContentViewModel);
        var original = performance.Applied!;
        performance.Currency = "GBP";
        await performance.ViewTradesCommand.ExecuteAsync(original.Previous);
        Assert.Equal(NavigationDestination.Trades, shell.CurrentDestination);
        Assert.False(f.Trades.HasBreakdownScope);
        Assert.Equal("Back to Performance", f.Trades.ReturnLabel);
        Assert.Contains("of 1 original contributor ·", f.Trades.AnalyticsScopeSummary);
        Assert.Contains(original.PreviousScope, f.Trades.AnalyticsScopeSummary);
        Assert.Same(original.Previous!.Cohort, f.TradeListReader.RequestedQueries.Last().Cohort);
        Assert.Null(f.TradeListReader.RequestedQueries.Last().Setup);
        f.Trades.ShowManualEntryCommand.Execute(null);
        await f.Trades.BackToBreakdownCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Trades, shell.CurrentDestination);
        f.Trades.ResetTransientState();
        await f.Trades.BackToBreakdownCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Performance, shell.CurrentDestination);
        Assert.Same(original.Report.Query, performance.Applied!.Report.Query);
        Assert.Equal("GBP", performance.Currency);
        Assert.True(performance.HasUnappliedChanges);
        Assert.False(f.Trades.HasAnalyticsScope);
        Assert.Equal("No setup assigned", f.Trades.FilterSetup.Label);
        var episode = performance.SelectedEpisode!;
        await performance.ViewTradesCommand.ExecuteAsync(episode);
        Assert.Same(episode.Cohort, f.TradeListReader.RequestedQueries.Last().Cohort);
        await f.Trades.ExitBreakdownScopeCommand.ExecuteAsync(null);
        var restored = f.TradeListReader.RequestedQueries.Last();
        Assert.Null(restored.Cohort);
        Assert.Equal(new TradeSetupFilter(null), restored.Setup);
        Assert.True(f.Trades.ShowListFilters);
    }
}
