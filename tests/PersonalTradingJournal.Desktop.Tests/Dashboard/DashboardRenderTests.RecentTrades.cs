using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Desktop.Views.Dashboard;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed partial class DashboardRenderTests
{
    private static FakeTradeListReader RecentTradesForReveal()
    {
        var opened = new DateTimeOffset(2026, 9, 10, 14, 15, 25, TimeSpan.Zero);
        var closed = new TradeListItem(Guid.NewGuid(), Guid.NewGuid(), "Account 42", Guid.NewGuid(), "MNQU6",
            TradeDirection.Long, TradeStatus.Closed, opened, opened.AddMinutes(2),
            0m, 100.50m, 43.50m, .50m, -199.50m, -200m, "USD", 3.5m);
        var open = closed with { Id = Guid.NewGuid(), Status = TradeStatus.Open, ClosedAtUtc = null,
            OpenQuantity = 1m, Size = 1m, AverageExitPrice = null, TotalCosts = null, GrossPnL = null, NetPnL = null };
        var estimated = closed with { Id = Guid.NewGuid(), AverageExitPrice = 200.50m,
            Size = 2m, TotalCosts = null, GrossPnL = 200m, NetPnL = null };
        var reader = new FakeTradeListReader();
        reader.EnqueueResult([open, closed, estimated]);
        return reader;
    }

    private static void CheckRecentTradeReveal(DashboardView view)
    {
        Arrange(view, 1280, 96);
        var recent = Find<ItemsControl>(view).Single(control =>
            BindingOperations.GetBinding(control, ItemsControl.ItemsSourceProperty)?.Path.Path == nameof(DashboardViewModel.RecentTrades));
        Assert.Same(recent.ItemsSource, DashboardReveal.GetSource(recent));
        recent.Language = XmlLanguage.GetLanguage("en-US");
        DashboardReveal.SetMotionEnabled(recent, false);
        try
        {
            var labels = Find<TextBlock>(recent).ToArray();
            TextBlock For(TradeListItem row, string finalName) => Assert.Single(labels,
                label => ReferenceEquals(label.DataContext, row) && AutomationProperties.GetName(label) == finalName);
            var open = (TradeListItem)recent.Items[0];
            var closed = (TradeListItem)recent.Items[1];
            var estimated = (TradeListItem)recent.Items[2];
            var entry = For(closed, "Entry 100.50");
            var exit = For(closed, "Exit 43.50");
            var size = For(closed, "Size 3.5");
            var net = For(closed, "Net P&L -200.00 USD");
            var positive = For(estimated, "Net P&L 200.00 USD");

            foreach (var (frame, entryText, exitText, sizeText, netText, positiveText) in new[]
            {
                (0d, "Entry 0.00", "Exit 0.00", "0", "0.00 USD", "0.00 USD"),
                (.5d, "Entry 50.25", "Exit 21.75", "1.8", "-100.00 USD", "100.00 USD"),
                (1d, "Entry 100.50", "Exit 43.50", "3.5", "-200.00 USD", "200.00 USD")
            })
            {
                DashboardReveal.SetProgress(recent, frame);
                view.UpdateLayout();
                Assert.Equal(entryText, entry.Text);
                Assert.Equal(exitText, exit.Text);
                Assert.Equal(sizeText, size.Text);
                Assert.Equal(netText, net.Text);
                Assert.Equal(positiveText, positive.Text);
                Assert.Equal("Net P&L -200.00 USD", new TextBlockAutomationPeer(net).GetName());
                Assert.Equal("Exit —", For(open, "Exit —").Text);
                Assert.Equal("— USD", For(open, "Net P&L — USD").Text);
                Assert.Contains(labels, t => ReferenceEquals(t.DataContext, estimated) && t.Text == "Estimated" && t.Visibility == Visibility.Visible);
                Assert.Contains(labels, t => t.Text == "Account 42");
                Assert.Contains(labels, t => t.Text == "MNQU6");
                Assert.Contains(labels, t => t.Text == "2026-09-10");
            }
        }
        finally
        {
            recent.ClearValue(DashboardReveal.ProgressProperty);
            recent.ClearValue(DashboardReveal.MotionEnabledProperty);
            recent.ClearValue(FrameworkElement.LanguageProperty);
        }
    }
}
