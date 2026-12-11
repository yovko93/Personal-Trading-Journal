using System.IO;
using System.Xml.Linq;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed class DashboardXamlTests
{
    [Fact]
    public void DashboardBindsOneSelectedCurrencyAndOffersAccessibleResponsiveChartsAndControls()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "PersonalTradingJournal.sln"))) root = root.Parent;
        Assert.NotNull(root);
        string xaml = File.ReadAllText(Path.Combine(root.FullName, "src/PersonalTradingJournal.Desktop/Views/Dashboard/DashboardView.xaml"));
        XDocument view = XDocument.Parse(xaml);
        XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace chart = "clr-namespace:PersonalTradingJournal.Desktop.Views.Dashboard";
        XElement controls = Assert.Single(view.Root!.Elements(p + "ScrollViewer")).Element(p + "StackPanel")!;
        Assert.DoesNotContain("Closed-Trade performance · all Instruments", xaml);
        XElement accountRow = Assert.IsType<XElement>(controls.Elements().First());
        Assert.Equal(p + "StackPanel", accountRow.Name);
        Assert.Equal("Account", (string?)Assert.Single(accountRow.Elements(p + "TextBlock")).Attribute("Text"));
        Assert.Equal("{Binding Accounts}", (string?)Assert.Single(accountRow.Elements(p + "ComboBox")).Attribute("ItemsSource"));
        XElement remainingControls = Assert.IsType<XElement>(controls.Elements().Skip(1).First());
        Assert.Equal(p + "WrapPanel", remainingControls.Name);
        Assert.Equal("Period", (string?)Assert.Single(remainingControls.Elements(p + "StackPanel").First().Elements(p + "TextBlock")).Attribute("Text"));
        Assert.Contains(remainingControls.Descendants(p + "ComboBox"), c => (string?)c.Attribute("ItemsSource") == "{Binding Currencies}");
        Assert.Contains(remainingControls.Elements(p + "Button"), b => (string?)b.Attribute("Content") == "Refresh");
        Assert.Equal("{Binding ToggleRangeCommand}", (string?)controls.Elements().Skip(2).First().Attribute("Command"));
        Assert.Contains("Cumulative Realized P&amp;L", xaml);
        Assert.DoesNotContain("Equity Curve", xaml);
        Assert.DoesNotContain("No trading data yet.", xaml);
        Assert.Contains("{Binding Period}", xaml);
        Assert.Contains("{Binding PreviousCommand}", xaml);
        Assert.Contains("{Binding NextCommand}", xaml);
        Assert.Contains("{Binding CancelCommand}", xaml);
        Assert.Contains("{Binding SelectedCurrency}", xaml);
        XElement account = Assert.Single(view.Descendants(p + "ComboBox"), e => (string?)e.Attribute("ItemsSource") == "{Binding Accounts}");
        Assert.Equal("{Binding SelectedAccount}", (string?)account.Attribute("SelectedItem"));
        Assert.Equal("Name", (string?)account.Attribute("DisplayMemberPath"));
        Assert.Equal("Dashboard account", (string?)account.Attribute("AutomationProperties.Name"));
        Assert.Empty(view.Descendants(p + "DatePicker"));
        Assert.Equal(new[] { "{Binding StartDate}", "{Binding EndDate}" }, view.Descendants(p + "Calendar").Select(e => (string?)e.Attribute("SelectedDate")));
        Assert.All(view.Descendants(p + "Calendar"), e =>
        {
            Assert.NotNull(e.Attribute("AutomationProperties.Name"));
            Assert.Equal("{StaticResource RangeCalendar}", (string?)e.Attribute("Style"));
        });
        foreach (string command in new[] { "ApplyRange", "Today", "LastWeek", "LastMonth", "AllHistory" })
            Assert.Contains(view.Descendants(p + "Button"), e => (string?)e.Attribute("Command") == $"{{Binding {command}Command}}");
        Assert.Contains("Date Range:", xaml);
        Assert.Contains("{Binding IsDateRangeOpen,", xaml);
        XElement rangeBox = Assert.Single(view.Descendants(p + "Button"), e => (string?)e.Attribute("Command") == "{Binding ToggleRangeCommand}");
        Assert.Null(rangeBox.Attribute("Visibility"));
        Assert.Equal("1", (string?)rangeBox.Attribute("BorderThickness"));
        Assert.Contains("{Binding AppliedRangeLabel}", rangeBox.ToString());
        Assert.DoesNotContain(view.Descendants(p + "Expander"), e => (string?)e.Attribute("IsExpanded") == "{Binding IsDateRangeOpen}");
        Assert.All(view.Descendants(p + "Calendar"), c =>
        {
            Assert.Equal("{Binding StartDate}", (string?)c.Attribute(chart + "CalendarRange.Start"));
            Assert.Equal("{Binding EndDate}", (string?)c.Attribute(chart + "CalendarRange.End"));
            Assert.Equal("{Binding IsRangeDraft}", (string?)c.Attribute(chart + "CalendarRange.IsDraft"));
        });
        Assert.Contains("{Binding CancelRangeCommand}", xaml);
        Assert.Contains("{Binding RangeValidationMessage}", xaml);
        XElement selected = Assert.Single(view.Descendants(p + "StackPanel"), e => (string?)e.Attribute("DataContext") == "{Binding Selected}");
        XElement cumulativeChart = Assert.Single(selected.Descendants(chart + "PnlChart"));
        Assert.Equal("{Binding CumulativePnl}", (string?)cumulativeChart.Attribute("Points"));
        Assert.Equal("{Binding PeriodStart}", (string?)cumulativeChart.Attribute("StartDate"));
        XElement cumulativeSection = Assert.IsType<XElement>(cumulativeChart.Parent);
        Assert.Equal(new[] { p + "StackPanel", chart + "PnlChart" }, cumulativeSection.Elements().Select(e => e.Name));
        XElement cumulativeHeader = Assert.Single(cumulativeSection.Elements(p + "StackPanel"));
        Assert.Equal("Cumulative Realized P&L", (string?)Assert.Single(cumulativeHeader.Elements(p + "TextBlock")).Attribute("Text"));
        XElement cumulativeHelp = Assert.Single(cumulativeHeader.Elements(p + "Button"));
        Assert.Equal("?", (string?)cumulativeHelp.Attribute("Content"));
        Assert.Equal("True", (string?)cumulativeHelp.Attribute("Focusable"));
        const string cumulativeHelpText = "Accumulates realized P&L from closed Trades in the selected period, starting at zero. This is not an account balance.";
        Assert.Equal(cumulativeHelpText, (string?)cumulativeHelp.Element(p + "Button.ToolTip")?.Element(p + "ToolTip")?.Attribute("Content"));
        Assert.Equal(cumulativeHelpText, (string?)cumulativeHelp.Attribute("AutomationProperties.HelpText"));
        Assert.NotNull(cumulativeHelp.Attribute("GotKeyboardFocus"));
        Assert.Equal("{Binding CoverageNote}", (string?)cumulativeChart.Attribute("AutomationProperties.HelpText"));
        XElement dailyChart = Assert.Single(selected.Descendants(chart + "DailyPnlChart"));
        Assert.Equal("{Binding DailyPnl}", (string?)dailyChart.Attribute("Points"));
        XElement dailySection = Assert.IsType<XElement>(dailyChart.Parent);
        Assert.Equal(new[] { p + "StackPanel", chart + "DailyPnlChart" }, dailySection.Elements().Select(e => e.Name));
        XElement dailyHeader = Assert.Single(dailySection.Elements(p + "StackPanel"));
        Assert.Equal("Daily P&L", (string?)Assert.Single(dailyHeader.Elements(p + "TextBlock")).Attribute("Text"));
        XElement dailyHelp = Assert.Single(dailyHeader.Elements(p + "Button"));
        Assert.Equal("?", (string?)dailyHelp.Attribute("Content"));
        Assert.Equal("True", (string?)dailyHelp.Attribute("Focusable"));
        const string dailyHelpText = "The overall net profit and loss realized per each trading day.";
        Assert.Equal(dailyHelpText, (string?)dailyHelp.Element(p + "Button.ToolTip")?.Element(p + "ToolTip")?.Attribute("Content"));
        Assert.Equal(dailyHelpText, (string?)dailyHelp.Attribute("AutomationProperties.HelpText"));
        Assert.NotNull(dailyHelp.Attribute("GotKeyboardFocus"));
        Assert.Equal("{Binding CoverageNote}", (string?)dailyChart.Attribute("AutomationProperties.HelpText"));
        XElement chartPanel = Assert.Single(selected.Descendants(chart + "DashboardCardPanel"),
            panel => panel.Descendants(chart + "PnlChart").Any());
        Assert.Equal("430", (string?)chartPanel.Attribute("MinimumCardWidth"));
        Assert.Equal("2", (string?)chartPanel.Attribute("MaximumColumns"));
        Assert.Equal(new[] { cumulativeSection.Parent, dailySection.Parent }, chartPanel.Elements(p + "Border").ToArray());
        Assert.Empty(dailySection.Elements(p + "TextBlock"));
        Assert.DoesNotContain("Show daily values", xaml);
        foreach (XElement c in new[] { cumulativeChart, dailyChart })
        {
            Assert.NotNull(c.Attribute("AutomationProperties.Name"));
            Assert.Equal("{Binding ActualWidth, RelativeSource={RelativeSource Self}, Converter={StaticResource DashboardPlotHeight}}",
                (string?)c.Attribute("Height"));
            Assert.Equal("{DynamicResource PtjSuccessBrush}", (string?)c.Attribute("PositiveBrush"));
            Assert.Equal("{DynamicResource PtjDangerBrush}", (string?)c.Attribute("NegativeBrush"));
            Assert.Equal("{DynamicResource PtjTextMutedBrush}", (string?)c.Attribute("NeutralBrush"));
        }
        Assert.Empty(selected.Descendants(p + "Expander"));
        Assert.DoesNotContain("Show cumulative values", xaml);
        Assert.Contains(selected.Descendants(p + "TextBlock"), t => (string?)t.Attribute("Text") == "{dashboard:CountUp SetupCoverage}" &&
            (string?)t.Attribute("AutomationProperties.Name") == "{Binding SetupSummary}");
        XElement setupLink = Assert.Single(selected.Descendants(p + "Button"), b => (string?)b.Attribute("Content") == "View Setup breakdown");
        Assert.Contains("DataContext.OpenSetupBreakdownCommand", (string?)setupLink.Attribute("Command"));
        Assert.Equal("{StaticResource PtjViewButtonStyle}", (string?)setupLink.Attribute("Style"));
        Assert.DoesNotContain(selected.Descendants(p + "ItemsControl"), c => (string?)c.Attribute("ItemsSource") == "{Binding Setups}");
        Assert.Contains(view.Descendants(p + "ItemsControl").Except(selected.Descendants(p + "ItemsControl")),
            c => (string?)c.Attribute("ItemsSource") == "{Binding RecentTrades}");
        Assert.Contains("TextWrapping=\"Wrap\"", xaml);
        Assert.DoesNotContain(view.Descendants(p + "TextBlock"), text => (string?)text.Attribute("Text") == "{Binding Explanation}");
        Assert.Contains("ToolTip=\"{Binding Explanation}\"", xaml);
        Assert.Contains("AutomationProperties.HelpText=\"{Binding Explanation}\"", xaml);
        XElement cards = Assert.Single(selected.Descendants(p + "ItemsControl"), c => (string?)c.Attribute("ItemsSource") == "{Binding Cards}");
        Assert.DoesNotContain(cards.Descendants(p + "TextBlock"), t =>
            ((string?)t.Attribute("Text")) is "Estimated" or "{Binding Badge}" or "{Binding IsEstimated}");
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement averages = Assert.Single(view.Descendants(p + "DataTemplate"), t => (string?)t.Attribute(x + "Key") == "AverageWinLossTemplate");
        XElement averageLayout = Assert.Single(averages.Elements(p + "Grid"));
        Assert.Equal(new[] { "*", "Auto" }, averageLayout.Element(p + "Grid.RowDefinitions")!.Elements(p + "RowDefinition").Select(c => (string?)c.Attribute("Height")));
        XElement comparisonGroup = Assert.Single(averageLayout.Elements(p + "Grid"));
        Assert.Equal("Center", (string?)comparisonGroup.Attribute("VerticalAlignment"));
        Assert.Equal(new[] { "Auto", "Auto" }, comparisonGroup.Element(p + "Grid.RowDefinitions")!.Elements(p + "RowDefinition").Select(c => (string?)c.Attribute("Height")));
        XElement barRow = Assert.Single(comparisonGroup.Elements(p + "Grid"), g => g.Attribute("Grid.Row") is null);
        Assert.Equal(new[] { "*", "4*", "*" }, barRow.Element(p + "Grid.ColumnDefinitions")!.Elements(p + "ColumnDefinition").Select(c => (string?)c.Attribute("Width")));
        XElement comparison = Assert.Single(barRow.Elements(chart + "AverageComparisonBar"));
        Assert.Equal("1", (string?)comparison.Attribute("Grid.Column"));
        XElement ratio = Assert.Single(averageLayout.Descendants(p + "TextBlock"), t => (string?)t.Attribute("Text") == "{dashboard:CountUp RatioNumber}");
        Assert.Equal("1", (string?)ratio.Attribute("Grid.Row"));
        Assert.Equal("Center", (string?)ratio.Attribute("TextAlignment"));
        Assert.Contains("Win / Loss ratio", (string?)ratio.Attribute("AutomationProperties.Name"));
        XElement amountRow = Assert.Single(comparisonGroup.Elements(p + "Grid"), g => (string?)g.Attribute("Grid.Row") == "1");
        Assert.Equal(new[] { "*", "*" }, amountRow.Element(p + "Grid.ColumnDefinitions")!.Elements(p + "ColumnDefinition").Select(c => (string?)c.Attribute("Width")));
        Assert.Equal("Right", (string?)Assert.Single(amountRow.Elements(p + "TextBlock"), t => (string?)t.Attribute("Grid.Column") == "1").Attribute("TextAlignment"));
        Assert.Contains(averages.Descendants(p + "TextBlock"), t => (string?)t.Attribute("Text") == "{dashboard:CountUp WinAmount}" &&
            (string?)t.Attribute("Foreground") == "{DynamicResource PtjSuccessBrush}");
        Assert.Contains(averages.Descendants(p + "TextBlock"), t => (string?)t.Attribute("Text") == "{dashboard:CountUp LossAmount}" &&
            (string?)t.Attribute("Foreground") == "{DynamicResource PtjDangerBrush}");
        Assert.Contains("{Binding RatioText", averages.ToString());
        Assert.Single(cards.Descendants(chart + "DashboardCardPanel"));
        XElement cardBorder = Assert.Single(cards.Descendants(p + "DataTemplate").First().Elements(p + "Border"));
        Assert.Null(cardBorder.Attribute("Width"));
        Assert.DoesNotContain(cardBorder.Descendants(p + "Setter"), setter => (string?)setter.Attribute("Property") == "Width");
        XElement cardLayout = cardBorder.Element(p + "Grid")!;
        Assert.Equal(new[] { "Auto", "*" }, cardLayout.Element(p + "Grid.RowDefinitions")!.Elements(p + "RowDefinition").Select(c => (string?)c.Attribute("Height")));
        Assert.Contains(cardLayout.Elements(p + "TextBlock"), t =>
            (string?)t.Attribute("Text") == "{Binding Label}" && (string?)t.Attribute("Style") == "{StaticResource PtjSecondaryTextStyle}");
        Assert.Contains(cardLayout.Elements(p + "ContentControl"), c =>
            (string?)c.Attribute("Grid.Row") == "1" && (string?)c.Attribute("ContentTemplate") == "{StaticResource AverageWinLossTemplate}");
        XElement cardValue = Assert.Single(cards.Descendants(p + "TextBlock"), t => (string?)t.Attribute("Text") == "{dashboard:CountUp Number}");
        Assert.Equal("{StaticResource DashboardCardValueStyle}", (string?)cardValue.Attribute("Style"));
        Assert.Null(cardValue.Attribute("Foreground"));
        XElement valueStyle = Assert.Single(view.Descendants(p + "Style"), s => (string?)s.Attribute(x + "Key") == "DashboardCardValueStyle");
        Assert.Contains(valueStyle.Elements(p + "Setter"), s =>
            (string?)s.Attribute("Property") == "Foreground" && (string?)s.Attribute("Value") == "{DynamicResource PtjTextPrimaryBrush}");
        foreach (var (outcome, brush) in new[] { ("Positive", "PtjSuccessBrush"), ("Negative", "PtjDangerBrush") })
        {
            XElement trigger = Assert.Single(valueStyle.Descendants(p + "DataTrigger"), t =>
                (string?)t.Attribute("Binding") == "{Binding PnlValue, Converter={StaticResource PnlOutcome}}" &&
                (string?)t.Attribute("Value") == $"{{x:Static converters:PnLOutcome.{outcome}}}");
            Assert.Equal($"{{DynamicResource {brush}}}", (string?)Assert.Single(trigger.Elements(p + "Setter")).Attribute("Value"));
        }
        Assert.Equal("{Binding}", (string?)comparison.Attribute("Value"));
        Assert.Equal("True", (string?)comparison.Attribute("Focusable"));
        Assert.Equal("{Binding Description}", (string?)comparison.Attribute("AutomationProperties.Name"));
        Assert.Equal("{DynamicResource PtjSuccessBrush}", (string?)comparison.Attribute("WinBrush"));
        Assert.Equal("{DynamicResource PtjDangerBrush}", (string?)comparison.Attribute("LossBrush"));
        Assert.Equal("{DynamicResource PtjTextMutedBrush}", (string?)comparison.Attribute("NeutralBrush"));
        Assert.DoesNotContain(view.Descendants(p + "DataTemplate"), t => (string?)t.Attribute(x + "Key") == "DailyValues");
        Assert.DoesNotContain(view.Descendants(p + "DataTemplate"), t => (string?)t.Attribute(x + "Key") == "CumulativeValues");
        Assert.Equal(2, view.Descendants(chart + "OutcomeRing").Count());
        foreach (XElement ring in view.Descendants(chart + "OutcomeRing"))
        {
        Assert.Equal("True", (string?)ring.Attribute("Focusable"));
        Assert.Equal("{Binding Description}", (string?)ring.Attribute("AutomationProperties.Name"));
        Assert.Equal("{DynamicResource PtjSuccessBrush}", (string?)ring.Attribute("WinBrush"));
        Assert.Equal("{DynamicResource PtjDangerBrush}", (string?)ring.Attribute("LossBrush"));
        Assert.Equal("{DynamicResource PtjTextMutedBrush}", (string?)ring.Attribute("NeutralBrush"));
        }
        foreach (var (number, accessibleName) in new[]
        {
            ("Percentage", "{Binding Value}"), ("Wins", "{Binding WinsText}"),
            ("Losses", "{Binding LossesText}"), ("BreakEvens", "{Binding BreakEvensText}"),
            ("FactorNumber", "{Binding Value}"),
            ("ProfitAmount, Prefix='Profit: '", "{Binding ProfitText, StringFormat=Profit: {0}}"),
            ("LossAmount, Prefix='Loss: '", "{Binding LossText, StringFormat=Loss: {0}}")
        })
            Assert.Contains(view.Descendants(p + "TextBlock"), t =>
                (string?)t.Attribute("Text") == $"{{dashboard:CountUp {number}}}" &&
                (string?)t.Attribute("AutomationProperties.Name") == accessibleName);
        Assert.Contains("{Binding HasBreakEvens", xaml);
        XElement recent = Assert.Single(view.Descendants(p + "ItemsControl"), c => (string?)c.Attribute("ItemsSource") == "{Binding RecentTrades}");
        XElement action = Assert.Single(recent.Descendants(p + "Button"));
        Assert.Contains("ViewTradeCommand", (string?)action.Attribute("Command"));
        Assert.Equal("{Binding}", (string?)action.Attribute("CommandParameter"));
        Assert.Contains("PtjTradeOutcomeRowStyle", xaml);
        Assert.Contains("{Binding TradingAccountName}", xaml);
        Assert.Contains("MaxHeight=\"36\"", xaml);
        Assert.Contains("{0:F2}", xaml);
        Assert.Contains("HorizontalScrollBarVisibility=\"Auto\"", xaml);
    }
}
