using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed class DashboardRenderTests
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
                foreach (string theme in new[] { "Light", "Dark" })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    VerifyDashboard(theme);
                }
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }, timeout: TimeSpan.FromSeconds(65));
    }

    private static void VerifyDashboard(string theme)
    {
        var pending = new TaskCompletionSource<DashboardAnalyticsSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new FakeDashboardAnalyticsReader { Read = (_, _) => pending.Task };
        var vm = new DashboardViewModel(reader, TimeProvider.System, new FakeTradeListReader(), new FakeTradingAccountReader())
        {
            OpenBreakdownAsync = _ => Task.CompletedTask
        };
        var view = new DashboardView { DataContext = vm };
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
            SaveRender(view, theme, "loading", dpi);
        }

        decimal[] gross = [75, -32, 90, 43, -28, 17, -10, 52, -90, 122, 34, -9];
        var setup = Guid.NewGuid();
        var facts = gross.Select((value, i) => DashboardViewModelTests.Fact(value, costs: 2, day: i + 1)
            with { TradingSetupId = i % 4 == 0 ? null : setup });
        pending.SetResult(DashboardMetricCalculator.Calculate(facts, [new(setup, "Opening range", true)]));
        Pump(initialLoad);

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

            var charts = (FrameworkElement)view.FindName("DashboardCharts");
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

        reader.Read = (_, _) => Task.FromException<DashboardAnalyticsSnapshot>(new IOException("Synthetic read failure"));
        Pump(vm.RefreshAsync());
        view.UpdateLayout();
        Assert.False(string.IsNullOrEmpty(vm.ErrorMessage));
        Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
        Assert.Contains(Find<TextBlock>(view), text => text.Text == vm.ErrorMessage && text.Visibility == Visibility.Visible);
        vm.Deactivate();
        view.DataContext = null;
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

    private static void SaveRender(DashboardView view, string theme, string state, int dpi)
    {
        string output = Environment.GetEnvironmentVariable("PTJ_TEST_RESULTS_DIRECTORY") ?? AppContext.BaseDirectory;
        string folder = Directory.CreateDirectory(Path.Combine(output, "dashboard-renders")).FullName;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * dpi / 96),
            (int)Math.Ceiling(view.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(view);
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
