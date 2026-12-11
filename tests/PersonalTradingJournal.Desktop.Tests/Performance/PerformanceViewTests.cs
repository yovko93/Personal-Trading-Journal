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
            using var vm = new PerformanceFixture().Create();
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
                    Assert.True(width < 950 ? b.Top > a.Bottom : b.Left > a.Right);
                    Assert.True(a.Width > 140 && b.Width > 140 && a.Left >= 0 && b.Right <= width);
                    Assert.Same(vm.Applied.Previous, ((Button)view.FindName("PreviousButton")).CommandParameter);
                    Assert.Same(vm.SelectedEpisode, ((ComboBox)view.FindName("EpisodePicker")).SelectedItem);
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

    private static void VerifyReturnAfterTradeDeletion(bool drawdown)
    {
        var fixture = new PerformanceFixture();
        var firstId = Guid.NewGuid();
        var lastId = Guid.NewGuid();
        bool deleted = false;
        fixture.Read = (query, _) =>
        {
            var first = query.Current.ClosedFromUtc!.Value.AddHours(9);
            var last = first.AddDays(1);
            List<TradeAnalyticsFact> facts = [new(firstId, TradeStatus.Closed, first, first, query.Currency, null, 25, 0, 25)];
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

        Pump(vm.RefreshAsync());
        chart.Plot = drawdown ? vm.Applied!.Drawdown : vm.Applied!.Curve;
        opened.Clear();
        Assert.True(chart.SelectByKey(Key.Enter));
        Assert.Equal(lastId, Assert.Single(opened));

        vm.Deactivate();
        deleted = true;
        vm.OnDataCommitted();
        Pump(vm.ActivateAsync());
        chart.Plot = drawdown ? vm.Applied!.Drawdown : vm.Applied!.Curve;
        Assert.Single(chart.Plot.Current);
        Assert.Contains("no longer available", AutomationProperties.GetItemStatus(chart));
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
