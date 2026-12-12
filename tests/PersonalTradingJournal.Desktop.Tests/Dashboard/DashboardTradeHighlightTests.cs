using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed class DashboardTradeHighlightTests
{
    [Fact]
    public void HighlightsExposeSignedEconomicsExactTradeDetailsAndRepeatedNewYorkHour()
    {
        var clock = new DateTimeOffset(2026, 11, 1, 5, 20, 33, 615, TimeSpan.Zero);
        var best = DashboardViewModelTests.Fact(202, 2) with
        {
            InstrumentSymbol = "MNQ", Direction = TradeDirection.Short, Size = 0.75m,
            AverageEntryPrice = 1.083900m, AverageExitPrice = 1.0831m, ClosedAtUtc = clock
        };
        var worst = DashboardViewModelTests.Fact(-200, null) with
        {
            InstrumentSymbol = "MES", Direction = TradeDirection.Long, Size = 2,
            AverageEntryPrice = 5000.25m, AverageExitPrice = 4990.25m, ClosedAtUtc = clock.AddHours(1)
        };
        var selected = new DashboardCurrencyPresentation(Assert.Single(DashboardMetricCalculator.Calculate(
            [best, worst, DashboardViewModelTests.Fact(null, null)]).Currencies));
        Assert.Equal("Best Trade", selected.BestTrade.Label);
        Assert.Equal("Worst Trade", selected.WorstTrade.Label);
        Assert.Equal("Short", selected.BestTrade.Direction);
        Assert.Equal("Long", selected.WorstTrade.Direction);
        Assert.Equal("MNQ", selected.BestTrade.InstrumentSymbol);
        Assert.Equal("MES", selected.WorstTrade.InstrumentSymbol);
        Assert.Equal(best.Size, selected.BestTrade.Size);
        Assert.Equal(worst.AverageEntryPrice, selected.WorstTrade.EntryPrice);
        Assert.Equal(best.AverageExitPrice, selected.BestTrade.ExitPrice);
        Assert.Equal("P&L available for 2 of 3 closed trades.", selected.TradeRankingCoverage);
        Assert.Equal("Estimated · Gross P&L", selected.WorstTrade.Basis);
        Assert.Equal("Verified Net", selected.BestTrade.Basis);
        Assert.Contains("Commission", selected.WorstTrade.Description);
        Assert.Equal(200, selected.BestTrade.PnlValue);
        Assert.Equal(-200, selected.WorstTrade.PnlValue);
        Assert.Equal(DashboardCurrencyPresentation.Money(100, "USD"), selected.BestTrade.Number.TextAt(.5));
        Assert.Equal(DashboardCurrencyPresentation.Money(-200, "USD"), selected.WorstTrade.Value);
        Assert.EndsWith("UTC-4 New York", selected.BestTrade.ClosedAtText);
        Assert.EndsWith("UTC-5 New York", selected.WorstTrade.ClosedAtText);
        Assert.Contains("01:20:33", selected.BestTrade.ClosedAtText);
        Assert.Contains("01:20:33", selected.WorstTrade.ClosedAtText);
        Assert.Contains(selected.TradeRankingCoverage, selected.BestTrade.Description);
        Assert.Equal($"Entry {1.0839m:F4}", selected.BestTrade.EntryText);
        Assert.Equal($"Exit {1.0831m:F4}", selected.BestTrade.ExitText);
        Assert.Contains($"{selected.BestTrade.EntryText}. {selected.BestTrade.ExitText}.", selected.BestTrade.Description);
        Assert.Contains(selected.BestTrade.ClosedAtText, selected.BestTrade.Description);
    }

    [Fact]
    public async Task SwitchingCurrencyAndRefreshingToEmptyReplacesBothHighlights()
    {
        var usd = DashboardViewModelTests.Fact(0) with { InstrumentSymbol = "MNQ" };
        var eur = DashboardViewModelTests.Fact(null, null) with { Currency = "EUR", InstrumentSymbol = "FDAX" };
        var reader = new FakeDashboardAnalyticsReader { Read = (_, _) => Task.FromResult(DashboardMetricCalculator.Calculate([usd, eur])) };
        var vm = new DashboardViewModel(reader, TimeProvider.System, new FakeTradeListReader(), new FakeTradingAccountReader());
        await vm.RefreshAsync();
        vm.SelectedCurrency = "USD";
        Assert.All(new[] { vm.Selected!.BestTrade, vm.Selected.WorstTrade }, card =>
        {
            Assert.True(card.HasTrade);
            Assert.Equal(0m, card.PnlValue);
            Assert.Equal("MNQ", card.InstrumentSymbol);
            Assert.Equal(DashboardCurrencyPresentation.Money(0m, "USD"), card.Value);
        });
        vm.SelectedCurrency = "EUR";
        Assert.All(new[] { vm.Selected!.BestTrade, vm.Selected.WorstTrade }, card =>
        {
            Assert.False(card.HasTrade);
            Assert.Equal("—", card.Value);
            Assert.Contains("P&L unavailable", card.EmptyReason);
            Assert.Empty(card.InstrumentSymbol);
        });
        reader.Read = (_, _) => Task.FromResult(DashboardMetricCalculator.Calculate([]));
        await vm.RefreshAsync();
        Assert.All(new[] { vm.Selected!.BestTrade, vm.Selected.WorstTrade }, card =>
        {
            Assert.False(card.HasTrade);
            Assert.Null(card.PnlValue);
            Assert.Equal("No closed trades in this selection.", card.EmptyReason);
            Assert.Empty(card.ClosedAtText);
        });
        Assert.Empty(vm.Selected.TradeRankingCoverage);
    }
}
