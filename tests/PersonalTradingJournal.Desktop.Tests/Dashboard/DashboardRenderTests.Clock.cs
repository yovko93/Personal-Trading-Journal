using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed partial class DashboardRenderTests
{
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
