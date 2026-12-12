using System.Globalization;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed class DashboardNumberTests
{
    [Fact]
    public void FramesKeepCurrencyPercentCountAndRatioConventions()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var facts = new[] { DashboardViewModelTests.Fact(200), DashboardViewModelTests.Fact(-100, day: 2), DashboardViewModelTests.Fact(0) };
            var selected = new DashboardCurrencyPresentation(Assert.Single(DashboardMetricCalculator.Calculate(facts).Currencies));
            var net = selected.Cards.Single(c => c.Label == "Net P&L");
            var winRate = selected.Cards.Single(c => c.Ring is not null).Ring!;
            var factor = selected.Cards.Single(c => c.Factor is not null).Factor!;
            var averages = selected.Cards.Single(c => c.Averages is not null).Averages!;

            Assert.Equal(new[] { "0,00 USD", "50,00 USD", "100,00 USD" },
                new[] { 0d, .5d, 1d }.Select(net.Number.TextAt));
            Assert.Equal("1", selected.Cards.Single(c => c.Label == "Total Trades").Number.TextAt(.5));
            Assert.Equal("16,7%", winRate.Percentage.TextAt(.5));
            Assert.Equal("0 wins", winRate.Wins.TextAt(.5));
            Assert.Equal("1 break-even", winRate.BreakEvens.TextAt(1));
            Assert.Equal("1,00", factor.FactorNumber.TextAt(.5));
            Assert.Equal("100,00 USD", factor.ProfitAmount.TextAt(.5));
            Assert.Equal("50,00 USD", factor.LossAmount.TextAt(.5));
            Assert.Equal("100,00 USD", averages.WinAmount.TextAt(.5));
            Assert.Equal("-50,00 USD", averages.LossAmount.TextAt(.5));
            Assert.Equal("1,00", averages.RatioNumber.TextAt(.5));
            var coverage = new DashboardSetupCoverage(1, 4, 2, "USD");
            Assert.Equal("0 setups used · 1 of 2 closed trades assigned · 1 unassigned · USD", coverage.TextAt(.5));
            Assert.Equal("1 setup used · 2 of 4 closed trades assigned · 2 unassigned · USD", coverage.TextAt(1));
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Fact]
    public void EmptyAndUnavailableValuesKeepTheirLabelsAtEveryFrame()
    {
        var empty = new DashboardCurrencyPresentation(null);
        var unknown = new DashboardCurrencyPresentation(Assert.Single(DashboardMetricCalculator.Calculate([DashboardViewModelTests.Fact(null)]).Currencies));
        foreach (var progress in new[] { 0d, .5d, 1d })
        {
            Assert.Equal("—", unknown.Cards[0].Number.TextAt(progress));
            Assert.Equal("N/A", unknown.Cards[1].Number.TextAt(progress));
            Assert.Equal("N/A", unknown.Cards[2].Number.TextAt(progress));
            Assert.Equal("N/A", unknown.Cards[3].Averages!.WinAmount.TextAt(progress));
            Assert.Equal("N/A", unknown.Cards[4].Number.TextAt(progress));
            Assert.Equal("Unavailable", unknown.Cards[^1].Number.TextAt(progress));
            Assert.Equal("0%", empty.Cards[1].Number.TextAt(progress));
            Assert.Equal(empty.SetupSummary, empty.SetupCoverage.TextAt(progress));
        }
        Assert.Equal(decimal.MinValue, DashboardNumber.Scale(decimal.MinValue, 1));
        Assert.Equal(decimal.MaxValue, DashboardNumber.Scale(decimal.MaxValue, 1));
        Assert.InRange(DashboardNumber.Scale(decimal.MaxValue, .97), 0, decimal.MaxValue);
    }
}
