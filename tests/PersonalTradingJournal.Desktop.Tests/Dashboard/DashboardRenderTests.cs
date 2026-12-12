using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Desktop.Views.Dashboard;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed partial class DashboardRenderTests
{
    private const int ViewportHeight = 840;
    private static readonly (int Width, int Dpi, int Columns)[] Layouts =
        [(1280, 96, 4), (700, 144, 2), (390, 240, 1)];

    [Fact]
    public async Task CompiledDashboardReflowsFromInitialLoadingThroughPopulatedAndEmptyResults()
    {
        const string host = "PTJ_DASHBOARD_RENDER_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(DashboardRenderTests), "dashboard-responsive", host,
                TimeSpan.FromSeconds(110), caseHangTimeout: TimeSpan.FromSeconds(75));
            return;
        }

        await CalendarStaTest.RunAsync(() =>
        {
            var app = System.Windows.Application.Current ?? new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            try
            {
                void VerifyTheme(string theme)
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    if (theme == "Light") VerifyFirstLoadAndRefreshMotion();
                    VerifyDashboard(theme);
                }
                Assert.Multiple(VerifyLiveRevealClocks, () => VerifyTheme("Light"), () => VerifyTheme("Dark"));
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }, timeout: TimeSpan.FromSeconds(65));
    }

    private static void VerifyDashboard(string theme)
    {
        var pending = new TaskCompletionSource<DashboardAnalyticsSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new FakeDashboardAnalyticsReader { Read = (_, _) => pending.Task };
        var vm = new DashboardViewModel(reader, TimeProvider.System, RecentTradesForReveal(), new FakeTradingAccountReader())
        {
            OpenBreakdownAsync = _ => Task.CompletedTask
        };
        var view = new DashboardView { DataContext = vm };
        DashboardReveal.SetMotionEnabled(view, false); // Drive each capture to an exact frame.
        view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
        var scroll = Assert.IsType<ScrollViewer>(view.Content);
        var skeleton = (FrameworkElement)view.FindName("LoadingSkeleton");
        var content = (FrameworkElement)view.FindName("AnalyticsContent");
        var cards = (ItemsControl)view.FindName("DashboardMetricCards");
        var link = (Button)view.FindName("ViewSetupBreakdown");

        Task initialLoad = vm.ActivateAsync();
        foreach (var (width, dpi, columns) in Layouts)
        {
            Arrange(view, width, dpi);
            Assert.Equal(Visibility.Visible, skeleton.Visibility);
            Assert.Equal(Visibility.Collapsed, content.Visibility);
            CheckTiles((Panel)skeleton.FindName("PlaceholderCards"), columns);
            CheckSpotlightLayout((Panel)skeleton.FindName("PlaceholderTradeSpotlights"), columns == 4);
            SaveRender(view, theme, "loading", dpi);
        }

        decimal[] gross = [75, -32, 90, 43, -28, 17, -10, 52, -90, 125, 34, -9];
        var setup = Guid.NewGuid();
        var facts = gross.Select((value, i) => DashboardViewModelTests.Fact(value, costs: 2, day: i + 1)
            with
            {
                TradingSetupId = i % 4 == 0 ? null : setup,
                InstrumentSymbol = i == 8 ? "MNQZ6" : "MESZ6",
                Direction = i == 8 ? TradeDirection.Short : TradeDirection.Long,
                Size = i == 8 ? 2m : 4m,
                AverageEntryPrice = i == 8 ? 18500.25m : 5500.25m,
                AverageExitPrice = i == 8 ? 18522.75m : 5506.50m
            });
        pending.SetResult(DashboardMetricCalculator.Calculate(facts, [new(setup, "Opening range", true)]));
        Pump(initialLoad);
        CheckRecentTradeReveal(view);

        Size widePlot = default;
        foreach (var (width, dpi, columns) in Layouts)
        {
            scroll.ScrollToTop();
            Arrange(view, width, dpi);
            Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
            Assert.Equal(Visibility.Visible, content.Visibility);
            Assert.True(link.IsEnabled);
            var cardPanel = Assert.Single(Find<DashboardCardPanel>(cards));
            Assert.Equal(vm.Selected!.Cards.Count, cardPanel.Children.Count);
            CheckTiles(cardPanel, columns);
            SaveRender(view, theme, "metrics", dpi);

            var spotlights = (DashboardCardPanel)view.FindName("TradeSpotlights");
            CheckSpotlightLayout(spotlights, columns == 4);
            scroll.ScrollToVerticalOffset(Bounds(spotlights, (FrameworkElement)scroll.Content).Top);
            view.UpdateLayout();
            SaveRender(view, theme, "best-worst-trades", dpi);

            var charts = (DashboardCardPanel)view.FindName("DashboardCharts");
            Assert.Equal(Visibility.Visible, scroll.ComputedVerticalScrollBarVisibility);
            var scrollbar = Assert.IsType<ScrollBar>(scroll.Template.FindName("PART_VerticalScrollBar", scroll));
            double scrollbarLeft = Bounds(scrollbar, view).Left;
            double rightmostTile = cardPanel.Children.Cast<ContentPresenter>().Max(tile => Bounds(tile, view).Right);
            double rightmostChart = charts.Children.Cast<Border>().Max(chart => Bounds(chart, view).Right);
            Assert.InRange(scrollbarLeft - rightmostTile, 15, 17);
            Assert.InRange(scrollbarLeft - rightmostChart, 15, 17);
            var cumulative = Assert.Single(Find<PnlChart>(charts));
            var daily = Assert.Single(Find<DailyPnlChart>(charts));
            Assert.Equal(gross.Sum() - 2 * gross.Length, cumulative.Points![^1].Value);
            Assert.Equal(gross.Select(v => (decimal?)(v - 2)), daily.Points!.Select(p => p.Value));
            Rect first = Bounds(cumulative, charts), second = Bounds(daily, charts);
            Assert.InRange(first.Left, 0, charts.ActualWidth);
            Assert.InRange(second.Right, 1, charts.ActualWidth + 1);
            Assert.InRange(Math.Abs(first.Width - second.Width), 0, 1);
            Assert.InRange(Math.Abs(first.Height - second.Height), 0, 1);
            if (columns == 4)
            {
                Assert.True(second.Left > first.Right);
                widePlot = first.Size;
                scroll.ScrollToVerticalOffset(Bounds(cards, (FrameworkElement)scroll.Content).Top);
                view.UpdateLayout();
                VerifyRevealFrames(view, theme, cards, cumulative, daily, vm.Selected!);
            }
            else Assert.True(second.Top > first.Bottom);
            if (columns == 1)
            {
                Assert.InRange(first.Width, 1, widePlot.Width - 1);
                Assert.InRange(first.Height, 1, widePlot.Height - 1);
            }

            scroll.ScrollToVerticalOffset(Bounds(charts, (FrameworkElement)scroll.Content).Top);
            view.UpdateLayout();
            SaveRender(view, theme, "charts", dpi);
        }

        reader.Read = (_, _) => Task.FromResult(DashboardMetricCalculator.Calculate([]));
        Pump(vm.RefreshAsync());
        Arrange(view, 700, 96);
        Assert.True(vm.IsEmpty);
        Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
        Assert.Empty(Assert.Single(Find<DailyPnlChart>(content)).Points!);
        Assert.False(link.IsEnabled);
        CheckEmptySpotlights(view, vm.Selected!);

        reader.Read = (_, _) => Task.FromException<DashboardAnalyticsSnapshot>(new IOException("Synthetic read failure"));
        Pump(vm.RefreshAsync());
        view.UpdateLayout();
        Assert.False(string.IsNullOrEmpty(vm.ErrorMessage));
        Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
        Assert.Contains(Find<TextBlock>(view), text => text.Text == vm.ErrorMessage && text.Visibility == Visibility.Visible);
        vm.Deactivate();
        view.DataContext = null;
    }

    private static void VerifyRevealFrames(DashboardView view, string theme, ItemsControl cards,
        PnlChart cumulative, DailyPnlChart daily, DashboardCurrencyPresentation report)
    {
        var net = report.Cards.Single(card => card.Label == "Net P&L");
        var worst = report.Cards.Single(card => card.Label == "Worst Day");
        var netTile = (ContentPresenter)cards.ItemContainerGenerator.ContainerFromItem(net);
        var worstTile = (ContentPresenter)cards.ItemContainerGenerator.ContainerFromItem(worst);
        var rings = Find<OutcomeRing>(cards).Where(ring => ring.Value?.IsAvailable == true).ToArray();
        Assert.Equal(2, rings.Length);
        var bar = Assert.Single(Find<AverageComparisonBar>(cards), item => item.Value?.HasComparison == true);
        FrameworkElement[] graphs = [cumulative, daily, .. rings, bar];

        // A detached view has no active clock and must immediately show the final report.
        Assert.Equal(1d, DashboardReveal.GetProgress(view));
        Assert.Contains(Find<TextBlock>(netTile), text => text.Text == net.Value);
        var finalFrame = RenderDashboard(view, 96);
        byte[][] finalPixels = graphs.Select(g => ReadPixels(finalFrame, Bounds(g, view))).ToArray();
        byte[][] previous = finalPixels;
        var observations = daily.Points!.Select(point => point.Value).ToArray();
        foreach (int percent in new[] { 0, 50, 100 })
        {
            double progress = percent / 100d;
            DashboardReveal.SetProgress(view, progress);
            view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            view.UpdateLayout();
            Assert.Equal(DashboardCurrencyPresentation.Money(net.PnlValue * percent / 100m, "USD"),
                Assert.Single(Find<TextBlock>(netTile), text => AutomationProperties.GetName(text) == net.Value).Text);
            Assert.Equal(DashboardCurrencyPresentation.Money(worst.PnlValue * percent / 100m, "USD"),
                Assert.Single(Find<TextBlock>(worstTile), text => AutomationProperties.GetName(text) == worst.Value).Text);
            CheckSpotlightValues(view, report, progress);
            Assert.Equal(observations, daily.Points!.Select(point => point.Value));
            Assert.Equal(net.PnlValue, cumulative.Points![^1].Value);
            Assert.All(graphs, graph => Assert.Equal(progress, DashboardReveal.GetProgress(graph)));
            var frame = RenderDashboard(view, 96);
            SaveRender(view, theme, $"reveal-{percent:D3}", 96, frame);
            byte[][] pixels = graphs.Select(g => ReadPixels(frame, Bounds(g, view))).ToArray();
            for (int i = 0; i < graphs.Length; i++)
            {
                Assert.False(pixels[i].AsSpan().SequenceEqual(previous[i]),
                    $"{graphs[i].GetType().Name} did not change at {percent}%.");
                if (percent == 100)
                    Assert.True(pixels[i].AsSpan().SequenceEqual(finalPixels[i]),
                        $"{graphs[i].GetType().Name} differs from its unanimated final frame.");
            }
            previous = pixels;
        }
        view.ClearValue(DashboardReveal.ProgressProperty);
    }

    private static byte[] ReadPixels(BitmapSource frame, Rect bounds)
    {
        // The animation frames use 96 DPI, so the control's on-screen DIPs match the bitmap pixels.
        bounds.Intersect(new Rect(0, 0, frame.PixelWidth, frame.PixelHeight));
        Assert.False(bounds.IsEmpty);
        int x = (int)Math.Ceiling(bounds.Left), y = (int)Math.Ceiling(bounds.Top);
        var crop = new Int32Rect(x, y, (int)Math.Floor(bounds.Right) - x, (int)Math.Floor(bounds.Bottom) - y);
        Assert.True(crop.Width > 0 && crop.Height > 0);
        int stride = crop.Width * 4;
        var pixels = new byte[stride * crop.Height];
        frame.CopyPixels(crop, pixels, stride, 0);
        return pixels;
    }

    private static void CheckTiles(Panel panel, int columns)
    {
        Rect[] tiles = panel.Children.Cast<ContentPresenter>()
            .Select(container => Bounds(Assert.IsType<Border>(VisualTreeHelper.GetChild(container, 0)), panel)).ToArray();
        Assert.True(tiles.Length > columns);
        Rect first = tiles[0];
        Assert.True(first.Width > 0 && first.Height > 0);
        Assert.Equal(columns, tiles.Count(tile => Math.Abs(tile.Top - first.Top) <= 1));
        foreach (Rect tile in tiles)
        {
            Assert.InRange(Math.Abs(tile.Width - first.Width), 0, 1);
            Assert.InRange(Math.Abs(tile.Height - first.Height), 0, 1);
            Assert.InRange(tile.Right, 0, panel.ActualWidth + 1);
        }
        Assert.True(tiles[columns].Top > first.Bottom);
    }

    private static Rect Bounds(FrameworkElement child, FrameworkElement ancestor) =>
        child.TransformToAncestor(ancestor).TransformBounds(new Rect(child.RenderSize));

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var descendant in Find<T>(child)) yield return descendant;
        }
    }

    private static void Arrange(DashboardView view, int width, int dpi)
    {
        VisualTreeHelper.SetRootDpi(view, new(dpi / 96d, dpi / 96d));
        var size = new Size(width, ViewportHeight);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
    }

    private static RenderTargetBitmap RenderDashboard(DashboardView view, int dpi)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * dpi / 96),
            (int)Math.Ceiling(view.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(view);
        return bitmap;
    }

    private static void SaveRender(DashboardView view, string theme, string state, int dpi, BitmapSource? frame = null)
    {
        string output = Environment.GetEnvironmentVariable("PTJ_TEST_RESULTS_DIRECTORY") ?? AppContext.BaseDirectory;
        string folder = Directory.CreateDirectory(Path.Combine(output, "dashboard-renders")).FullName;
        var bitmap = frame ?? RenderDashboard(view, dpi);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, $"{theme}-{state}-{view.ActualWidth:0}dip-{dpi}dpi.png"));
        encoder.Save(file);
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
