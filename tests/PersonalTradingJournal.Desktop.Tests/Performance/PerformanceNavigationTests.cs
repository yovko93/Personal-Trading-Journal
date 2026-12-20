using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Performance;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Performance;

public sealed class PerformanceNavigationTests
{
    [Fact]
    public async Task ReturnWaitsForPeriodActionsAndComparisonScrollsFromKeyboard()
    {
        const string host = "PTJ_PERFORMANCE_NAVIGATION_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(PerformanceNavigationTests), "performance-navigation", host,
                TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }

        await CalendarStaTest.RunAsync(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = CalendarViewLayoutTests.SharedThemeResources("Light");
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var fixture = new PerformanceFixture();
            using var vm = fixture.Create();
            vm.OpenTradesAsync = _ => Task.CompletedTask;
            Pump(vm.ActivateAsync());
            var window = new Window { Width = 440, Height = 700, ShowActivated = false, ShowInTaskbar = false };
            try
            {
                window.Show();
                foreach (var (previous, newInput) in new[] { (false, false), (true, false), (true, true) })
                {
                    Pump(vm.ViewTradesCommand.ExecuteAsync(previous ? vm.Applied!.Previous : vm.Applied!.Current));
                    vm.Deactivate();
                    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    fixture.Read = async (q, token) =>
                    {
                        await release.Task.WaitAsync(token);
                        return fixture.Sample(q);
                    };
                    var refresh = vm.ActivateAsync();
                    var view = new PerformanceView { DataContext = vm };
                    window.Content = view;
                    Idle();
                    var target = (Button)view.FindName(previous ? "PreviousButton" : "CurrentButton");
                    Assert.False(target.IsEnabled);
                    var scroll = (ScrollViewer)view.FindName("ComparisonScroll");
                    if (newInput)
                    {
                        Assert.True(scroll.Focusable && KeyboardNavigation.GetIsTabStop(scroll));
                        FocusManager.SetFocusedElement(view, scroll);
                        var source = PresentationSource.FromVisual(scroll)!;
                        scroll.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right)
                            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                        Assert.True(scroll.ScrollableWidth > 0);
                        while (scroll.HorizontalOffset < scroll.ScrollableWidth)
                        {
                            double before = scroll.HorizontalOffset;
                            var right = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right)
                                { RoutedEvent = Keyboard.KeyDownEvent };
                            scroll.RaiseEvent(right);
                            window.UpdateLayout();
                            Idle();
                            Assert.True(right.Handled && scroll.HorizontalOffset > before);
                        }
                    }
                    release.SetResult();
                    Pump(refresh);
                    Idle();
                    Assert.True(target.IsEnabled);
                    Assert.Same(newInput ? (IInputElement)scroll : target, FocusManager.GetFocusedElement(view));
                    window.Content = null;
                    Idle();
                }
                VerifyChartAndEpisodeFocus(window);
                VerifyPointerSelection(window);
            }
            finally { window.Close(); }
        });
    }

    private static void VerifyChartAndEpisodeFocus(Window window)
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        vm.OpenTradesAsync = _ => Task.CompletedTask;
        Pump(vm.ActivateAsync());
        foreach (string name in new[] { "CumulativeChart", "DrawdownChart", "EpisodePicker", "RetryButton" })
        {
            Pump(vm.ViewTradesCommand.ExecuteAsync(name switch
            {
                "EpisodePicker" => vm.SelectedEpisode,
                "DrawdownChart" => vm.Applied!.Drawdown.Current[1].Target,
                _ => vm.Applied!.Curve.Previous[0].Target
            }));
            vm.Deactivate();
            vm.OnDataCommitted();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Read = async (q, token) =>
            {
                await release.Task.WaitAsync(token);
                if (name == "RetryButton") throw new IOException("Synthetic read failure");
                return fixture.Sample(q);
            };
            var refresh = vm.ActivateAsync();
            var view = new PerformanceView { DataContext = vm };
            window.Content = view;
            Idle();
            var target = (FrameworkElement)view.FindName(name);
            Assert.NotSame(target, FocusManager.GetFocusedElement(view));
            release.SetResult();
            Pump(refresh);
            Idle();
            Assert.Same(target, FocusManager.GetFocusedElement(view));
            if (name == "RetryButton")
            {
                var retry = (Button)target;
                Assert.True(retry.IsVisible);
                Assert.False(((Button)view.FindName("CurrentButton")).IsEnabled);
                fixture.Read = null;
                retry.Command.Execute(null);
                Pump(vm.LoadTask);
                Idle();
                Assert.False(retry.IsVisible);
                Assert.True(((Button)view.FindName("CurrentButton")).IsEnabled);
            }
            window.Content = null;
            Idle();
        }
    }

    private static void VerifyPointerSelection(Window window)
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        var opened = new List<PerformanceTradeContext>();
        vm.OpenTradesAsync = context => { opened.Add(context); return Task.CompletedTask; };
        TradeAnalyticsFact Close(DateTimeOffset t, decimal amount) =>
            new(Guid.NewGuid(), TradeStatus.Closed, t, t, "USD", null, amount, 0, amount);
        fixture.Read = (q, _) =>
        {
            var now = q.Current.ClosedFromUtc!.Value.AddHours(10);
            var prior = q.Previous!.ClosedFromUtc!.Value.AddHours(10);
            return Task.FromResult(PerformanceCalculator.Calculate(q, [
                Close(now, 50), Close(now.AddDays(1), -40), Close(now.AddDays(2), 50), Close(now.AddDays(3), -5),
                Close(prior, 50), Close(prior.AddDays(1), -20), Close(prior.AddDays(2), -10)]));
        };
        Pump(vm.ActivateAsync());
        var view = new PerformanceView { DataContext = vm };
        window.Content = view;
        var curve = (PerformanceChart)view.FindName("CumulativeChart");
        Idle();
        curve.BringIntoView();
        Idle();
        var plot = curve.Plot!;
        Assert.False(curve.OpenAt(curve.Position(-1, 0))); // virtual origin
        Assert.False(curve.OpenAt(curve.Position(0, 0))); // blank space
        var crossing = curve.Position(1, 10);
        crossing += (curve.Position(2, 60) - crossing) / 3;
        Assert.False(curve.OpenAt(crossing)); // crossing between two observations
        Assert.True(curve.OpenAt(curve.Position(0, 50)));
        Idle();
        var menu = Assert.IsType<ContextMenu>(curve.PeriodChoices);
        Assert.Empty(opened);
        Assert.Equal(2, menu.Items.Count);
        var current = (MenuItem)menu.Items[0];
        var previous = (MenuItem)menu.Items[1];
        Assert.Equal(plot.Current[0].Target.Label, current.Header);
        Assert.Equal(plot.Previous[0].Target.Label, previous.Header);
        Assert.Same(plot.Current[0].Target, current.CommandParameter);
        previous.Command.Execute(previous.CommandParameter);
        Assert.Same(plot.Previous[0].Target.Cohort, Assert.Single(opened).Cohort);
        menu.IsOpen = false;
        Idle();
        Assert.True(curve.SelectByKey(Key.Up));
        Assert.True(curve.SelectByKey(Key.Enter));
        Assert.Same(plot.Current[0].Target.Cohort, opened.Last().Cohort);
        Assert.True(curve.SelectByKey(Key.Down));
        Assert.True(curve.SelectByKey(Key.Enter));
        Assert.Same(plot.Previous[0].Target.Cohort, opened.Last().Cohort);
        Assert.True(curve.OpenAt(curve.Position(3, 55) + new Vector(3, 1)));
        Assert.Same(plot.Current[3].Target.Cohort, opened.Last().Cohort);

        fixture.Read = (q, _) =>
        {
            var now = q.Current.ClosedFromUtc!.Value.AddHours(10);
            return Task.FromResult(PerformanceCalculator.Calculate(q, Enumerable.Range(0, 2000)
                .Select(i => Close(now.AddSeconds(i), i switch { 1000 => -50, 1001 => 50, _ => 0 }))));
        };
        Pump(vm.RefreshAsync());
        var drawdown = (PerformanceChart)view.FindName("DrawdownChart");
        drawdown.BringIntoView();
        Idle();
        Assert.True(drawdown.OpenAt(drawdown.Position(1000, -50) + new Vector(2, -1)));
        Assert.Same(drawdown.Plot!.Current[1000].Target.Cohort, opened.Last().Cohort);
        window.Content = null;
        Idle();
    }

    private static void Idle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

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
