using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed partial class DashboardRenderTests
{
    private static void CheckSpotlightLayout(Panel panel, bool sideBySide)
    {
        Assert.Equal(2, panel.Children.Count);
        var first = Bounds((FrameworkElement)panel.Children[0], panel);
        var second = Bounds((FrameworkElement)panel.Children[1], panel);
        Assert.True(first.Width > 0 && first.Height > 0);
        Assert.InRange(Math.Abs(first.Width - second.Width), 0, 1);
        Assert.InRange(Math.Abs(first.Height - second.Height), 0, 1);
        Assert.InRange(Math.Abs(panel.ActualWidth - second.Right), 0, 1);
        if (sideBySide)
        {
            Assert.InRange(Math.Abs(first.Top - second.Top), 0, 1);
            Assert.True(first.Right < second.Left);
        }
        else
        {
            Assert.InRange(Math.Abs(first.Left - second.Left), 0, 1);
            Assert.True(first.Bottom < second.Top);
        }
    }

    private static void CheckSpotlightValues(DashboardView view, DashboardCurrencyPresentation report, double progress)
    {
        Check("BestTradeSpotlight", report.BestTrade, 123m, "Long", 4m, "EURUSD", 1.0831m, 1.0839m, "F4", "PtjSuccessBrush");
        Check("WorstTradeSpotlight", report.WorstTrade, -92m, "Short", 2m, "MNQZ6", 18500.25m, 18522.75m, "F2", "PtjDangerBrush");

        void Check(string name, DashboardTradeHighlight expected, decimal pnl, string side, decimal size,
            string instrument, decimal entry, decimal exit, string priceFormat, string colorResource)
        {
            var presenter = (ContentPresenter)view.FindName(name);
            var border = Assert.IsType<Border>(VisualTreeHelper.GetChild(presenter, 0));
            Assert.Equal(expected.Description, AutomationProperties.GetName(border));
            var amount = Field(presenter, "TradeResult");
            Assert.Equal(DashboardCurrencyPresentation.Money(pnl * (decimal)progress, "USD"), amount.Text);
            Assert.Equal(expected.Value, AutomationProperties.GetName(amount));
            Assert.Equal(((SolidColorBrush)view.FindResource(colorResource)).Color, ((SolidColorBrush)amount.Foreground).Color);
            Assert.Equal(expected.Basis, Field(presenter, "TradeBasis").Text);
            Assert.Equal(side, Field(presenter, "TradeSide").Text);
            Assert.Equal(instrument, Field(presenter, "TradeInstrument").Text);
            Assert.Equal((size * (decimal)progress).ToString("0", CultureInfo.InvariantCulture), Field(presenter, "TradeSize").Text);
            var entryLabel = Field(presenter, "TradeEntry");
            var exitLabel = Field(presenter, "TradeExit");
            var culture = CultureInfo.CurrentCulture;
            Assert.Equal("Entry " + (entry * (decimal)progress).ToString(priceFormat, culture), entryLabel.Text);
            Assert.Equal("Exit " + (exit * (decimal)progress).ToString(priceFormat, culture), exitLabel.Text);
            Assert.Equal("Entry " + entry.ToString(priceFormat, culture), AutomationProperties.GetName(entryLabel));
            Assert.Equal("Exit " + exit.ToString(priceFormat, culture), AutomationProperties.GetName(exitLabel));
            Assert.Contains(AutomationProperties.GetName(entryLabel), Assert.IsType<string>(border.ToolTip));
            Assert.Contains(AutomationProperties.GetName(exitLabel), Assert.IsType<string>(border.ToolTip));
            Assert.Equal("Closed " + expected.ClosedAtText, Field(presenter, "TradeCloseTime").Text);
        }
    }

    private static void CheckEmptySpotlights(DashboardView view, DashboardCurrencyPresentation report)
    {
        foreach (var (name, expected) in new[] { ("BestTradeSpotlight", report.BestTrade), ("WorstTradeSpotlight", report.WorstTrade) })
        {
            var presenter = (ContentPresenter)view.FindName(name);
            Assert.Equal("—", Field(presenter, "TradeResult").Text);
            var message = Field(presenter, "TradeEmptyReason");
            Assert.Equal(Visibility.Visible, message.Visibility);
            Assert.Equal(expected.EmptyReason, message.Text);
        }
    }

    private static TextBlock Field(ContentPresenter presenter, string name) =>
        Assert.IsType<TextBlock>(presenter.ContentTemplate.FindName(name, presenter));
}
