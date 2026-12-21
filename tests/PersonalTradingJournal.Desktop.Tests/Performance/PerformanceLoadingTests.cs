using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Dashboard;
using PersonalTradingJournal.Desktop.Views.Performance;

namespace PersonalTradingJournal.Desktop.Tests.Performance;

public sealed class PerformanceLoadingTests
{
    [Fact]
    public async Task InitialReportAndRefreshCrossfadeWithoutBlockingFilters()
    {
        const string host = "PTJ_PERFORMANCE_LOADING_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(PerformanceLoadingTests), "performance-loading", host,
                TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }
        await CalendarStaTest.RunAsync(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app.Resources = CalendarViewLayoutTests.SharedThemeResources("Light");
            Verify(1280, attachAfterRead: false);
            app.Resources = CalendarViewLayoutTests.SharedThemeResources("Dark");
            Verify(440, attachAfterRead: true);
        });
    }

    private static void Verify(int width, bool attachAfterRead)
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Read = async (q, token) =>
        {
            await gate.Task.WaitAsync(token);
            return fixture.Sample(q);
        };
        var view = new PerformanceView { Width = width, Height = 940, DataContext = vm };
        DashboardReveal.SetMotionEnabled(view, true);
        var host = view.PerformanceRevealHost;
        var skeleton = view.LoadingSkeleton;
        using var source = new HwndSource(new HwndSourceParameters("Performance loading") { WindowStyle = 0 })
            { SizeToContent = SizeToContent.WidthAndHeight };
        var progress = DependencyPropertyDescriptor.FromProperty(DashboardReveal.ProgressProperty, typeof(Grid));
        void Freeze(object? sender, EventArgs e) => DashboardReveal.GetClock(host)?.Controller!.Pause();
        progress.AddValueChanged(host, Freeze);
        try
        {
            var initial = vm.ActivateAsync();
            if (attachAfterRead) Complete(initial);
            source.RootVisual = view;
            Idle();
            if (!attachAfterRead)
            {
                CheckPending();
                Complete(initial);
            }
            var clock = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(host));
            clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
            Assert.Equal(1d, skeleton.Opacity);
            var first = (ContentPresenter)view.Cards.ItemContainerGenerator.ContainerFromIndex(0);
            var last = (ContentPresenter)view.Cards.ItemContainerGenerator.ContainerFromIndex(3);
            Assert.Equal(0d, first.Opacity);
            Assert.False(view.CumulativeChart.IsHitTestVisible);
            Assert.Equal(KeyboardNavigationMode.None, KeyboardNavigation.GetTabNavigation(view.ReportContent));
            clock.Controller.SeekAlignedToLastTick(DashboardReveal.Duration / 3, TimeSeekOrigin.BeginTime);
            Assert.InRange(skeleton.Opacity, .01, .99);
            Assert.True(first.Opacity > last.Opacity && last.Opacity > 0);
            Assert.Equal(1d, view.AccountPicker.Opacity);
            Save("revealing");
            clock.Controller.SeekAlignedToLastTick(DashboardReveal.Duration * .8, TimeSeekOrigin.BeginTime);
            Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
            Assert.Equal(1d, first.Opacity);
            Assert.True(view.CumulativeChart.IsHitTestVisible);
            Assert.NotEqual(KeyboardNavigationMode.None, KeyboardNavigation.GetTabNavigation(view.ReportContent));
            Save("ready");
            view.PageScroll.ScrollToVerticalOffset(80);
            Idle();
            gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var refresh = vm.RefreshCommand.ExecuteAsync(null);
            Idle();
            CheckPending();
            Assert.Null(DashboardReveal.GetClock(host));
            Assert.Equal(80d, view.PageScroll.VerticalOffset);
            Complete(refresh);
            Assert.NotSame(clock, Assert.IsType<AnimationClock>(DashboardReveal.GetClock(host)));
            DashboardReveal.SetMotionEnabled(view, false);
            Assert.Null(DashboardReveal.GetClock(host));
            Assert.Equal(Visibility.Collapsed, skeleton.Visibility);

            var retained = vm.Applied;
            gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var cancelled = vm.RefreshAsync();
            Idle();
            CheckPending();
            vm.CancelCommand.Execute(null);
            Pump(cancelled);
            Assert.Same(retained, vm.Applied);
            Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
            Assert.True(view.ReportContent.IsVisible);
            Complete(vm.RefreshAsync());
            Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
            Assert.Null(DashboardReveal.GetClock(host));
            Assert.Equal(1d, DashboardReveal.GetProgress(host));
            Assert.True(view.CumulativeChart.IsHitTestVisible);

            fixture.Read = (q, _) => Task.FromResult(PerformanceCalculator.Calculate(q, []));
            Pump(vm.RefreshAsync());
            Idle();
            Assert.True(view.EmptyMessage.IsVisible);
            Assert.Equal(view.EmptyMessage.Text, AutomationProperties.GetName(view.EmptyMessage));
            Assert.Equal(0d, view.PageScroll.ScrollableHeight);
            gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Read = async (q, token) =>
            {
                await gate.Task.WaitAsync(token);
                return PerformanceCalculator.Calculate(q, []);
            };
            var emptyRefresh = vm.RefreshAsync();
            Idle();
            Assert.Equal(Visibility.Visible, skeleton.Visibility);
            Assert.Equal(0d, view.PageScroll.ScrollableHeight);
            Assert.Equal(view.ReportContent.ActualHeight, skeleton.ActualHeight, 1);
            Complete(emptyRefresh);
        }
        finally
        {
            progress.RemoveValueChanged(host, Freeze);
            source.RootVisual = null;
            Idle();
        }

        void CheckPending()
        {
            Assert.Equal(Visibility.Visible, skeleton.Visibility);
            Assert.True(skeleton.ActualHeight > 500 && skeleton.ActualWidth > 300);
            Assert.False(skeleton.IsHitTestVisible);
            Assert.Equal(Visibility.Hidden, view.ReportContent.Visibility);
            Assert.True(view.CancelButton.IsVisible && view.CancelButton.IsEnabled);
            Assert.True(view.CurrencyPicker.IsEnabled && view.CurrencyPicker.IsVisible);
            Assert.Equal(0d, view.PageScroll.ScrollableWidth);
            Save(vm.HasReport ? "refresh" : "loading");
        }

        void Complete(Task task)
        {
            gate.SetResult();
            Pump(task);
            Idle();
        }

        void Save(string stage)
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "performance-renders");
            Directory.CreateDirectory(folder);
            var bitmap = new RenderTargetBitmap(width, 940, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(folder, $"motion-{width}-{stage}.png"));
            encoder.Save(file);
        }
    }

    private static void Idle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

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
