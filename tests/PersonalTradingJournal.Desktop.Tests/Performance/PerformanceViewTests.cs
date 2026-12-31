using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using PersonalTradingJournal.Desktop.Navigation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Performance;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Performance;

public sealed class PerformanceViewTests
{
    [Fact]
    public async Task AppliedChartsComparisonAndActionsReflowAtMultipleDpiSettings()
    {
        const string host = "PTJ_PERFORMANCE_RENDER_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(PerformanceViewTests), "performance-overview", host,
                TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }
        await CalendarStaTest.RunAsync(() =>
        {
            var app = System.Windows.Application.Current ?? new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var fixture = new PerformanceFixture();
            fixture.Read = (query, _) => Task.FromResult(fixture.Sample(query, comparable: true));
            using var vm = fixture.Create();
            vm.OpenBreakdownAsync = _ => Task.CompletedTask;
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            try
            {
                PerformanceTradeContext? opened = null;
                vm.OpenTradesAsync = context => { opened = context; return Task.CompletedTask; };
                Pump(vm.ActivateAsync());
                vm.Account = vm.Accounts[1];
                Pump(vm.ApplyAsync());
                foreach (string theme in new[] { "Light", "Dark" })
                foreach (var (width, dpi) in new[] { (1280, 96), (1024, 192), (440, 240) })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    var view = new PerformanceView { DataContext = vm };
                    VisualTreeHelper.SetRootDpi(view, new(dpi / 96d, dpi / 96d));
                    var size = new Size(width, 1000);
                    view.Measure(size);
                    view.Arrange(new Rect(size));
                    view.UpdateLayout();
                    var curve = (PerformanceChart)view.FindName("CumulativeChart");
                    var dd = (PerformanceChart)view.FindName("DrawdownChart");
                    Assert.Same(vm.Applied!.Drawdown, dd.Plot);
                    Assert.Same(vm.Applied.Curve, curve.Plot);
                    var peer = UIElementAutomationPeer.CreatePeerForElement(dd);
                    Assert.Contains("drawdown", peer.GetName());
                    Assert.True(curve.SelectByKey(Key.Down));
                    Assert.Contains("Previous", AutomationProperties.GetItemStatus(curve));
                    Assert.True(curve.SelectByKey(Key.Enter));
                    Assert.Same(vm.Applied.Curve.Previous[0].Target.Cohort, opened!.Cohort);
                    Assert.True(dd.SelectByKey(Key.Home));
                    Assert.True(dd.SelectByKey(Key.Right));
                    Assert.Contains("2 Trades", peer.GetItemStatus());
                    Assert.True(dd.SelectByKey(Key.Enter));
                    Assert.Same(vm.Applied.Drawdown.Current[1].Target.Cohort, opened!.Cohort);
                    Assert.Equal(7, ((ItemsControl)view.FindName("ComparisonRows")).Items.Count);
                    var a = curve.TransformToAncestor(view).TransformBounds(new Rect(curve.RenderSize));
                    var b = dd.TransformToAncestor(view).TransformBounds(new Rect(dd.RenderSize));
                    Assert.True(b.Top > a.Bottom);
                    Assert.Same(vm.SelectedEpisode, dd.SelectedEpisode);
                    Assert.Equal(width >= 620, ((Border)view.FindName("ComparisonHeader")).Visibility == Visibility.Visible);
                    Assert.True(a.Width > 140 && b.Width > 140 && a.Left >= 0 && b.Right <= width);
                    Assert.Same(vm.Applied.Previous, ((Button)view.FindName("PreviousButton")).CommandParameter);
                    Assert.True(((Button)view.FindName("CurrentSetup")).IsEnabled);
                    Assert.True(((Button)view.FindName("PreviousSetup")).IsEnabled);
                    Assert.Contains("1/4 eligible", ((TextBlock)view.FindName("AverageR")).Text);
                    Assert.Contains("Trade count", ((TextBlock)view.FindName("ChangeExplanation")).Text);
                    Assert.Same(vm.SelectedEpisode, ((ComboBox)view.FindName("EpisodePicker")).SelectedItem);
                    VerifyContrast(view);
                    string folder = Path.Combine(AppContext.BaseDirectory, "performance-renders");
                    Directory.CreateDirectory(folder);
                    var scroll = (ScrollViewer)view.FindName("PageScroll");
                    int pages = Math.Max(1, (int)Math.Ceiling(scroll.ExtentHeight / scroll.ViewportHeight));
                    for (int page = 0; page < pages; page++)
                    {
                        scroll.ScrollToVerticalOffset(page * scroll.ViewportHeight);
                        view.UpdateLayout();
                        var bitmap = new RenderTargetBitmap(width * dpi / 96, 1000 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                        bitmap.Render(view);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(folder, $"{theme}-{width}-{dpi}-{page}.png"));
                        encoder.Save(file);
                    }
                    scroll.ScrollToTop();
                    vm.ToggleRangeCommand.Execute(null);
                    view.UpdateLayout();
                    Assert.Equal(Visibility.Visible, view.RangePanel.Visibility);
                    Assert.Equal(Visibility.Collapsed, view.ApplyFiltersButton.Visibility);
                    Assert.Equal(vm.StartDate, view.StartCalendar.SelectedDate);
                    Assert.Equal(vm.EndDate, view.EndCalendar.SelectedDate);
                    Assert.Equal(vm.StartDate!.Value.Month, view.StartCalendar.DisplayDate.Month);
                    foreach (var calendar in new[] { view.StartCalendar, view.EndCalendar })
                    {
                        var item = (Control)calendar.Template.FindName("PART_CalendarItem", calendar);
                        var month = (Grid)item.Template.FindName("PART_MonthView", item);
                        var headings = month.Children.OfType<TextBlock>().Where(t => Grid.GetRow(t) == 0).ToArray();
                        Assert.Equal(7, headings.Length);
                        Assert.All(headings, title => Assert.False(string.IsNullOrWhiteSpace(title.Text)));
                    }
                    Assert.Equal(vm.RangeLabel, view.PeriodLabel.Text);
                    Assert.Equal(0, scroll.ScrollableWidth);
                    foreach (var control in new FrameworkElement[] { view.DateRangeControl, view.StartCalendar,
                        view.EndCalendar, view.PickLastMonth, view.ApplyRangeButton })
                    {
                        var bounds = control.TransformToAncestor(view).TransformBounds(new Rect(control.RenderSize));
                        Assert.True(bounds.Left >= 0 && bounds.Right <= width && bounds.Width > 0, control.Name);
                    }
                    if (width == 1280)
                    {
                        var bitmap = new RenderTargetBitmap(width, 480, dpi, dpi, PixelFormats.Pbgra32);
                        bitmap.Render(view);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(folder, $"{theme}-range.png"));
                        encoder.Save(file);
                    }
                    vm.CancelRange();
                    view.UpdateLayout();
                    Assert.Equal(Visibility.Collapsed, view.RangePanel.Visibility);
                    Assert.Equal(Visibility.Visible, view.ApplyFiltersButton.Visibility);
                    if (width == 1280)
                    {
                        // Switch the palette on the same visual tree, including already generated rows.
                        var alternate = CalendarViewLayoutTests.SharedThemeResources(theme == "Light" ? "Dark" : "Light");
                        view.Resources.MergedDictionaries.Add(alternate);
                        view.UpdateLayout();
                        VerifyContrast(view);
                    }
                    view.DataContext = null;
                }
                vm.Preset = PerformancePreset.Custom;
                vm.StartText = "bad";
                Pump(vm.ApplyAsync());
                Assert.NotEmpty(vm.Validation);
                VerifyReturnAfterTradeDeletion(drawdown: false);
                VerifyReturnAfterTradeDeletion(drawdown: true);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        });
    }

    private static void VerifyContrast(PerformanceView view)
    {
        static double Linear(byte component)
        {
            double c = component / 255d;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        static IEnumerable<TextBlock> Labels(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is TextBlock text) yield return text;
                else foreach (var nested in Labels(child)) yield return nested;
            }
        }

        var surface = ((SolidColorBrush)view.FindResource("PtjSurfaceBrush")).Color;
        foreach (var name in new[] { "Cards", "ComparisonRows", "ConsistencyRows" })
        {
            var items = Assert.IsType<ItemsControl>(view.FindName(name));
            var labels = Labels(items).Where(t => t.Text.Length > 0 && t.Visibility == Visibility.Visible).ToArray();
            Assert.NotEmpty(labels);
            foreach (var text in labels)
            {
                var location = text.TransformToAncestor(items).TransformBounds(new Rect(text.RenderSize));
                Assert.True(location.Left >= -1 && location.Right <= items.ActualWidth + 1,
                    $"{text.Text} spans {location.Left} to {location.Right} in {items.ActualWidth} DIP.");
                DependencyObject ancestor = text;
                while (ancestor is not Border { Background: SolidColorBrush })
                    ancestor = VisualTreeHelper.GetParent(ancestor) ?? throw new InvalidOperationException(text.Text);
                var background = ((SolidColorBrush)((Border)ancestor).Background).Color;
                Assert.Equal(surface, background);
                var foreground = Assert.IsType<SolidColorBrush>(text.Foreground).Color;
                double a = Luminance(foreground), b = Luminance(background);
                double ratio = (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
                Assert.True(ratio >= 4.5, $"{text.Text} uses {foreground} on {background}, contrast {ratio:F2}");
            }
        }
    }

    private static void VerifyReturnAfterTradeDeletion(bool drawdown)
    {
        var fixture = new PerformanceFixture();
        var firstId = Guid.NewGuid();
        var lastId = Guid.NewGuid();
        var earlierId = Guid.NewGuid();
        bool inserted = false;
        bool deleted = false;
        fixture.Read = (query, _) =>
        {
            var first = query.Current.ClosedFromUtc!.Value.AddDays(1).AddHours(9);
            var last = first.AddDays(1);
            List<TradeAnalyticsFact> facts = [new(firstId, TradeStatus.Closed, first, first, query.Currency, null, 25, 0, 25)];
            if (inserted) facts.Add(new(earlierId, TradeStatus.Closed, first.AddDays(-1), first.AddDays(-1), query.Currency, null, 5, 0, 5));
            if (!deleted) facts.Add(new(lastId, TradeStatus.Closed, last, last, query.Currency, null, -10, 0, -10));
            return Task.FromResult(PerformanceCalculator.Calculate(query, facts));
        };
        using var vm = fixture.Create();
        var opened = new List<Guid>();
        vm.OpenTradesAsync = context =>
        {
            opened.Add(Assert.Single(context.Cohort.TradeIds));
            return Task.CompletedTask;
        };
        Pump(vm.ActivateAsync());
        var chart = new PerformanceChart { DataContext = vm, Plot = drawdown ? vm.Applied!.Drawdown : vm.Applied!.Curve };
        Assert.True(chart.SelectByKey(Key.End));
        Assert.True(chart.SelectByKey(Key.Enter));
        Assert.Equal(lastId, Assert.Single(opened));

        inserted = true;
        vm.OnDataCommitted();
        Pump(vm.LoadTask);
        chart.Plot = drawdown ? vm.Applied!.Drawdown : vm.Applied!.Curve;
        Assert.Contains(drawdown ? "Close 3" : "Day 3", AutomationProperties.GetItemStatus(chart));
        opened.Clear();
        Assert.True(chart.SelectByKey(Key.Enter));
        Assert.Equal(lastId, Assert.Single(opened));

        vm.Deactivate();
        inserted = false;
        deleted = true;
        vm.OnDataCommitted();
        Pump(vm.ActivateAsync());
        chart.Plot = drawdown ? vm.Applied!.Drawdown : vm.Applied!.Curve;
        Assert.Single(chart.Plot.Current);
        Assert.Contains("no longer available", AutomationProperties.GetItemStatus(chart));
        // A switch-period key cannot select a replacement on a single-series plot.
        Assert.False(chart.SelectByKey(Key.Up));
        Assert.False(chart.SelectByKey(Key.Down));
        Assert.True(chart.SelectByKey(Key.Enter));
        Assert.Single(opened);
        deleted = false;
        Pump(vm.RefreshAsync());
        chart.Plot = drawdown ? vm.Applied!.Drawdown : vm.Applied!.Curve;
        Assert.True(chart.SelectByKey(Key.Enter));
        Assert.Single(opened);
        Assert.True(chart.SelectByKey(Key.Right));
        Assert.True(chart.SelectByKey(Key.Enter));
        Assert.Equal(new[] { lastId, firstId }, opened);
    }

    private static void Pump(Task task)
    {
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            task.GetAwaiter().OnCompleted(() => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        }
        task.GetAwaiter().GetResult();
    }
}
