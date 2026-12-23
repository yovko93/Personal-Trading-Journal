using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Desktop.Views.Breakdown;

namespace PersonalTradingJournal.Desktop.Tests.Breakdown;

public sealed class BreakdownViewTests
{
    private const string HostVariable = "PTJ_BREAKDOWN_FILTER_HOST";
    [Fact]
    public async Task CompiledFiltersWrapBindAndPublishOnDispatcherInBothThemes()
    {
        if (Environment.GetEnvironmentVariable(HostVariable) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(BreakdownViewTests), "breakdown-filters", HostVariable,
                TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }
        await CalendarStaTest.RunAsync(() =>
        {
            using var f = new BreakdownFixture();
            var app = System.Windows.Application.Current ?? new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = CalendarViewLayoutTests.SharedThemeResources("Light");
            var view = new BreakdownView { DataContext = f.Vm };
            int owner = Environment.CurrentManagedThreadId;
            f.Vm.PropertyChanged += (_, _) => Assert.Equal(owner, Environment.CurrentManagedThreadId);
            var prior = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            try
            {
                Pump(f.Vm.ActivateAsync());
                Assert.NotEqual(owner, Assert.Single(f.Reader.Calls).Thread);
                foreach (string theme in new[] { "Light", "Dark" })
                foreach (var (width, dpi) in new[] { (980, 96), (700, 240) })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    view.Resources.MergedDictionaries.Clear();
                    view.Resources.MergedDictionaries.Add(CalendarViewLayoutTests.SharedThemeResources(theme));
                    VisualTreeHelper.SetRootDpi(view, new(dpi / 96d, dpi / 96d));
                    f.Vm.Period = DashboardPeriod.Custom;
                    Layout();
                    var fromPicker = (DatePicker)view.FindName("FromDate");
                    var throughPicker = (DatePicker)view.FindName("ThroughDate");
                    var from = (TextBox)fromPicker.Template.FindName("DraftDateText", fromPicker);
                    var through = (TextBox)throughPicker.Template.FindName("DraftDateText", throughPicker);
                    from.Text = "2026-03-08"; through.Text = "2026-03-08";
                    from.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                    through.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                    Assert.Equal("2026-03-08", f.Vm.StartDateText);
                    var account = (ComboBox)view.FindName("AccountFilter");
                    var instrument = (ComboBox)view.FindName("InstrumentFilter");
                    account.SelectedItem = f.Vm.Accounts.Single(a => a.Id == BreakdownFixture.AccountId);
                    instrument.SelectedItem = f.Vm.Instruments.Single(i => i.Id == BreakdownFixture.InstrumentId);
                    ((ListBox)view.FindName("GroupingFilter")).SelectedValue = BreakdownGrouping.Account;
                    ((ComboBox)view.FindName("ModeFilter")).SelectedValue = BreakdownCalculationMode.Gross;
                    var apply = Descendants<Button>(view).Single(b => Equals(b.Content, "Apply"));
                    Assert.Same(f.Vm.ApplyCommand, apply.Command);
                    Pump(f.Vm.ApplyCommand.ExecuteAsync(null)); Layout();
                    Assert.False(f.Vm.HasUnappliedChanges);
                    Assert.Equal(BreakdownFixture.AccountId, f.Vm.Result!.Query.TradeFilter.TradingAccountId);
                    Assert.Equal(BreakdownFixture.InstrumentId, f.Vm.Result.Query.TradeFilter.InstrumentId);
                    Assert.Equal(BreakdownGrouping.Account, f.Vm.Result.Query.Grouping);
                    Assert.Equal(BreakdownCalculationMode.Gross, f.Vm.Result.Query.Mode);
                    Assert.Equal(f.Vm.SelectedAccount, account.SelectedItem);
                    Assert.Equal(f.Vm.SelectedInstrument, instrument.SelectedItem);
                    Assert.Equal(f.Vm.SelectedAccount.Name, AutomationProperties.GetHelpText(account));
                    Assert.Equal(f.Vm.SelectedInstrument.Name, instrument.ToolTip);
                    Assert.Equal(f.Vm.AppliedContext, ((TextBlock)view.FindName("AppliedScope")).ToolTip);
                    foreach (var control in Descendants<Control>(view).Where(c => c is ComboBox or TextBox || c is Button b && b.Command is not null))
                    {
                        if (!control.IsVisible) continue;
                        Assert.True(control.Focusable);
                        Assert.InRange(control.TranslatePoint(new(0, 0), view).X, -1, width);
                        Assert.InRange(control.TranslatePoint(new(control.ActualWidth, 0), view).X, 0, width + 1);
                    }
                    Assert.Equal(f.Vm.Currency, ((TextBox)view.FindName("CurrencyFilter")).Text);
                    foreach (var control in new Control[] { from, through, (ComboBox)view.FindName("AccountFilter"), (TextBox)view.FindName("CurrencyFilter") })
                    {
                        Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)));
                        Assert.Equal(((SolidColorBrush)view.FindResource("PtjTextPrimaryBrush")).Color, ((SolidColorBrush)control.Foreground).Color);
                    }
                    Assert.Equal(((SolidColorBrush)view.FindResource("PtjBackgroundBrush")).Color, ((SolidColorBrush)view.Background).Color);
                    Assert.Equal(Visibility.Collapsed, Descendants<Button>(view).Single(b => Equals(b.Content, "Cancel loading")).Visibility);
                    var scroll = (ScrollViewer)view.Content;
                    Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
                    SaveRender(view, theme, width, dpi);
                    scroll.ScrollToEnd(); Layout();
                    Assert.InRange(scroll.VerticalOffset - scroll.ScrollableHeight, -1, 1);
                    SaveRender(view, theme + "-bottom", width, dpi);
                    scroll.ScrollToTop(); Layout();
                    // Calendar selection and text editing address the same draft, without a read.
                    int calendarReads = f.Reader.Calls.Count;
                    fromPicker.SelectedDate = new DateTime(2026, 11, 1); throughPicker.SelectedDate = new DateTime(2026, 11, 1);
                    Assert.Equal("2026-11-01", from.Text); Assert.Equal("2026-11-01", f.Vm.StartDateText);
                    Assert.Equal(calendarReads, f.Reader.Calls.Count);
                    from.Text = "2026-";
                    from.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                    Assert.Equal("2026-", from.Text); Assert.Equal("2026-", f.Vm.StartDateText);
                    from.Text = "invalid"; from.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                    int count = f.Reader.Calls.Count; Pump(f.Vm.ApplyCommand.ExecuteAsync(null)); Layout();
                    Assert.Equal(count, f.Reader.Calls.Count); Assert.NotNull(f.Vm.DateValidation);
                    Assert.Contains(Descendants<TextBlock>(view), t => t.Text == f.Vm.DateValidation);
                    SaveRender(view, theme + "-invalid", width, dpi);
                    foreach (var period in new[] { DashboardPeriod.Week, DashboardPeriod.Month })
                    {
                        f.Vm.Period = period; Layout();
                        var previous = Descendants<Button>(view).Single(b => ReferenceEquals(b.Command, f.Vm.PreviousPeriodCommand));
                        Assert.Equal(f.Vm.PreviousPeriodLabel, AutomationProperties.GetName(previous));
                        previous.Command.Execute(null); Layout();
                        Assert.Null(f.Vm.DateValidation); Assert.Equal(count, f.Reader.Calls.Count);
                        SaveRender(view, theme + "-" + period, width, dpi);
                    }

                    void Layout() { view.Measure(new(width, 570)); view.Arrange(new(0, 0, width, 570)); view.UpdateLayout(); }
                }
                f.Vm.StartDateText = "2026-03-08";
                f.Reader.Hold = true; f.Reader.Drain();
                Task loading = f.Vm.ApplyAsync();
                var next = f.Reader.Next(); Pump(next);
                view.UpdateLayout();
                var cancel = Descendants<Button>(view).Single(b => Equals(b.Content, "Cancel loading"));
                Assert.Equal(Visibility.Visible, cancel.Visibility); Assert.True(cancel.IsEnabled);
                cancel.Command.Execute(null);
                next.Result.Completion.SetResult(BreakdownFixture.Snapshot(next.Result.Query)); Pump(loading);
                Assert.True(next.Result.Token.IsCancellationRequested); Assert.False(f.Vm.IsLoading);
                VerifyResetWithDeletedReferences(view);
                VerifyScopedPickers(view, cancel: true);
                VerifyScopedPickers(view, cancel: false);
                VerifyLoadingSkeleton();
                VerifyEnterOnReturnFromTrades();
            }
            finally { view.DataContext = null; SynchronizationContext.SetSynchronizationContext(prior); }
        });
    }

    private static void VerifyScopedPickers(BreakdownView view, bool cancel)
    {
        using var f = new BreakdownFixture();
        var catalog = new TaskCompletionSource<IReadOnlyList<AccountListItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Accounts.Load = () => catalog.Task;
        var scope = new BreakdownQuery("EUR", BreakdownFixture.AccountId, BreakdownFixture.InstrumentId,
            grouping: BreakdownGrouping.TradingSetup);
        view.DataContext = cancel ? f.Vm : null;
        var loading = f.Vm.ActivateAsync(scope);
        if (cancel)
        {
            f.Vm.CancelCommand.Execute(null);
            catalog.SetResult(f.Accounts.Rows);
        }
        else catalog.SetException(new IOException());
        Pump(loading);
        view.DataContext = f.Vm;
        view.UpdateLayout();
        var account = (ComboBox)view.FindName("AccountFilter");
        var instrument = (ComboBox)view.FindName("InstrumentFilter");
        Assert.Same(f.Vm.SelectedAccount, account.SelectedItem);
        Assert.Same(f.Vm.SelectedInstrument, instrument.SelectedItem);
        Assert.Contains(BreakdownFixture.AccountId.ToString(), account.Text);
        Assert.Contains(BreakdownFixture.InstrumentId.ToString(), instrument.Text);
        Assert.True(f.Vm.CanRetry);
        Assert.Empty(f.Reader.Calls);

        account.SetCurrentValue(ComboBox.SelectedIndexProperty, 0);
        instrument.SetCurrentValue(ComboBox.SelectedIndexProperty, 0);
        Assert.Null(f.Vm.SelectedAccount.Id);
        Assert.Null(f.Vm.SelectedInstrument.Id);
        f.Accounts.Load = null;
        if (!cancel)
        {
            Pump(f.Vm.RetryAsync());
            Assert.Equal(scope, Assert.Single(f.Reader.Calls).Query);
            Assert.True(f.Vm.HasUnappliedChanges);
        }
        Pump(f.Vm.ApplyAsync());
        var applied = f.Reader.Calls.Last().Query.TradeFilter;
        Assert.Null(applied.TradingAccountId);
        Assert.Null(applied.InstrumentId);
    }

    private static void VerifyLoadingSkeleton()
    {
        using var f = new BreakdownFixture();
        f.Reader.Hold = true;
        var load = f.Vm.ActivateAsync();
        var request = f.Reader.Next();
        Pump(request);
        foreach (var (theme, width, dpi) in new[] { ("Light", 1080, 96), ("Dark", 700, 240) })
        {
            var preview = new BreakdownView { DataContext = f.Vm };
            preview.Resources.MergedDictionaries.Add(CalendarViewLayoutTests.SharedThemeResources(theme));
            VisualTreeHelper.SetRootDpi(preview, new(dpi / 96d, dpi / 96d));
            preview.Measure(new(width, 570));
            preview.Arrange(new(0, 0, width, 570));
            preview.UpdateLayout();
            var placeholder = (BreakdownSkeleton)preview.FindName("LoadingSkeleton");
            Assert.Equal(Visibility.Visible, placeholder.Visibility);
            Assert.True(placeholder.ActualHeight > 500);
            Assert.False(placeholder.Focusable);
            Assert.False(placeholder.IsHitTestVisible);
            Assert.InRange(((ScrollViewer)preview.Content).ExtentWidth, 0, width);
            SaveRender(preview, theme + "-loading", width, dpi);
            preview.DataContext = null;
        }

        var view = new BreakdownView { DataContext = f.Vm };
        var skeleton = (BreakdownSkeleton)view.FindName("LoadingSkeleton");
        var report = (StackPanel)view.FindName("ReportDetails");
        var window = new Window { Content = view, Width = 1000, Height = 750, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            skeleton.MotionEnabled = false;
            window.Show();
            view.UpdateLayout();
            Assert.True(skeleton.IsVisible);
            Assert.False(report.IsVisible);
            Assert.True(((ComboBox)view.FindName("PeriodFilter")).IsEnabled);
            var cancel = Descendants<Button>(view).Single(b => Equals(b.Content, "Cancel loading"));
            Assert.True(cancel.IsVisible && cancel.IsEnabled);
            cancel.Command.Execute(null);
            request.Result.Completion.SetCanceled();
            Pump(load);
            Assert.False(skeleton.IsVisible);
            Assert.True(((Button)view.FindName("RetryButton")).IsVisible);

            var retry = f.Vm.RetryAsync();
            request = f.Reader.Next();
            Pump(request);
            Assert.True(skeleton.IsVisible);
            request.Result.Completion.SetException(new IOException());
            Pump(retry);
            Assert.False(skeleton.IsVisible);
            Assert.True(((TextBlock)view.FindName("OperationError")).IsVisible);

            skeleton.MotionEnabled = true;
            retry = f.Vm.RetryAsync();
            request = f.Reader.Next();
            Pump(request);
            view.UpdateLayout();
            Assert.True(skeleton.IsVisible);
            CompleteWithFade(skeleton, report, retry, request.Result);

            var previous = f.Vm.Result;
            f.Vm.Currency = "JPY";
            var refresh = f.Vm.RefreshAsync();
            request = f.Reader.Next();
            Pump(request);
            view.UpdateLayout();
            Assert.Equal(previous!.Query, request.Result.Query);
            Assert.True(report.IsVisible);
            Assert.True(skeleton.IsVisible);
            Assert.False(report.IsHitTestVisible);
            Assert.True(cancel.IsVisible && cancel.IsEnabled);
            cancel.Command.Execute(null);
            request.Result.Completion.SetCanceled();
            Pump(refresh);
            Assert.Same(previous, f.Vm.Result);
            Assert.False(skeleton.IsVisible);
            Assert.True(report.IsHitTestVisible);
            Assert.True(report.IsEnabled);

            refresh = f.Vm.RefreshAsync();
            request = f.Reader.Next();
            Pump(request);
            view.UpdateLayout();
            Assert.True(skeleton.IsVisible);
            request.Result.Completion.SetException(new IOException());
            Pump(refresh);
            Assert.Same(previous, f.Vm.Result);
            Assert.False(skeleton.IsVisible);
            Assert.True(report.IsHitTestVisible);
            Assert.True(report.IsEnabled);

            retry = f.Vm.RetryAsync();
            request = f.Reader.Next();
            Pump(request);
            view.UpdateLayout();
            Assert.True(skeleton.IsVisible);
            CompleteWithFade(skeleton, report, retry, request.Result);
            Assert.Equal("JPY", f.Vm.Currency);
            Assert.True(f.Vm.HasUnappliedChanges);

            skeleton.MotionEnabled = false;
            refresh = f.Vm.RefreshAsync();
            request = f.Reader.Next();
            Pump(request);
            view.UpdateLayout();
            Assert.True(skeleton.IsVisible);
            request.Result.Completion.SetResult(BreakdownFixture.Snapshot(request.Result.Query));
            Pump(refresh);
            Assert.False(skeleton.IsVisible);
            Assert.Null(skeleton.FadeClock);
            Assert.True(report.IsHitTestVisible);
            Assert.True(report.IsEnabled);

            skeleton.MotionEnabled = true;
            refresh = f.Vm.RefreshAsync();
            request = f.Reader.Next();
            Pump(request);
            view.UpdateLayout();
            Assert.True(skeleton.IsVisible);
            request.Result.Completion.SetResult(BreakdownMetricCalculator.Calculate(request.Result.Query, []));
            Pump(refresh);
            Assert.True(f.Vm.IsEmpty);
            Assert.False(report.IsVisible);
            Assert.False(skeleton.IsVisible);
        }
        finally { window.Close(); }
    }

    private static void VerifyEnterOnReturnFromTrades()
    {
        using var f = new BreakdownFixture();
        Pump(f.Vm.ActivateAsync());
        f.Reader.Drain();
        f.Reader.Hold = true;
        var view = new BreakdownView { DataContext = f.Vm };
        var skeleton = (BreakdownSkeleton)view.FindName("LoadingSkeleton");
        var report = (StackPanel)view.FindName("ReportDetails");
        skeleton.MotionEnabled = true;
        var window = new Window { Width = 1000, Height = 750, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            var opened = new List<Guid>();
            f.Vm.OpenTradesAsync = context =>
            {
                opened.Add(Assert.Single(context.Cohort.TradeIds));
                return Task.CompletedTask;
            };
            f.Vm.SelectedGroup = Assert.Single(f.Vm.GroupRows);
            var original = Assert.Single(f.Vm.SelectedGroup.Source.Metrics.TradeIds);
            f.Vm.Deactivate();
            Pump(f.Vm.ActivateAsync());
            var returning = f.Vm.RefreshAppliedAsync();
            var read = f.Reader.Next();
            Pump(read);
            window.Content = view;
            window.Show();
            Idle();
            var action = (Button)view.FindName("SelectedTradesButton");
            Assert.True(skeleton.IsPending);
            AssertEnterBlocked();
            Assert.False(f.Vm.ViewTradesCommand.CanExecute(f.Vm.SelectedGroup));
            CompleteWithFade(skeleton, report, returning, read.Result, AssertEnterBlocked);
            Idle();
            Assert.Same(action, FocusManager.GetFocusedElement(view));
            Assert.True(action.IsEnabled);
            PressEnter();
            var refreshed = Assert.Single(f.Vm.Result!.Summary.TradeIds);
            Assert.NotEqual(original, refreshed);
            Assert.Equal(refreshed, Assert.Single(opened));

            void AssertEnterBlocked()
            {
                Assert.True(skeleton.IsVisible);
                PressEnter();
                Assert.Empty(opened);
                Assert.NotSame(action, FocusManager.GetFocusedElement(view));
                Assert.False(action.IsKeyboardFocused);
                Assert.False(action.IsEnabled);
            }
            void PressEnter()
            {
                var target = FocusManager.GetFocusedElement(view) as UIElement ?? view;
                target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target),
                    Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
            }
            static void Idle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }
        finally { window.Close(); }
    }

    private static void CompleteWithFade(BreakdownSkeleton skeleton, StackPanel report,
        Task loading, BreakdownFixture.Call call, Action? duringFade = null)
    {
        // Pause the real WPF clock at publication so slow dispatchers cannot skip the assertion.
        var pending = DependencyPropertyDescriptor.FromProperty(BreakdownSkeleton.IsPendingProperty, typeof(BreakdownSkeleton))!;
        void Pause(object? sender, EventArgs e) => skeleton.FadeClock?.Controller?.Pause();
        pending.AddValueChanged(skeleton, Pause);
        try
        {
            call.Completion.SetResult(BreakdownFixture.Snapshot(call.Query));
            Pump(loading);
            Assert.False(skeleton.IsPending);
            var clock = Assert.IsType<AnimationClock>(skeleton.FadeClock);
            var controller = clock.Controller!;
            controller.SeekAlignedToLastTick(clock.Timeline.Duration.TimeSpan / 2, TimeSeekOrigin.BeginTime);
            Assert.InRange(skeleton.Opacity, .49, .51);
            Assert.True(report.IsVisible);
            Assert.False(report.IsHitTestVisible);
            Assert.False(report.IsEnabled);
            duringFade?.Invoke();
            var hidden = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnHidden(object sender, DependencyPropertyChangedEventArgs e)
            {
                if (e.NewValue is false) hidden.TrySetResult();
            }
            skeleton.IsVisibleChanged += OnHidden;
            try
            {
                controller.Resume();
                Pump(hidden.Task.WaitAsync(TimeSpan.FromSeconds(4)));
            }
            finally { skeleton.IsVisibleChanged -= OnHidden; }
            Assert.False(skeleton.IsVisible);
            Assert.Null(skeleton.FadeClock);
            Assert.False(skeleton.HasAnimatedProperties);
            Assert.True(report.IsHitTestVisible);
            Assert.True(report.IsEnabled);
        }
        finally { pending.RemoveValueChanged(skeleton, Pause); }
    }

    private static void VerifyResetWithDeletedReferences(BreakdownView view)
    {
        using var f = new BreakdownFixture();
        view.DataContext = f.Vm;
        f.Reader.MakeResult = query => BreakdownMetricCalculator.Calculate(query, []);
        Pump(f.Vm.ActivateAsync());
        f.Vm.SelectedAccount = f.Vm.Accounts.Last();
        f.Vm.SelectedInstrument = f.Vm.Instruments.Last();
        Pump(f.Vm.ApplyAsync());
        f.Vm.SelectedAccount = f.Vm.Accounts.First();
        f.Vm.SelectedInstrument = f.Vm.Instruments.First();
        f.Vm.Deactivate();
        f.Accounts.Rows = [];
        f.Instruments.Rows = [];
        f.Vm.OnReferenceCatalogChanged();
        Pump(f.Vm.ActivateAsync());
        Assert.True(f.Vm.HasUnappliedChanges);

        int reads = f.Reader.Calls.Count;
        f.Vm.ResetDraftCommand.Execute(null);
        view.UpdateLayout();
        var account = (ComboBox)view.FindName("AccountFilter");
        var instrument = (ComboBox)view.FindName("InstrumentFilter");
        Assert.Same(f.Vm.SelectedAccount, account.SelectedItem);
        Assert.Same(f.Vm.SelectedInstrument, instrument.SelectedItem);
        Assert.Equal(BreakdownFixture.AccountId, f.Vm.SelectedAccount.Id);
        Assert.Equal(BreakdownFixture.InstrumentId, f.Vm.SelectedInstrument.Id);
        Assert.False(f.Vm.SelectedAccount.Available);
        Assert.False(f.Vm.SelectedInstrument.Available);
        foreach (var picker in new[] { account, instrument })
        {
            Assert.True(picker.SelectedIndex > 0);
            Assert.Contains("unavailable", picker.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("unavailable", AutomationProperties.GetHelpText(picker), StringComparison.OrdinalIgnoreCase);
        }
        Assert.False(f.Vm.HasUnappliedChanges);
        Assert.Equal(reads, f.Reader.Calls.Count);
    }

    private static void Pump(Task work)
    {
        if (!work.IsCompleted)
        {
            var frame = new DispatcherFrame();
            _ = work.ContinueWith(_ => Dispatcher.CurrentDispatcher.BeginInvoke(() => frame.Continue = false),
                CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.FromCurrentSynchronizationContext());
            Dispatcher.PushFrame(frame);
        }
        work.GetAwaiter().GetResult();
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int n = 0; n < VisualTreeHelper.GetChildrenCount(root); n++)
        {
            var child = VisualTreeHelper.GetChild(root, n);
            if (child is T found) yield return found;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
    private static void SaveRender(FrameworkElement view, string theme, int width, int dpi)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "breakdown-renders"); Directory.CreateDirectory(directory);
        var bitmap = new RenderTargetBitmap(width * dpi / 96, 570 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(directory, $"{theme}-{width}-{dpi}.png")); encoder.Save(file);
    }
}
