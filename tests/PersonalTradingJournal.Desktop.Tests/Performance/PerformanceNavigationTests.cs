using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Performance;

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
            }
            finally { window.Close(); }
        });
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
