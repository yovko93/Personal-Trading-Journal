using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Desktop.Interactions;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Performance;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Performance;

public sealed class PerformanceNavigationTests
{
    [Fact]
    public async Task ReturnWaitsForPeriodActionsAndRespectsNewInputInCompactLayout()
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
                    ShowReturningView(window, view);
                    var target = (Button)view.FindName(previous ? "PreviousButton" : "CurrentButton");
                    Assert.False(target.IsEnabled);
                    var currency = (TextBox)view.FindName("CurrencyPicker");
                    if (newInput)
                    {
                        FocusManager.SetFocusedElement(view, currency);
                        var source = PresentationSource.FromVisual(currency)!;
                        currency.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right)
                            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                        Assert.Equal(0, ((ScrollViewer)view.FindName("PageScroll")).ScrollableWidth);
                    }
                    CompleteReturn(view, release, refresh, newInput ? currency : target, newInput);
                    Assert.True(target.IsEnabled);
                    window.Content = null;
                    Idle();
                }
                VerifyChartAndEpisodeFocus(window);
                VerifyPointerSelection(window);
                VerifyCurrencyToggle(window);
                VerifyPeriodPicker(window);
                VerifyOverviewStates(window);
            }
            finally { window.Close(); }
        });
    }

    private static void VerifyPeriodPicker(Window window)
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        var view = new PerformanceView { DataContext = vm };
        window.Content = view;
        Pump(vm.ActivateAsync());
        Idle();
        static void Click(Button button)
        {
            Assert.IsAssignableFrom<IInvokeProvider>(new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
            Idle();
        }
        Click(view.DateRangeControl);
        Assert.True(view.RangePanel.IsVisible);
        view.FromDate.SetCurrentValue(TextBox.TextProperty, "2026-02-31");
        Assert.NotEmpty(vm.Validation);
        view.FromDate.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(view)!, 0, Key.Escape)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Idle();
        Assert.False(view.RangePanel.IsVisible);
        Assert.False(vm.HasUnappliedChanges);
        Assert.Single(fixture.Calls);
        Click(view.DateRangeControl);
        Click(view.PickLastWeek);
        Pump(vm.LoadTask);
        Idle();
        Assert.False(view.RangePanel.IsVisible);
        Assert.Equal(PerformancePreset.Week, vm.Applied!.Report.Query.Preset);
        Click(view.DateRangeControl);
        view.StartCalendar.SetCurrentValue(Calendar.SelectedDateProperty, new DateTime(2026, 11, 28));
        view.EndCalendar.SetCurrentValue(Calendar.SelectedDateProperty, new DateTime(2026, 12, 4));
        Assert.Equal("2026-11-28", view.FromDate.Text);
        Assert.Equal("2026-12-04", view.ToDate.Text);
        Click(view.ApplyRangeButton);
        Pump(vm.LoadTask);
        Idle();
        Assert.False(view.RangePanel.IsVisible);
        Assert.Equal(new DateOnly(2026, 11, 28), vm.Applied.Report.Query.Current.ClosedFromNewYork);
        Assert.Equal(new DateOnly(2026, 12, 4), vm.Applied.Report.Query.Current.ClosedThroughNewYork);
        Assert.Equal(3, fixture.Calls.Count);
        window.Content = null;
    }

    private static void VerifyCurrencyToggle(Window window)
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        var view = new PerformanceView { DataContext = vm };
        window.Content = view;
        Pump(vm.ActivateAsync());
        var button = (Button)view.FindName("CurrencyOptions");
        var field = (TextBox)view.FindName("CurrencyPicker");
        button.BringIntoView();
        Idle();
        field.SetCurrentValue(TextBox.TextProperty, "EUR");
        Assert.Equal("EUR", vm.Currency);
        var chevron = Assert.IsType<System.Windows.Shapes.Path>(button.Content);
        Assert.True(chevron.RenderTransform.Value.IsIdentity);
        var toggle = Assert.IsAssignableFrom<IInvokeProvider>(new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke));
        toggle.Invoke();
        Idle();
        var menu = Assert.IsType<ContextMenu>(button.ContextMenu);
        Assert.True(EntityActionMenu.GetOpensContextMenu(button));
        Assert.True(menu.IsOpen);
        Assert.Equal(90, Assert.IsType<RotateTransform>(chevron.RenderTransform).Angle);
        toggle.Invoke();
        Idle();
        Assert.False(menu.IsOpen);
        Assert.True(chevron.RenderTransform.Value.IsIdentity);
        Assert.Equal("EUR", vm.Currency);
        toggle.Invoke();
        Idle();
        Assert.True(menu.IsOpen);
        var usd = Assert.IsType<MenuItem>(menu.ItemContainerGenerator.ContainerFromItem("USD"));
        Assert.IsAssignableFrom<IInvokeProvider>(new MenuItemAutomationPeer(usd).GetPattern(PatternInterface.Invoke)).Invoke();
        Idle();
        Assert.False(menu.IsOpen);
        Assert.True(chevron.RenderTransform.Value.IsIdentity);
        Assert.Equal("USD", field.Text);
        Assert.Single(fixture.Calls);
        field.SetCurrentValue(TextBox.TextProperty, "EUR");
        vm.Compare = false;
        Pump(vm.ApplyAsync());
        Idle();
        var clear = (Button)view.FindName("ClearFiltersButton");
        var actions = (WrapPanel)clear.Parent;
        var apply = (Button)actions.Children[actions.Children.IndexOf(clear) - 1];
        Assert.Same(vm.ApplyCommand, apply.Command);
        Assert.Equal(apply.TranslatePoint(default, view).Y, clear.TranslatePoint(default, view).Y);
        var peer = new ButtonAutomationPeer(clear);
        Assert.Equal("Clear Filters", peer.GetName());
        Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
        Idle();
        Pump(vm.LoadTask);
        Idle();
        Assert.Equal("USD", field.Text);
        Assert.True(vm.Applied!.Comparing);
        Assert.False(vm.HasUnappliedChanges);
        toggle.Invoke();
        Idle();
        Assert.True(menu.IsOpen);
        using var replacement = fixture.Create();
        view.DataContext = replacement;
        Idle();
        Assert.False(menu.IsOpen);
        toggle.Invoke();
        Idle();
        Assert.True(menu.IsOpen);
        window.Content = null;
        Idle();
        Assert.False(menu.IsOpen);
    }

    private static void VerifyOverviewStates(Window window)
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        vm.OpenBreakdownAsync = _ => Task.CompletedTask;
        var view = new PerformanceView { DataContext = vm };
        window.Content = view;
        Pump(vm.ActivateAsync());
        Idle();
        FrameworkElement Element(string name) => (FrameworkElement)view.FindName(name);
        static IEnumerable<TextBlock> VisibleText(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is TextBlock { IsVisible: true } text) yield return text;
                else foreach (var nested in VisibleText(child)) yield return nested;
            }
        }
        var rows = Element("ComparisonRows");
        Assert.False(Element("ChangeExplanation").IsVisible);
        Assert.True(Element("CurrentSetup").IsEnabled && Element("PreviousSetup").IsEnabled);
        Assert.Contains("Previous", ((TextBlock)Element("AverageR")).Text);
        Assert.False(Element("ComparisonHeader").IsVisible);
        Assert.Equal(7, VisibleText(rows).Count(t => t.Text == "Previous"));
        Assert.Equal(7, VisibleText(rows).Count(t => t.Text == "Change"));
        vm.Compare = false;
        Idle();
        Assert.True(Element("DraftPreview").IsVisible);
        Assert.True(Element("PreviousLegend").IsVisible);
        Assert.True(Element("PreviousButton").IsVisible);
        Pump(vm.ApplyAsync());
        Idle();
        Assert.False(Element("DraftPreview").IsVisible);
        Assert.True(Element("ComparisonHeader").IsVisible);
        Assert.DoesNotContain("Previous", ((TextBlock)Element("AverageR")).Text);
        foreach (var name in new[] { "PreviousHeader", "ChangeHeader", "PreviousButton", "PreviousLegend", "PreviousSetup" })
            Assert.False(Element(name).IsVisible);
        Assert.Equal(14, VisibleText(rows).Count());
        Assert.Equal("Period metrics", vm.Applied!.TableTitle);
        vm.Currency = "XTEST";
        Idle();
        ((Button)Element("ResetDraftButton")).Command.Execute(null);
        Assert.Equal("USD", vm.Currency);

        var t = vm.Applied.Report.Query.Current.ClosedFromUtc!.Value.AddHours(9);
        TradeAnalyticsFact Close(int hours, decimal value) =>
            new(Guid.NewGuid(), TradeStatus.Closed, t.AddHours(hours), t.AddHours(hours), "USD", null, value, 0, value);
        var facts = new[] { Close(0, 10), Close(1, -2), Close(2, 2), Close(3, -8) };
        fixture.Read = (q, token) => Task.FromResult(PerformanceCalculator.Calculate(q, facts, token));
        Pump(vm.RefreshAsync());
        Idle();
        var dd = (PerformanceChart)Element("DrawdownChart");
        var deepest = (Button)Element("DeepestButton");
        Assert.True(deepest.IsVisible && deepest.IsEnabled);
        deepest.Command.Execute(deepest.CommandParameter);
        Idle();
        Assert.Same(vm.Applied!.Deepest, dd.SelectedEpisode);
        Assert.Same(vm.Applied.Ongoing, ((ComboBox)Element("EpisodePicker")).SelectedItem);
        PerformanceTradeContext? opened = null;
        vm.OpenTradesAsync = context => { opened = context; return Task.CompletedTask; };
        var open = (Button)Element("EpisodeTrades");
        open.Command.Execute(open.CommandParameter);
        Assert.Equal(facts[3].TradeId, Assert.Single(opened!.Cohort.TradeIds));

        fixture.Read = (q, token) => Task.FromResult(PerformanceCalculator.Calculate(q, [], token));
        Pump(vm.RefreshAsync());
        Idle();
        Assert.True(Element("EmptyMessage").IsVisible);
        Assert.False(Element("ReportDetails").IsVisible);
        vm.Compare = true;
        fixture.Read = (q, token) =>
        {
            var prior = q.Previous!.ClosedFromUtc!.Value.AddHours(9);
            return Task.FromResult(PerformanceCalculator.Calculate(q,
                [new(Guid.NewGuid(), TradeStatus.Closed, prior, prior, q.Currency, null, 2, 0, 2)], token));
        };
        Pump(vm.ApplyAsync());
        Idle();
        Assert.True(Element("PreviousLegend").IsVisible);
        Assert.True(Element("PreviousButton").IsVisible);
        Assert.True(Element("PreviousSetup").IsVisible);
        Assert.False(Element("CurrentSetup").IsVisible);
        Assert.False(Element("CurrentLegend").IsVisible);
        Assert.False(Element("CurrentButton").IsVisible);
        Assert.False(Element("Cards").IsVisible);
        Assert.False(dd.IsVisible);
        fixture.Read = (q, token) =>
        {
            var prior = q.Previous!.ClosedFromUtc!.Value.AddHours(9);
            return Task.FromResult(PerformanceCalculator.Calculate(q, [.. facts,
                new(Guid.NewGuid(), TradeStatus.Closed, prior, prior, q.Currency, null, 2, 0, 2)], token));
        };
        Pump(vm.RefreshAsync());
        Idle();
        Assert.True(Element("ChangeExplanation").IsVisible);
        Assert.Equal(0, ((ScrollViewer)Element("PageScroll")).ScrollableWidth);
        window.Content = null;
        Idle();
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
            ShowReturningView(window, view);
            var target = (FrameworkElement)view.FindName(name);
            Assert.NotSame(target, FocusManager.GetFocusedElement(view));
            CompleteReturn(view, release, refresh, target);
            var episodes = (ComboBox)view.FindName("EpisodePicker");
            Assert.NotNull(vm.SelectedEpisode);
            Assert.Same(vm.SelectedEpisode, episodes.SelectedItem);
            Assert.Equal(vm.SelectedEpisode.Label, episodes.SelectionBoxItem.ToString());
            Assert.Equal(vm.SelectedEpisode.Label, episodes.Text);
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
        // A modifier during a passive preview must not commit a new keyboard selection.
        Assert.True(curve.SelectByKey(Key.End));
        curve.PreviewAt(curve.Position(1, 30));
        Assert.StartsWith(plot.Previous[1].Target.Label, AutomationProperties.GetItemStatus(curve));
        Assert.False(curve.SelectByKey(Key.LeftShift));
        curve.PreviewAt(new Point(-1, -1));
        Assert.StartsWith(plot.Current[3].Target.Label, AutomationProperties.GetItemStatus(curve));
        Assert.True(curve.SelectByKey(Key.Home));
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
        var oldPoint = drawdown.Plot.Current[1000].Target;
        fixture.Read = (q, token) =>
        {
            var start = q.Current.ClosedFromUtc!.Value.AddHours(9);
            return Task.FromResult(PerformanceCalculator.Calculate(q, Enumerable.Range(0, 2000)
                .Select(i => Close(start.AddSeconds(i), i % 2 == 0 ? -1 : 1)), token));
        };
        Pump(vm.RefreshAsync());
        Assert.False(vm.ViewTradesCommand.CanExecute(oldPoint));
        var picker = (ComboBox)view.FindName("EpisodePicker");
        picker.BringIntoView();
        Idle();
        var chevron = (System.Windows.Shapes.Path)picker.Template.FindName("Chevron", picker);
        Assert.True(chevron.RenderTransform.Value.IsIdentity);
        picker.IsDropDownOpen = true;
        Idle();
        Assert.Equal(90, Assert.IsType<RotateTransform>(chevron.RenderTransform).Angle);
        Assert.Equal(1000, picker.Items.Count);
        Assert.NotNull(picker.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.Null(picker.ItemContainerGenerator.ContainerFromIndex(999));
        picker.SelectedIndex = 999;
        picker.IsDropDownOpen = false;
        Idle();
        Assert.True(chevron.RenderTransform.Value.IsIdentity);
        Assert.Same(vm.Applied!.Episodes[^1], vm.SelectedEpisode);
        Assert.Contains("#1000", vm.SelectedEpisode!.Label);
        window.Content = null;
        Idle();
    }

    private static void ShowReturningView(Window window, PerformanceView view)
    {
        // The view registers the return request in Loaded while the report is still busy.
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnLoaded(object sender, RoutedEventArgs args) => loaded.TrySetResult();
        view.Loaded += OnLoaded;
        try
        {
            window.Content = view;
            Pump(loaded.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally { view.Loaded -= OnLoaded; }
        Idle();
        Assert.False(((FrameworkElement)view.FindName("PeriodActions")).IsEnabled);
    }

    private static void CompleteReturn(PerformanceView view, TaskCompletionSource release, Task refresh,
        FrameworkElement expected, bool newInput = false)
    {
        // Idle can precede WPF's deferred focus transfer. Observe the first logical focus
        // change, even if it is the wrong one. New input must keep its existing focus.
        var firstFocus = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        RoutedEventHandler onFocus = (_, args) => firstFocus.TrySetResult(args.OriginalSource);
        view.AddHandler(FocusManager.GotFocusEvent, onFocus, handledEventsToo: true);
        try
        {
            release.SetResult();
            Pump(refresh);
            if (!newInput)
            {
                using var phase = CalendarStaTest.Phase($"Waiting for logical focus on {expected.Name}");
                Pump(firstFocus.Task.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Same(expected, firstFocus.Task.GetAwaiter().GetResult());
            }
            Idle();
            if (newInput) Assert.False(firstFocus.Task.IsCompleted, "Refresh moved focus after newer input.");
            Assert.Same(expected, FocusManager.GetFocusedElement(view));
        }
        finally { view.RemoveHandler(FocusManager.GotFocusEvent, onFocus); }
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
