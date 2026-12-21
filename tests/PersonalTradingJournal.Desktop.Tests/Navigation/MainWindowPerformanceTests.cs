using System.Globalization;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.Breakdown;
using PersonalTradingJournal.Desktop.Tests.Performance;
using PersonalTradingJournal.Desktop.ViewModels.Performance;

namespace PersonalTradingJournal.Desktop.Tests.Navigation;

public sealed partial class MainWindowViewModelTests
{
    [Fact]
    public async Task PerformanceAndBreakdownReplaceScopesWithTheSameGregorianYearInTrades()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            using var performance = new PerformanceFixture().Create();
            using var breakdown = new BreakdownFixture();
            var f = CreateFixture(breakdown: breakdown.Vm, performance: performance);
            using var shell = f.Main;
            shell.NavigateCommand.Execute(NavigationDestination.Performance);
            await performance.LoadTask;
            var view = performance.Applied!;
            var expected = PerformancePresentation.Range(view.Report.Previous!.Range);
            await performance.OpenSetupBreakdownCommand.ExecuteAsync(view.Previous);
            Assert.Contains(expected, breakdown.Vm.CompactContext);
            Assert.Contains(expected, breakdown.Vm.AppliedContext);
            await breakdown.Vm.ViewTradesCommand.ExecuteAsync(Assert.Single(breakdown.Vm.GroupRows));
            Assert.Contains(expected, f.Trades.AnalyticsScopeSummary);
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PerformanceAndBreakdownReplaceScopesUsingAppliedDatesAndExactInstrument(bool previous)
    {
        var fixture = new PerformanceFixture();
        using var performance = fixture.Create();
        using var breakdown = new BreakdownFixture();
        using var shell = CreateFixture(breakdown: breakdown.Vm, performance: performance).Main;
        shell.NavigateCommand.Execute(NavigationDestination.Performance);
        await performance.LoadTask;
        var old = performance.Applied!;
        performance.Account = performance.Accounts[1];
        performance.Instrument = performance.Instruments[1];
        performance.Currency = "JPY";
        await performance.ApplyAsync();
        var applied = performance.Applied!;
        performance.Currency = "GBP";
        performance.Instrument = performance.Instruments[0];
        performance.Compare = false;
        var command = performance.OpenSetupBreakdownCommand;
        Assert.False(command.CanExecute(old.Current));
        Assert.False(command.CanExecute(applied.Curve.Current[0].Target));
        var target = previous ? applied.Previous : applied.Current;
        Assert.True(command.CanExecute(target));
        await command.ExecuteAsync(target);
        Assert.Equal(NavigationDestination.Breakdown, shell.CurrentDestination);
        var range = previous ? applied.Report.Previous!.Range : applied.Report.Current.Range;
        var expected = new BreakdownQuery("JPY", fixture.AccountId, fixture.InstrumentId,
            range.ClosedFromNewYork, range.ClosedThroughNewYork, BreakdownCalculationMode.NetPreferred, BreakdownGrouping.TradingSetup);
        Assert.Equal(expected, Assert.Single(breakdown.Reader.Calls).Query);
        Assert.Equal(expected, breakdown.Vm.Result!.Query);
        Assert.Equal(fixture.InstrumentId, breakdown.Vm.SelectedInstrument.Id);
        Assert.False(breakdown.Vm.HasUnappliedChanges);
        await breakdown.Vm.ApplyAsync();
        Assert.Equal(expected, breakdown.Reader.Calls.Last().Query);
        Assert.False(command.CanExecute(target));
    }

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
        Assert.Contains("Previous period. 1 original contributor.", f.Trades.ReturnHelp);
        Assert.Contains(original.PreviousScope, f.Trades.ReturnHelp);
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
        Assert.DoesNotContain(original.PreviousScope, f.Trades.ReturnHelp);
        Assert.Equal("No setup assigned", f.Trades.FilterSetup.Label);
        var episode = performance.SelectedEpisode!;
        await performance.ViewTradesCommand.ExecuteAsync(episode);
        Assert.Contains(episode.Label, f.Trades.ReturnHelp);
        Assert.Same(episode.Cohort, f.TradeListReader.RequestedQueries.Last().Cohort);
        await f.Trades.ExitBreakdownScopeCommand.ExecuteAsync(null);
        var restored = f.TradeListReader.RequestedQueries.Last();
        Assert.Null(restored.Cohort);
        Assert.Equal(new TradeSetupFilter(null), restored.Setup);
        Assert.True(f.Trades.ShowListFilters);
    }
}
