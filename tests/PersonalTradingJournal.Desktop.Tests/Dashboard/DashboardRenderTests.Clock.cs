using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed partial class DashboardRenderTests
{
    private static void VerifyFirstLoadAndRefreshMotion()
    {
        var snapshot = DashboardMetricCalculator.Calculate([
            DashboardViewModelTests.Fact(10m), DashboardViewModelTests.Fact(20m) with { Currency = "EUR" }
        ]);
        var pending = new TaskCompletionSource<DashboardAnalyticsSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new FakeDashboardAnalyticsReader { Read = (_, _) => pending.Task };
        var vm = new DashboardViewModel(reader, TimeProvider.System, RecentTradesForReveal(reads: 4), new FakeTradingAccountReader());
        var view = new DashboardView { DataContext = vm };
        var host = (FrameworkElement)view.FindName("DashboardRevealHost");
        var content = (FrameworkElement)view.FindName("DashboardContent");
        var skeleton = (FrameworkElement)view.FindName("LoadingSkeleton");
        var cards = (ItemsControl)view.FindName("DashboardMetricCards");
        var charts = (Panel)view.FindName("DashboardCharts");
        var recentCard = (Border)view.FindName("RecentTradesCard");
        var recentRows = (ItemsControl)view.FindName("RecentTradeRows");
        recentRows.Language = XmlLanguage.GetLanguage("en-US");
        DashboardReveal.SetMotionEnabled(view, true);
        using var source = new HwndSource(new HwndSourceParameters("Dashboard loading")
        {
            WindowStyle = 0, Width = 1280, Height = ViewportHeight
        });
        source.RootVisual = view;
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        void CheckPending()
        {
            Assert.True(vm.IsLoading);
            Assert.Equal(Visibility.Visible, skeleton.Visibility);
            Assert.Equal(Visibility.Hidden, content.Visibility);
        }

        // Freeze the first two reveals at publication so dispatcher load cannot skip
        // the frame in which a second refresh interrupts the fading placeholder.
        void PauseAtPublication(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(vm.HasSnapshot) && vm.HasSnapshot && !vm.IsLoading)
            {
                DashboardReveal.GetClock(host)?.Controller?.Pause();
                DashboardReveal.GetClock(recentCard)?.Controller?.Pause();
            }
        }

        vm.PropertyChanged += PauseAtPublication;
        CheckPending();
        pending.SetResult(snapshot);
        Pump(vm.LoadTask);
        AnimationClock first = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(host));
        view.UpdateLayout();
        var tile = Assert.IsType<ContentPresenter>(cards.ItemContainerGenerator.ContainerFromIndex(0));
        var chart = Assert.IsType<Border>(charts.Children[0]);
        Assert.True(DashboardReveal.GetOrder(tile) < DashboardReveal.GetOrder(chart));
        first.Controller!.SeekAlignedToLastTick(DashboardReveal.Duration / 4, TimeSeekOrigin.BeginTime);
        Assert.True(tile.Opacity is > 0 and < 1);
        Assert.True(tile.RenderTransform.Value.OffsetY > 0);
        Assert.True(tile.Opacity > chart.Opacity);

        var recentNet = Assert.Single(Find<TextBlock>(recentRows),
            label => AutomationProperties.GetName(label) == "Net P&L -200.00 USD");
        var rows = recentRows.ItemsSource;
        var firstRecent = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(recentCard));
        firstRecent.Controller!.SeekAlignedToLastTick(DashboardReveal.Duration / 2, TimeSeekOrigin.BeginTime);
        Assert.InRange(recentCard.Opacity, .01, .99);
        Assert.Equal("-100.00 USD", recentNet.Text);
        firstRecent.Controller.SeekAlignedToLastTick(DashboardReveal.Duration, TimeSeekOrigin.BeginTime);
        firstRecent.Controller.Resume();
        Pump(WaitForRevealAsync(() => DashboardReveal.GetClock(recentCard) is null));

        vm.SelectedCurrency = vm.Currencies.Single(currency => currency != vm.SelectedCurrency);
        var currencyClock = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(host));
        Assert.NotSame(first, currencyClock);
        currencyClock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
        Assert.Equal(0d, chart.Opacity);
        Assert.Same(rows, recentRows.ItemsSource);
        Assert.Null(DashboardReveal.GetClock(recentCard));
        Assert.Equal(1d, recentCard.Opacity);
        Assert.Equal(0d, recentCard.RenderTransform.Value.OffsetY);
        Assert.Equal("-200.00 USD", recentNet.Text);

        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task refresh = vm.RefreshAsync();
        CheckPending();
        pending.SetResult(snapshot);
        Pump(refresh);
        Assert.Equal(Visibility.Visible, content.Visibility);
        var replay = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(host));
        Assert.NotSame(currencyClock, replay);
        var recentReplay = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(recentCard));
        Assert.NotSame(firstRecent, recentReplay);
        recentReplay.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
        Assert.Same(rows, recentRows.ItemsSource);
        Assert.Equal(0d, recentCard.Opacity);
        Assert.Equal("0.00 USD", recentNet.Text);
        replay.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
        Assert.Equal(0d, chart.Opacity);

        replay.Controller!.SeekAlignedToLastTick(DashboardReveal.Duration / 4, TimeSeekOrigin.BeginTime);
        Assert.Equal(Visibility.Visible, skeleton.Visibility);
        Assert.InRange(skeleton.Opacity, 0.01, 0.99);
        vm.PropertyChanged -= PauseAtPublication;
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        refresh = vm.RefreshAsync();
        CheckPending();
        Assert.Equal(1d, skeleton.Opacity);
        pending.SetResult(snapshot);
        Pump(refresh);
        Pump(WaitForRevealAsync(() => skeleton.Visibility == Visibility.Collapsed));
        Assert.Equal(Visibility.Visible, content.Visibility);
        Assert.Equal(Visibility.Collapsed, skeleton.Visibility);

        DashboardReveal.SetMotionEnabled(view, false);
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        refresh = vm.RefreshAsync();
        CheckPending();
        pending.SetResult(snapshot);
        Pump(refresh);
        view.UpdateLayout();
        Assert.Null(DashboardReveal.GetClock(host));
        Assert.Null(DashboardReveal.GetClock(recentCard));
        Assert.Equal(1d, recentCard.Opacity);
        Assert.Equal(0d, recentCard.RenderTransform.Value.OffsetY);
        Assert.Equal("-200.00 USD", recentNet.Text);
        Assert.Equal(Visibility.Visible, content.Visibility);
        Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
        var finalTile = Assert.IsType<ContentPresenter>(cards.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.Equal(1d, finalTile.Opacity);
        Assert.Equal(1d, chart.Opacity);
        Assert.Equal(0d, finalTile.RenderTransform.Value.OffsetY);
        Assert.Equal(0d, chart.RenderTransform.Value.OffsetY);
        source.RootVisual = null;
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static async Task WaitForRevealAsync(Func<bool> isComplete)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!isComplete())
            await Task.Delay(20, timeout.Token);
    }

    private static void VerifyLiveRevealClocks()
    {
        var result = new StackPanel();
        var metric = new TextBlock();
        result.Children.Add(metric);
        var page = new Grid();
        page.Children.Add(result);
        DashboardReveal.SetMotionEnabled(page, true);
        using var source = new HwndSource(new HwndSourceParameters("Dashboard animation")
        {
            WindowStyle = 0, Width = 120, Height = 80
        });
        source.RootVisual = page;
        page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Assert.True(result.IsLoaded);

        DashboardReveal.SetSource(result, new object());
        AnimationClock first = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(result));
        Assert.Equal(0d, DashboardReveal.GetProgress(metric));
        Assert.Equal(TimeSpan.FromMilliseconds(1200), first.Timeline.Duration.TimeSpan);
        var controller = first.Controller!;
        controller.SeekAlignedToLastTick(DashboardReveal.Duration / 4, TimeSeekOrigin.BeginTime);
        Assert.InRange(DashboardReveal.GetProgress(metric), .14, .15);
        controller.SeekAlignedToLastTick(DashboardReveal.Duration / 2, TimeSeekOrigin.BeginTime);
        Assert.Equal(.5, DashboardReveal.GetProgress(metric), 5);
        controller.SeekAlignedToLastTick(DashboardReveal.Duration * .75, TimeSeekOrigin.BeginTime);
        Assert.InRange(DashboardReveal.GetProgress(metric), .85, .86);

        DashboardReveal.SetSource(result, new object());
        AnimationClock replacement = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(result));
        Assert.NotSame(first, replacement);
        Assert.Equal(0d, DashboardReveal.GetProgress(metric));
        DashboardReveal.SetMotionEnabled(page, false);
        Assert.Null(DashboardReveal.GetClock(result));
        Assert.Equal(1d, DashboardReveal.GetProgress(metric));
        DashboardReveal.SetSource(result, new object());
        Assert.Null(DashboardReveal.GetClock(result));

        DashboardReveal.SetMotionEnabled(page, true);
        DashboardReveal.SetSource(result, new object());
        var last = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(result));
        last.Controller!.SeekAlignedToLastTick(DashboardReveal.Duration, TimeSeekOrigin.BeginTime);
        Assert.Equal(1d, DashboardReveal.GetProgress(metric));

        DashboardReveal.SetSource(result, new object());
        source.RootVisual = null;
        page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Assert.Null(DashboardReveal.GetClock(result));
        Assert.Equal(1d, DashboardReveal.GetProgress(metric));
    }
}
