using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.Views.Calendar;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.CalendarPage;

public sealed partial class CalendarViewLayoutTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InitialLoadAndExplicitRefreshStaggerCalendarWithFinalValues(bool attachAfterRead)
    {
        var fixture = await CalendarSummaryFixture.CreateAsync();
        var reader = new GatedMonthReader(fixture.MonthData!);
        await OnSta(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            var trace = new UiCaseTrace(nameof(InitialLoadAndExplicitRefreshStaggerCalendarWithFinalValues));
            var vm = new CalendarViewModel(reader, new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero)),
                new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
            const int viewportWidth = 1100;
            const int viewportHeight = 730;
            var view = new CalendarView
            {
                Width = viewportWidth, Height = viewportHeight,
                Resources = SharedThemeResources("Dark"), DataContext = vm
            };
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            string? renderDirectory = attachAfterRead ? null : Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY");
            var host = (Grid)view.FindName("CalendarRevealHost");
            var skeleton = (FrameworkElement)view.FindName("CalendarLoadingSkeleton");
            var page = (ScrollViewer)view.FindName("CalendarPageScroller");
            DashboardReveal.SetMotionEnabled(view, true);
            using var source = new HwndSource(new HwndSourceParameters("Calendar reveal") { WindowStyle = 0 })
                { SizeToContent = SizeToContent.WidthAndHeight };

            // Freeze each real clock as soon as its first frame is published, even on a slow dispatcher.
            var progress = DependencyPropertyDescriptor.FromProperty(DashboardReveal.ProgressProperty, typeof(Grid));
            AnimationClock? frozen = null;
            void Freeze(object? sender, EventArgs args)
            {
                var clock = DashboardReveal.GetClock(host);
                if (clock is null || ReferenceEquals(clock, frozen)) return;
                frozen = clock;
                clock.Controller!.Pause();
            }
            progress.AddValueChanged(host, Freeze);
            try
            {
                var gate = reader.Hold();
                var activation = vm.ActivateAsync();
                if (attachAfterRead)
                {
                    gate.SetResult();
                    trace.Pump(() => activation);
                }

                source.RootVisual = view;
                dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.Equal((double)viewportWidth, view.ActualWidth);
                Assert.Equal((double)viewportHeight, view.ActualHeight);
                if (!attachAfterRead)
                {
                    Assert.Equal(Visibility.Visible, skeleton.Visibility);
                    Assert.False(skeleton.IsHitTestVisible);
                    var cancel = Assert.Single(Descendants(host).OfType<Button>(), b => b.Command == vm.CancelCommand);
                    Assert.True(cancel.IsVisible && cancel.IsEnabled && cancel.IsHitTestVisible);
                    SaveFrame("loading");
                    gate.SetResult();
                    trace.Pump(() => activation);
                }

                AnimationClock first = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(host));
                var clocks = (CalendarWorldClocks)view.FindName("WorldClocks");
                var clockCards = (ItemsControl)clocks.FindName("ClockCards");
                var firstClock = (ContentPresenter)clockCards.ItemContainerGenerator.ContainerFromIndex(0);
                var monthly = (Panel)view.FindName("MonthlyPnlHeader");
                var day = Assert.Single(Descendants(host).OfType<CalendarDayHost>(), cell =>
                    ((CalendarDayCell)cell.DataContext).Date == new DateOnly(2026, 9, 1));
                var monthAmount = Assert.Single(vm.MonthlySummaries, summary => summary.Summary.Currency == "EUR").AmountText;
                var trade = Assert.Single(((CalendarDayCell)day.DataContext).DailySummaries);
                Assert.True(DashboardReveal.GetOrder(firstClock) < DashboardReveal.GetOrder(monthly));
                Assert.True(DashboardReveal.GetOrder(monthly) < DashboardReveal.GetOrder(day));

                first.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
                Assert.Equal(0d, day.Opacity);
                double dayTop = day.TranslatePoint(new Point(), host).Y;
                AssertControlsStayOpaque();
                Assert.Contains(Descendants(monthly).OfType<TextBlock>(), label => label.Text == monthAmount);
                Assert.Contains(Descendants(day).OfType<TextBlock>(), label => label.Text == trade.AmountText);
                Assert.Contains(Descendants(day).OfType<TextBlock>(), label => label.Text == trade.TradeCountText);
                first.Controller.SeekAlignedToLastTick(DashboardReveal.Duration / 3, TimeSeekOrigin.BeginTime);
                Assert.InRange(firstClock.Opacity, .01, .99);
                Assert.True(firstClock.Opacity > day.Opacity);
                Assert.True(firstClock.RenderTransform.Value.OffsetY > 0);
                Assert.Contains(Descendants(day).OfType<TextBlock>(), label => label.Text == trade.AmountText);
                Assert.Contains(Descendants(firstClock).OfType<TextBlock>(), label => label.Text == clocks.Clocks[0].TimeText);
                SaveFrame("revealing");
                // The date fades in while its pointer target stays at the same layout coordinate.
                first.Controller.SeekAlignedToLastTick(DashboardReveal.Duration * .8, TimeSeekOrigin.BeginTime);
                Assert.Equal(dayTop, day.TranslatePoint(new Point(), host).Y, 2);
                if (!string.IsNullOrEmpty(renderDirectory))
                {
                    first.Controller.SeekAlignedToLastTick(DashboardReveal.Duration, TimeSeekOrigin.BeginTime);
                    SaveFrame("ready");
                }

                page.ScrollToVerticalOffset(120);
                view.UpdateLayout();
                double offset = page.VerticalOffset;
                Assert.True(offset > 0);
                double toolbarTop = view.MonthPickerButton.TranslatePoint(new Point(), host).Y;
                gate = reader.Hold();
                Task refresh = vm.RefreshCommand.ExecuteAsync(null);
                dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.Equal(Visibility.Visible, skeleton.Visibility);
                Assert.Equal(1d, skeleton.Opacity);
                Assert.True(day.IsVisible);
                Assert.False(day.IsHitTestVisible);
                Assert.Null(DashboardReveal.GetClock(host));
                AssertControlsStayOpaque();
                Assert.Equal(toolbarTop, view.MonthPickerButton.TranslatePoint(new Point(), host).Y, 1);
                Assert.Equal(offset, page.VerticalOffset);
                gate.SetResult();
                trace.Pump(() => refresh);
                var replay = Assert.IsType<AnimationClock>(DashboardReveal.GetClock(host));
                Assert.NotSame(first, replay);
                Assert.Equal(toolbarTop, view.MonthPickerButton.TranslatePoint(new Point(), host).Y, 1);
                Assert.Equal(offset, page.VerticalOffset);
                replay.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
                AssertControlsStayOpaque();
                double refreshDayTop = day.TranslatePoint(new Point(), host).Y;
                replay.Controller.SeekAlignedToLastTick(DashboardReveal.Duration * .8, TimeSeekOrigin.BeginTime);
                Assert.Equal(refreshDayTop, day.TranslatePoint(new Point(), host).Y, 2);
                Assert.Contains(Descendants(day).OfType<TextBlock>(), label => label.Text == trade.AmountText);

                // Direct month navigation interrupts an unfinished presentation without starting another.
                vm.NextCommand.Execute(null);
                trace.Pump(() => vm.LoadTask);
                Assert.Equal(10, vm.SelectedMonth.Month);
                Assert.Null(DashboardReveal.GetClock(host));
                Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
                Assert.All(Descendants(host).OfType<CalendarDayHost>(), cell => Assert.Equal(1d, cell.Opacity));
                vm.SelectedCurrency = "USD";
                trace.Pump(() => vm.LoadTask);
                Assert.Null(DashboardReveal.GetClock(host));
            }
            finally
            {
                progress.RemoveValueChanged(host, Freeze);
                source.RootVisual = null;
                dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            }

            void AssertControlsStayOpaque()
            {
                foreach (FrameworkElement control in new FrameworkElement[] { view.CalendarRefreshButton, view.JournalFilter, view.CalendarFeedback })
                {
                    for (DependencyObject? node = control; node is UIElement element; node = VisualTreeHelper.GetParent(node))
                    {
                        Assert.Equal(1d, element.Opacity);
                        if (element == host) break;
                    }
                }
            }

            void SaveFrame(string stage)
            {
                if (string.IsNullOrEmpty(renderDirectory)) return;
                view.UpdateLayout();
                var bitmap = new RenderTargetBitmap(viewportWidth, viewportHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(view);
                Directory.CreateDirectory(renderDirectory);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(renderDirectory, $"calendar-motion-{stage}.png"));
                png.Save(output);
            }
        });
    }

    [Fact]
    public async Task ReducedMotionShowsFinalValuesAndUnloadingReleasesTheActiveClock()
    {
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync();
        await OnSta(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            var trace = new UiCaseTrace(nameof(ReducedMotionShowsFinalValuesAndUnloadingReleasesTheActiveClock));
            var view = new CalendarView { Resources = SharedThemeResources("Light"), DataContext = vm };
            var host = (Grid)view.FindName("CalendarRevealHost");
            var skeleton = (FrameworkElement)view.FindName("CalendarLoadingSkeleton");
            DashboardReveal.SetMotionEnabled(view, false);
            using var source = new HwndSource(new HwndSourceParameters("Calendar reduced motion")
                { WindowStyle = 0, Width = 650, Height = 480 });
            source.RootVisual = view;
            dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            AssertFinal();
            trace.Pump(() => vm.RefreshCommand.ExecuteAsync(null));
            AssertFinal();

            DashboardReveal.SetMotionEnabled(view, true);
            trace.Pump(() => vm.RefreshCommand.ExecuteAsync(null));
            Assert.NotNull(DashboardReveal.GetClock(host));
            source.RootVisual = null;
            dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Assert.Null(DashboardReveal.GetClock(host));
            Assert.Equal(1d, DashboardReveal.GetProgress(host));

            void AssertFinal()
            {
                Assert.Null(DashboardReveal.GetClock(host));
                Assert.Equal(Visibility.Collapsed, skeleton.Visibility);
                var cells = Descendants(host).OfType<CalendarDayHost>().ToArray();
                Assert.Equal(vm.Weeks.Count * 7, cells.Length);
                Assert.All(cells, cell =>
                {
                    Assert.Equal(1d, cell.Opacity);
                    Assert.Equal(0d, cell.RenderTransform.Value.OffsetY);
                });
                var day = Assert.Single(cells, cell => ((CalendarDayCell)cell.DataContext).Date == new DateOnly(2026, 9, 1));
                var amount = Assert.Single(((CalendarDayCell)day.DataContext).DailySummaries).AmountText;
                Assert.Contains(Descendants(day).OfType<TextBlock>(), label => label.Text == amount);
            }
        });
    }

    private sealed class GatedMonthReader(TradingCalendarMonth month) : ITradingCalendarReader
    {
        private Task _gate = Task.CompletedTask;
        internal TaskCompletionSource Hold()
        {
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _gate = pending.Task;
            return pending;
        }

        public async Task<TradingCalendarMonth> GetAsync(TradingCalendarQuery query, CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            return query.MonthStart == month.MonthStart ? month
                : new TradingCalendarMonth(query.MonthStart, query.GridStart, query.GridEnd, [], []);
        }
    }
}
