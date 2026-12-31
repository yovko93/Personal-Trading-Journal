using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Desktop.Interactions;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.Views.Calendar;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;

namespace PersonalTradingJournal.Desktop.Tests.CalendarPage;

public sealed partial class CalendarViewLayoutTests
{
    [Fact]
    public async Task ShortCalendarScrollsFromClocksAndFiltersToTheFinalWeekAndBack()
    {
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync();
        await OnSta(() =>
        {
            var view = new CalendarView { DataContext = vm, Resources = SharedThemeResources("Dark") };
            view.Measure(new Size(480, 360));
            view.Arrange(new Rect(0, 0, 480, 360));
            view.UpdateLayout();

            var page = (ScrollViewer)view.FindName("CalendarPageScroller");
            var clocks = (CalendarWorldClocks)view.FindName("WorldClocks");
            var header = (FrameworkElement)view.FindName("MonthlyPnlHeader");
            var account = (ComboBox)view.FindName("CalendarAccountSelector");
            var currency = (ComboBox)view.FindName("CalendarCurrencySelector");
            var lastWeek = Descendants(view).OfType<CalendarDayHost>()
                .Where(cell => vm.Weeks[^1].Days.Contains((CalendarDayCell)cell.DataContext)).ToArray();
            Assert.Equal(7, lastWeek.Length);
            double Top(FrameworkElement element) => element.TranslatePoint(new Point(), page).Y;
            double Bottom(FrameworkElement element) => element.TranslatePoint(new Point(0, element.ActualHeight), page).Y;

            double initialTop = Top(clocks);
            Assert.Equal(0, page.VerticalOffset);
            Assert.InRange(initialTop, 0, page.ViewportHeight - clocks.ActualHeight);
            Assert.True(Top(lastWeek[0]) >= page.ViewportHeight);

            page.ScrollToBottom();
            view.UpdateLayout();
            Assert.Equal(page.ScrollableHeight, page.VerticalOffset);
            Assert.All(new FrameworkElement[] { clocks, header, account, currency }, element => Assert.True(Bottom(element) <= 0));
            Assert.All(lastWeek, day =>
            {
                Assert.True(Top(day) >= 0);
                Assert.InRange(Bottom(day), day.ActualHeight, page.ViewportHeight);
            });

            page.ScrollToTop();
            view.UpdateLayout();
            Assert.Equal(0, page.VerticalOffset);
            Assert.Equal(initialTop, Top(clocks), 1);
            Assert.True(Top(lastWeek[0]) >= page.ViewportHeight);
        });
    }

    [Fact]
    public async Task ClockTickMovesTodayAtLocalMidnightWithoutReloadingTheGrid()
    {
        var clock = new CalendarTestClock(new(2026, 12, 29, 21, 59, 59, TimeSpan.Zero), "Europe/Sofia");
        var vm = new CalendarViewModel(new EmptyReader(), clock, new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
        await vm.ActivateAsync();
        var month = vm.MonthData;
        var days = vm.Weeks.SelectMany(w => w.Days).ToArray();
        var before = Assert.Single(days, day => day.IsToday);
        var after = days.Single(day => day.Date == new DateOnly(2026, 12, 30));

        await OnSta(() =>
        {
            var view = new CalendarView { DataContext = vm, Resources = SharedThemeResources("Light") };
            var strip = (CalendarWorldClocks)view.FindName("WorldClocks");
            var changes = new List<string?>();
            after.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            clock.Instant = clock.Instant.AddSeconds(1);
            strip.UpdateClocks(clock.Instant);
            clock.Instant = clock.Instant.AddSeconds(1);
            strip.UpdateClocks(clock.Instant);

            Assert.Same(after, Assert.Single(days, day => day.IsToday));
            Assert.DoesNotContain(", today", before.AccessibleName);
            Assert.Contains(", today", after.AccessibleName);
            Assert.Single(changes, name => name == nameof(CalendarDayCell.IsToday));
            Assert.Single(changes, name => name == nameof(CalendarDayCell.AccessibleName));
            Assert.Same(month, vm.MonthData);
        });
        vm.Deactivate();
    }

    [Fact]
    public Task VisibleWorldClocksTickAndRefreshImmediatelyWhenShownAgain() => OnSta(() =>
    {
        var strip = new CalendarWorldClocks();
        using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Calendar clocks")
            { WindowStyle = 0, Width = 800, Height = 150 });
        source.RootVisual = strip;
        strip.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        var clock = strip.Clocks[0];
        string initial = clock.TimeText;
        var ticked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        clock.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(clock.TimeText) && clock.TimeText != initial) ticked.TrySetResult();
        };
        new UiCaseTrace("Calendar clock tick").Pump(() => ticked.Task.WaitAsync(TimeSpan.FromSeconds(5)));

        strip.Visibility = Visibility.Hidden;
        strip.UpdateClocks(DateTimeOffset.UnixEpoch);
        strip.Visibility = Visibility.Visible;
        Assert.NotEqual(1970, clock.LocalTime.Year);
    });

    [Theory]
    [InlineData("Light", 1100, 4)]
    [InlineData("Dark", 1100, 4)]
    [InlineData("Light", 480, 2)]
    [InlineData("Dark", 480, 2)]
    public Task WorldClocksShowSynchronizedLocalTimesAboveTheCalendar(string theme, int width, int columns) => OnSta(() =>
    {
        var view = new CalendarView { Resources = SharedThemeResources(theme) };
        view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
        view.Measure(new Size(width, 800));
        view.Arrange(new Rect(0, 0, width, 800));
        view.UpdateLayout();

        var strip = Assert.IsType<CalendarWorldClocks>(view.FindName("WorldClocks"));
        var header = Assert.IsType<StackPanel>(view.FindName("MonthlyPnlHeader"));
        Assert.Equal(0, Grid.GetRow(strip));
        Assert.True(strip.TranslatePoint(new Point(0, strip.ActualHeight), view).Y <= header.TranslatePoint(new Point(), view).Y);
        Assert.Equal(new[] { "Bulgaria", "New York", "Tokyo", "London" }, strip.Clocks.Select(clock => clock.Name));

        var faces = Descendants(strip).OfType<CalendarClockFace>().ToArray();
        Assert.Equal(4, faces.Length);
        var origins = faces.Select(face => face.TranslatePoint(new Point(), strip)).ToArray();
        // Measure the original heading with the active system font so this comparison works across Windows DPI settings.
        var originalHeading = new TextBlock { Text = "BULGARIA", FontFamily = strip.FontFamily, FontSize = 11, FontWeight = FontWeights.SemiBold };
        originalHeading.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double cardHeight = 2 * (8 + 1) + originalHeading.DesiredSize.Height + 3 + 96;
        const double spacing = 10;
        double cardWidth = (strip.ActualWidth - (columns - 1) * spacing) / columns;
        var flags = new HashSet<ImageSource>();
        var accents = new HashSet<Color>();
        for (int i = 0; i < faces.Length; i++)
        {
            var card = (ContentPresenter)strip.ClockCards.ItemContainerGenerator.ContainerFromIndex(i);
            Rect bounds = Bounds(card);
            Assert.InRange(bounds.Width, cardWidth - 1, cardWidth + 1);
            Assert.InRange(bounds.Height, cardHeight - 1, cardHeight + 1);
            Assert.InRange(Math.Abs(bounds.X - i % columns * (cardWidth + spacing)), 0, 1);
            Assert.InRange(Math.Abs(bounds.Y - i / columns * (bounds.Height + spacing)), 0, 1);
            var contents = Descendants(card).OfType<FrameworkElement>().ToArray();
            var flag = Assert.Single(contents.OfType<Image>(), item => item.Name == "CountryFlag");
            var heading = Assert.Single(contents.OfType<TextBlock>(), item => item.Name == "ZoneHeading");
            var time = Assert.Single(contents.OfType<TextBlock>(), item => item.Name == "DigitalTime");
            Assert.NotNull(flag.Source);
            Assert.Equal(Stretch.Uniform, flag.Stretch);
            Assert.True(flags.Add(flag.Source));
            Assert.True(accents.Add(Assert.IsType<SolidColorBrush>(faces[i].Accent).Color));
            Rect overlap = Rect.Intersect(Bounds(flag), Bounds(heading));
            Assert.True(overlap.Width > 0 && overlap.Height > 0, "The flag should overlap the zone heading.");
            Assert.Equal(new Size(96, 96), faces[i].RenderSize);
            Assert.True(Bounds(faces[i]).Contains(Bounds(time)), "The digital time should fit inside the analog face.");
            Assert.InRange(origins[i].X, 0, strip.ActualWidth - faces[i].ActualWidth + 1);
            if (i % columns > 0)
            {
                Assert.Equal(origins[i - 1].Y, origins[i].Y, 1);
                Assert.True(origins[i].X >= origins[i - 1].X + faces[i - 1].ActualWidth);
            }
            if (i >= columns)
            {
                Assert.Equal(origins[i - columns].X, origins[i].X, 1);
                Assert.True(origins[i].Y >= origins[i - columns].Y + faces[i - columns].ActualHeight);
            }
        }

        // All four clocks observe the same instant, including when midnight falls on different days.
        Check(new(2026, 1, 16, 22, 30, 45, TimeSpan.Zero),
            new(2026, 1, 17, 0, 30, 45), new(2026, 1, 16, 17, 30, 45),
            new(2026, 1, 17, 7, 30, 45), new(2026, 1, 16, 22, 30, 45));
        // New York has entered daylight saving time while Bulgaria and London are still on standard time.
        Check(new(2026, 3, 15, 1, 5, 7, TimeSpan.Zero),
            new(2026, 3, 15, 3, 5, 7), new(2026, 3, 14, 21, 5, 7),
            new(2026, 3, 15, 10, 5, 7), new(2026, 3, 15, 1, 5, 7));
        Check(new(2026, 7, 15, 23, 11, 12, TimeSpan.Zero),
            new(2026, 7, 16, 2, 11, 12), new(2026, 7, 15, 19, 11, 12),
            new(2026, 7, 16, 8, 11, 12), new(2026, 7, 16, 0, 11, 12));

        if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY") is { Length: > 0 } output)
        {
            var bitmap = new RenderTargetBitmap(width, (int)Math.Ceiling(strip.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            Directory.CreateDirectory(output);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, $"calendar-clocks-{theme}-{width}.png"));
            encoder.Save(file);
        }

        Rect Bounds(FrameworkElement element) => element.TransformToAncestor(strip).TransformBounds(new Rect(element.RenderSize));

        void Check(DateTimeOffset utc, params DateTime[] expected)
        {
            strip.UpdateClocks(utc);
            view.UpdateLayout();
            var labels = Descendants(strip).OfType<TextBlock>().ToArray();
            for (int i = 0; i < faces.Length; i++)
            {
                var clock = strip.Clocks[i];
                Assert.Equal(expected[i], clock.LocalTime);
                Assert.Equal(expected[i], faces[i].LocalTime);
                string digital = expected[i].ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                Assert.Equal(digital, clock.TimeText);
                Assert.Contains(labels, label => ReferenceEquals(label.DataContext, clock) && label.Text == clock.Name.ToUpperInvariant());
                Assert.Contains(labels, label => ReferenceEquals(label.DataContext, clock) && label.Text == digital);
            }
        }
    });

    [Theory]
    [InlineData("Light", 1100, 96)]
    [InlineData("Dark", 1100, 96)]
    [InlineData("Light", 480, 240)]
    [InlineData("Dark", 480, 240)]
    public async Task OutcomeHoverRestoresBackgroundWithoutChangingSelectionMarkersOrTooltipTargets(string theme, int width, int dpi)
    {
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync();
        await vm.SelectDayCommand.ExecuteAsync(CalendarDayDetailsTests.Cell(vm, new(2026, 9, 9)));
        await OnSta(() =>
        {
            var view = new CalendarView { DataContext = vm, Resources = SharedThemeResources(theme) };
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            view.Measure(new Size(width, 800));
            view.Arrange(new Rect(0, 0, width, 800));
            view.UpdateLayout();
            // Drive WPF's read-only hover state deterministically in the detached component.
            // Raising MouseEnter alone does not update IsMouseOver; this is not live pointer evidence.
            var key = (DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            var focusKey = (DependencyPropertyKey)typeof(UIElement).GetField("IsKeyboardFocusedPropertyKey",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            Color Brush(string name) => ((SolidColorBrush)view.Resources[name]).Color;
            foreach (CalendarDayHost cell in Descendants(view).OfType<CalendarDayHost>())
            {
                var day = (CalendarDayCell)cell.DataContext;
                Color original = ((SolidColorBrush)cell.Background).Color;
                var content = Assert.IsType<Grid>(cell.Child);
                if (day.IsInDisplayedMonth) Assert.Equal(1d, content.Opacity);
                else
                {
                    Assert.Equal(Brush("PtjCalendarAdjacentBrush"), original);
                    Assert.InRange(content.Opacity, 0.25, 0.35);
                }
                double idleOpacity = content.Opacity;
                Brush outline = cell.BorderBrush;
                Thickness thickness = cell.BorderThickness;
                Border marker = Assert.Single(Descendants(cell).OfType<Border>(), b => b.Name == "DateFocusMarker");
                Border selection = Assert.Single(Descendants(cell).OfType<Border>(), b => b.Name == "DateSelectionMarker");
                Border today = Assert.Single(Descendants(cell).OfType<Border>(), b => b.Name == "TodayMarker");
                Brush markerOutline = selection.BorderBrush, todayBackground = today.Background;
                string hoverKey = day.DailyOutcome == Desktop.Converters.PnLOutcome.Positive ? "PtjCalendarSuccessHoverBrush"
                    : day.DailyOutcome == Desktop.Converters.PnLOutcome.Negative ? "PtjCalendarDangerHoverBrush" : "PtjCalendarHoverBrush";
                cell.SetValue(key, true);
                view.UpdateLayout();
                Assert.Equal(Brush(hoverKey), ((SolidColorBrush)cell.Background).Color);
                Assert.Equal(1d, content.Opacity);
                Assert.NotEqual(original, ((SolidColorBrush)cell.Background).Color);
                Assert.Same(outline, cell.BorderBrush);
                Assert.Equal(thickness, cell.BorderThickness);
                Assert.Same(markerOutline, selection.BorderBrush);
                Assert.Same(todayBackground, today.Background);
                if (day.IsToday)
                {
                    cell.SetValue(focusKey, true);
                    view.UpdateLayout();
                    Assert.Equal(Brush("PtjTextPrimaryBrush"), ((SolidColorBrush)marker.BorderBrush).Color);
                    Assert.Equal(Brush("PtjAccentBrush"), ((SolidColorBrush)selection.BorderBrush).Color);
                    Assert.Equal(Brush("PtjCalendarTodayBrush"), ((SolidColorBrush)today.Background).Color);
                }
                Assert.Equal(day.IsSelected ? new Thickness(2) : new Thickness(0, 0, 1, 1), thickness);
                Assert.Equal(day.DateTooltip, marker.ToolTip);
                Assert.Null(cell.ToolTip);
                Assert.All(Descendants(cell).OfType<FrameworkElement>().Where(e => e.ToolTip is not null), e => Assert.Same(marker, e));
                // Actual hit targets in the compiled tree: amount, count, weekly text and empty space
                // still resolve to the hovered host, but none can find a tooltip on its ancestors.
                var points = Descendants(cell).OfType<TextBlock>().Where(t => t.IsVisible && t.ActualWidth > 0 &&
                        (t.DataContext is CalendarPnlSummary || t.Text.StartsWith("Week", StringComparison.Ordinal)))
                    .Select(t => t.TransformToAncestor(cell).Transform(new Point(t.ActualWidth / 2, t.ActualHeight / 2)))
                    .Append(new Point(12, cell.ActualHeight - 12));
                foreach (Point point in points)
                {
                    DependencyObject? hit = VisualTreeHelper.HitTest(cell, point)?.VisualHit;
                    Assert.NotNull(hit);
                    bool foundCell = false;
                    for (DependencyObject? target = hit; target is not null; target = VisualTreeHelper.GetParent(target))
                    {
                        if (target is FrameworkElement element) Assert.Null(element.ToolTip);
                        if (ReferenceEquals(target, cell)) foundCell = true;
                    }
                    Assert.True(foundCell);
                }
                TextBlock number = Assert.Single(Descendants(today).OfType<TextBlock>());
                if (!day.IsInDisplayedMonth)
                    Assert.Equal(Brush("PtjTextMutedBrush"), ((SolidColorBrush)number.Foreground).Color);
                if (day.IsSaturday) Assert.Equal(Brush("PtjCalendarHoverBrush"), ((SolidColorBrush)cell.Background).Color);
                if (day.IsToday || day.Date == new DateOnly(2026, 9, 1) || day.Date == new DateOnly(2026, 9, 5))
                {
                    var bitmap = new RenderTargetBitmap(width * dpi / 96, 800 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY") is { Length: > 0 } output)
                    {
                        Directory.CreateDirectory(output);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(output, $"calendar-hover-{theme}-{width}-{dpi}-{day.Date.Day}.png"));
                        encoder.Save(file);
                    }
                }
                cell.SetValue(key, false);
                if (day.IsToday) cell.SetValue(focusKey, false);
                view.UpdateLayout();
                Assert.Equal(original, ((SolidColorBrush)cell.Background).Color);
                Assert.Equal(idleOpacity, content.Opacity);
                if (!day.IsInDisplayedMonth)
                {
                    cell.SetValue(focusKey, true);
                    view.UpdateLayout();
                    Assert.Equal(1d, content.Opacity);
                    Assert.Equal(Brush("PtjTextPrimaryBrush"), ((SolidColorBrush)marker.BorderBrush).Color);
                    cell.SetValue(focusKey, false);
                    view.UpdateLayout();
                    Assert.Equal(idleOpacity, content.Opacity);
                }
            }
            var scroller = (ScrollViewer)view.FindName("CalendarScroller");
            if (width < 840)
            {
                scroller.ScrollToHorizontalOffset(100);
                view.UpdateLayout();
                Assert.Equal(100, scroller.HorizontalOffset);
                CalendarDayHost selected = Assert.Single(Descendants(view).OfType<CalendarDayHost>(), c => ((CalendarDayCell)c.DataContext).IsSelected);
                selected.SetValue(key, true);
                view.UpdateLayout();
                Assert.Equal(Brush("PtjCalendarDangerHoverBrush"), ((SolidColorBrush)selected.Background).Color);
                selected.SetValue(key, false);
            }
            // Hover shades retain normal-text contrast in both palettes, including neutral dates.
            foreach (var (text, background) in new[] { ("PtjSuccessBrush", "PtjCalendarSuccessHoverBrush"),
                ("PtjDangerBrush", "PtjCalendarDangerHoverBrush"), ("PtjTextSecondaryBrush", "PtjCalendarHoverBrush"),
                ("PtjTextMutedBrush", "PtjCalendarHoverBrush") })
            {
                double a = Luminance(Brush(text)), b = Luminance(Brush(background));
                Assert.True((Math.Max(a, b) + .05) / (Math.Min(a, b) + .05) >= 4.5, $"{theme}: {text}/{background}");
            }
        });
        static double Luminance(Color color)
        {
            static double Channel(byte value) => value / 255d <= .04045 ? value / 255d / 12.92 : Math.Pow((value / 255d + .055) / 1.055, 2.4);
            return .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
        }
    }

    [Theory]
    [InlineData("Light", 1100, 96, 9)]
    [InlineData("Dark", 1100, 96, 9)]
    [InlineData("Light", 480, 240, 9)]
    [InlineData("Dark", 480, 240, 9)]
    [InlineData("Light", 1100, 96, 5)]
    [InlineData("Dark", 1100, 96, 5)]
    [InlineData("Light", 480, 240, 5)]
    [InlineData("Dark", 480, 240, 5)]
    public async Task MonthlyHeaderAndCenteredMarkersKeepTodaySelectionAndFocusDistinct(string theme, int width, int dpi, int selectedDay)
    {
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync();
        await vm.SelectDayCommand.ExecuteAsync(CalendarDayDetailsTests.Cell(vm, new(2026, 9, selectedDay)));
        await OnSta(() =>
        {
            var view = new CalendarView { DataContext = vm, Resources = SharedThemeResources(theme) };
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            view.Measure(new Size(width, 800));
            view.Arrange(new Rect(0, 0, width, 800));
            view.UpdateLayout();
            Color Brush(string key) => ((SolidColorBrush)view.Resources[key]).Color;
            var header = (StackPanel)view.FindName("MonthlyPnlHeader");
            Assert.Equal(1, Grid.GetRow(header));
            TextBlock title = Assert.Single(Descendants(header).OfType<TextBlock>(), t => t.Text == "Monthly P/L");
            Assert.Equal(TextAlignment.Center, title.TextAlignment);
            var page = (ScrollViewer)view.FindName("CalendarPageScroller");
            var viewport = (ScrollContentPresenter)page.Template.FindName("PART_ScrollContentPresenter", page);
            var clocks = (CalendarWorldClocks)view.FindName("WorldClocks");
            var calendar = (ScrollViewer)view.FindName("CalendarScroller");
            double contentWidth = viewport.ActualWidth - 16;
            Assert.Equal(contentWidth, clocks.TranslatePoint(new Point(clocks.ActualWidth, 0), viewport).X, 1);
            Assert.Equal(contentWidth, calendar.TranslatePoint(new Point(calendar.ActualWidth, 0), viewport).X, 1);
            Assert.Equal(contentWidth / 2, title.TranslatePoint(new Point(title.ActualWidth / 2, 0), viewport).X, 1);
            foreach (TextBlock amount in Descendants(header).OfType<TextBlock>().Where(t => t.DataContext is CalendarMonthlyPnlSummary))
            {
                var summary = (CalendarMonthlyPnlSummary)amount.DataContext;
                Assert.Equal(summary.AmountText, amount.Text);
                Assert.Equal(summary.Description, AutomationProperties.GetName(amount));
                Assert.Equal(summary.Description, amount.ToolTip);
                string key = summary.Amount > 0 ? "PtjSuccessBrush" : summary.Amount < 0 ? "PtjDangerBrush" : "PtjTextPrimaryBrush";
                Assert.Equal(Brush(key), ((SolidColorBrush)amount.Foreground).Color);
            }
            foreach (CalendarDayHost cell in Descendants(view).OfType<CalendarDayHost>())
            {
                var day = (CalendarDayCell)cell.DataContext;
                Border marker = Assert.Single(Descendants(cell).OfType<Border>(), b => b.Name == "DateSelectionMarker");
                Border today = Assert.Single(Descendants(marker).OfType<Border>(), b => b.Name == "TodayMarker");
                TextBlock number = Assert.Single(Descendants(today).OfType<TextBlock>());
                Assert.Equal(day.DayNumber, number.Text);
                Assert.Equal(HorizontalAlignment.Center, marker.HorizontalAlignment);
                Assert.InRange(Math.Abs(marker.TransformToAncestor(cell).Transform(new Point(marker.ActualWidth / 2, 0)).X
                    - cell.ActualWidth / 2), 0, 1);
                Assert.InRange(marker.TransformToAncestor(cell).Transform(new Point()).Y, 0, 14);
                Assert.Equal(new CornerRadius(12), today.CornerRadius);
                Assert.Equal(day.IsToday ? Brush("PtjCalendarTodayBrush") : Colors.Transparent,
                    ((SolidColorBrush)today.Background).Color);
                Assert.Equal(day.IsSelected ? Brush("PtjAccentBrush") : Colors.Transparent,
                    ((SolidColorBrush)marker.BorderBrush).Color);
                Assert.Equal(day.IsToday ? Brush("PtjOnCalendarTodayBrush") : day.IsInDisplayedMonth
                    ? Brush("PtjTextPrimaryBrush") : Brush("PtjTextMutedBrush"), ((SolidColorBrush)number.Foreground).Color);
                Assert.Equal(day.IsSelected ? new Thickness(2) : new Thickness(0, 0, 1, 1), cell.BorderThickness);
                Assert.Equal(Brush(day.IsSelected ? "PtjAccentBrush" : "PtjBorderBrush"), ((SolidColorBrush)cell.BorderBrush).Color);
                // Focus remains a separate outer marker ring, even when a click also focuses a selected cell.
                Border focusMarker = Assert.Single(Descendants(cell).OfType<Border>(), b => b.Name == "DateFocusMarker");
                Assert.Equal(new Thickness(1), focusMarker.BorderThickness);
                Assert.True(focusMarker.ActualWidth > marker.ActualWidth);
                var focus = Assert.Single(focusMarker.Style.Triggers.OfType<DataTrigger>());
                Assert.Equal("True", focus.Value.ToString());
                var focusBinding = Assert.IsType<System.Windows.Data.Binding>(focus.Binding);
                Assert.Equal("IsKeyboardFocused", focusBinding.Path.Path);
                Assert.Equal(typeof(CalendarDayHost), focusBinding.RelativeSource.AncestorType);
                Assert.Contains(focus.Setters.OfType<Setter>(), s => s.Property == Border.BorderBrushProperty &&
                    s.Value is DynamicResourceExtension resource && Equals(resource.ResourceKey, "PtjTextPrimaryBrush"));
                Assert.DoesNotContain(cell.Style.Triggers.OfType<Trigger>(), t => t.Property == UIElement.IsKeyboardFocusedProperty);
            }
            var scroll = (ScrollViewer)view.FindName("CalendarScroller");
            if (width < 840)
            {
                scroll.ScrollToHorizontalOffset(100);
                view.UpdateLayout();
                Assert.Equal(100, scroll.HorizontalOffset);
            }
            var bitmap = new RenderTargetBitmap(width * dpi / 96, 800 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
            if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY") is { Length: > 0 } output)
            {
                Directory.CreateDirectory(output);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, $"calendar-markers-{theme}-{width}-{dpi}-{selectedDay}.png"));
                encoder.Save(file);
            }
        });
    }

    [Theory]
    [InlineData("Light", 1100, 96)]
    [InlineData("Dark", 1100, 96)]
    [InlineData("Light", 480, 240)]
    [InlineData("Dark", 480, 240)]
    public async Task HitTestingScopesDateHoverToMarkerNotDailyWeeklyOrEmptyCellAreas(string theme, int width, int dpi)
    {
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync();
        await OnSta(() =>
        {
            var view = new CalendarView { DataContext = vm, Resources = SharedThemeResources(theme) };
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            view.Measure(new Size(width, 980));
            view.Arrange(new Rect(0, 0, width, 980));
            view.UpdateLayout();
            foreach (CalendarDayHost cell in Descendants(view).OfType<CalendarDayHost>())
            {
                var day = (CalendarDayCell)cell.DataContext;
                Border marker = Assert.Single(Descendants(cell).OfType<Border>(), b => b.Name == "DateFocusMarker");
                Assert.Null(cell.ToolTip);
                Assert.Equal(Colors.Transparent, ((SolidColorBrush)marker.Background).Color);
                Assert.Equal(day.DateTooltip, marker.ToolTip);
                Assert.Equal(day.DailyAccessibleDescription, AutomationProperties.GetHelpText(marker));
                Assert.Contains(day.DailyAccessibleDescription, AutomationProperties.GetHelpText(cell));
                Assert.DoesNotContain("Estimated", day.DateTooltip, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("commission", day.DateTooltip, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("fees", day.DateTooltip, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("coverage", day.DateTooltip, StringComparison.OrdinalIgnoreCase);
                // Use the compiled visual tree's real hit targets, including transparent marker padding.
                foreach (Point point in new[] { new Point(3, 18), new Point(18, 18), new Point(32, 18) })
                    Assert.Same(marker, TooltipOwnerAt(cell, marker.TransformToAncestor(cell).Transform(point)));
                Assert.Null(TooltipOwnerAt(cell, new Point(12, cell.ActualHeight - 12)));
                foreach (TextBlock text in Descendants(cell).OfType<TextBlock>().Where(t =>
                    t.IsVisible && t.ActualWidth > 0 && (t.DataContext is CalendarPnlSummary || t.Text.StartsWith("Week", StringComparison.Ordinal) || t.Text == "0 Trades")))
                {
                    Assert.Null(TooltipOwnerAt(cell, text.TransformToAncestor(cell).Transform(new Point(text.ActualWidth / 2, text.ActualHeight / 2))));
                    Assert.Null(text.ToolTip);
                }
                Assert.All(Descendants(cell).OfType<FrameworkElement>().Where(e => e.ToolTip is not null), e => Assert.Same(marker, e));
            }
            var estimated = Assert.Single(Descendants(view).OfType<CalendarDayHost>(), c => ((CalendarDayCell)c.DataContext).Date == new DateOnly(2026, 9, 4));
            Assert.Contains("commission/fees unknown", AutomationProperties.GetHelpText(estimated));
            var saturday = Assert.Single(Descendants(view).OfType<CalendarDayHost>(), c => ((CalendarDayCell)c.DataContext).Date == new DateOnly(2026, 9, 5));
            Assert.Contains("7.00 USD; 1 Trade", ((CalendarDayCell)saturday.DataContext).DateTooltip);
            Assert.DoesNotContain("-205", ((CalendarDayCell)saturday.DataContext).DateTooltip);
            Assert.Contains(Descendants(saturday).OfType<TextBlock>(), t => t.Text == "-205.00 USD");
            Assert.Contains(Descendants(saturday).OfType<TextBlock>(), t => t.Text == "7 Trades");
            var scroller = (ScrollViewer)view.FindName("CalendarScroller");
            if (width < 840)
            {
                scroller.ScrollToHorizontalOffset(100);
                view.UpdateLayout();
                Assert.Equal(100, scroller.HorizontalOffset);
                Border marker = Assert.Single(Descendants(estimated).OfType<Border>(), b => b.Name == "DateFocusMarker");
                Assert.Same(marker, TooltipOwnerAt(estimated, marker.TransformToAncestor(estimated).Transform(new Point(18, 18))));
            }
            var bitmap = new RenderTargetBitmap(width * dpi / 96, 980 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
        });

        static FrameworkElement? TooltipOwnerAt(CalendarDayHost cell, Point position)
        {
            DependencyObject? hit = VisualTreeHelper.HitTest(cell, position)?.VisualHit;
            Assert.NotNull(hit);
            // WPF can find a tooltip on an ancestor even when the hit child has no tooltip.
            for (DependencyObject? current = hit; current is not null; current = VisualTreeHelper.GetParent(current))
                if (current is FrameworkElement element && ToolTipService.GetToolTip(element) is not null && ToolTipService.GetIsEnabled(element)) return element;
            return null;
        }
    }

    [Theory]
    [InlineData("Light", 1100, 96)]
    [InlineData("Dark", 1100, 96)]
    [InlineData("Light", 480, 240)]
    [InlineData("Dark", 480, 240)]
    public async Task RefreshPreservesDateContainersAndAutomationAndMonthWheelRouting(string theme, int width, int dpi)
    {
        var reader = new FakeTradingCalendarDayReader
        {
            Handler = (q, ct) => Task.FromResult(TradingCalendarDayDetails.Create(q.Date,
                [CalendarDayDetailsTests.Row(q.Date, -285m, null)], ct)),
        };
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync(reader);
        await OnSta(() =>
        {
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
            var view = new CalendarView { DataContext = vm, Resources = SharedThemeResources(theme) };
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            void Layout()
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                view.Measure(new Size(width, 600));
                view.Arrange(new Rect(0, 0, width, 600));
                view.UpdateLayout();
            }
            void Finish(Task task)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                _ = task.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)),
                    CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                task.GetAwaiter().GetResult();
            }
            Layout();
            CalendarDayHost cell = Assert.Single(Descendants(view).OfType<CalendarDayHost>(),
                b => ((CalendarDayCell)b.DataContext).Date == new DateOnly(2026, 9, 5));
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(cell)!;
            Assert.Equal(System.Windows.Automation.Peers.AutomationControlType.Button, peer.GetAutomationControlType());
            Assert.Contains("Monday", peer.GetName());
            Assert.Contains("Sunday", peer.GetName());
            Assert.Contains("Enter or Space", peer.GetHelpText());
            var invoke = Assert.IsAssignableFrom<System.Windows.Automation.Provider.IInvokeProvider>(
                peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke));
            invoke.Invoke();
            Layout();
            Finish(vm.DayLoadTask);
            Layout();
            Assert.Equal(new DateOnly(2026, 9, 5), vm.SelectedDate);
            Assert.Contains("Selected", peer.GetItemStatus());
            Assert.Contains("Summary loaded", peer.GetItemStatus());
            Button refresh = Assert.Single(Descendants(view).OfType<Button>(), b => ReferenceEquals(b.Command, vm.RefreshCommand));
            Assert.True(refresh.Focusable);
            Assert.Contains("selected day", AutomationProperties.GetName(refresh));
            Finish(vm.RefreshCommand.ExecuteAsync(null));
            Layout();
            Assert.Same(cell, Assert.Single(Descendants(view).OfType<CalendarDayHost>(), b => ReferenceEquals(b.DataContext, cell.DataContext)));
            Assert.Contains("selected", peer.GetName());
            Assert.All(Descendants(view).OfType<ComboBox>(), c => Assert.True(c.Focusable));
            var page = (ScrollViewer)view.FindName("CalendarPageScroller");
            var horizontal = (ScrollViewer)view.FindName("CalendarScroller");
            double horizontalOffset = width < 840 ? 100 : 0;
            horizontal.ScrollToHorizontalOffset(horizontalOffset);
            Layout();
            Assert.Equal(horizontalOffset, horizontal.HorizontalOffset);
            double start = Math.Min(120, page.ScrollableHeight / 2);
            page.ScrollToVerticalOffset(start);
            Layout();
            Wheel(page, UIElement.MouseWheelEvent, -120);
            Layout();
            double step = page.VerticalOffset - start;
            Assert.True(step > 0);
            foreach (UIElement surface in new UIElement[] { cell, cell.Child, horizontal })
            {
                page.ScrollToVerticalOffset(start);
                Layout();
                MouseWheelEventArgs args = Wheel(surface, UIElement.PreviewMouseWheelEvent, -120);
                Layout();
                Assert.True(args.Handled);
                Assert.Equal(start + step, page.VerticalOffset);
                Assert.Equal(horizontalOffset, horizontal.HorizontalOffset);
                page.ScrollToVerticalOffset(start);
                Layout();
                Wheel(surface, UIElement.PreviewMouseWheelEvent, 120);
                Layout();
                Assert.Equal(Math.Max(0, start - step), page.VerticalOffset);
                Assert.Equal(horizontalOffset, horizontal.HorizontalOffset);
            }
            page.ScrollToTop();
            Layout();
            Assert.False(Wheel(cell, UIElement.PreviewMouseWheelEvent, 120).Handled);
            page.ScrollToBottom();
            Layout();
            Assert.False(Wheel(cell, UIElement.PreviewMouseWheelEvent, -120).Handled);
            var bitmap = new RenderTargetBitmap(width * dpi / 96, 600 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
            if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY") is { Length: > 0 } output)
            {
                Directory.CreateDirectory(output);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, $"calendar-refresh-{theme}-{width}-{dpi}.png"));
                encoder.Save(file);
            }
        });

        static MouseWheelEventArgs Wheel(UIElement target, RoutedEvent routedEvent, int delta)
        {
            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = routedEvent };
            target.RaiseEvent(args);
            return args;
        }
    }

    [Theory]
    [InlineData("Light", 1100, 96)]
    [InlineData("Dark", 1100, 96)]
    [InlineData("Light", 480, 240)]
    [InlineData("Dark", 480, 240)]
    public async Task FilterControlsUseSharedThemeKeyboardNamesBindingAndWrapAboveGrid(string theme, int width, int dpi)
    {
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync(journalStatusReader: new FakeDailyJournalRepository());
        await OnSta(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            var view = new CalendarView { DataContext = vm, Resources = SharedThemeResources(theme) };
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            void Layout()
            {
                view.Measure(new Size(width, 980));
                view.Arrange(new Rect(0, 0, width, 980));
                view.UpdateLayout();
            }
            Layout();
            var account = (ComboBox)view.FindName("CalendarAccountSelector");
            var currency = (ComboBox)view.FindName("CalendarCurrencySelector");
            var grid = (ScrollViewer)view.FindName("CalendarScroller");
            var refresh = (Button)view.FindName("CalendarRefreshButton");
            var today = Assert.Single(Descendants(view).OfType<Button>(), b => b.Command == vm.TodayCommand);
            Assert.Same(vm.RefreshCommand, refresh.Command);
            Assert.Same(view.Resources["PtjWorkspaceRefreshButtonStyle"], refresh.Style);
            var todayRight = today.TranslatePoint(new Point(today.ActualWidth, 0), view);
            var refreshLeft = refresh.TranslatePoint(new Point(), view);
            Assert.Equal(todayRight.Y, refreshLeft.Y, 1);
            Assert.Equal(8d, refreshLeft.X - todayRight.X, 1);
            Assert.InRange(refreshLeft.X + refresh.ActualWidth, 1, width);
            Assert.Equal("Calendar account", AutomationProperties.GetName(account));
            Assert.Equal("Calendar currency", AutomationProperties.GetName(currency));
            Assert.Same(vm.SelectedAccount, account.SelectedItem);
            Assert.Equal("All currencies", currency.SelectedItem);
            Assert.Same(view.Resources["PtjComboBoxStyle"], account.Style);
            Assert.Same(account.Style, currency.Style);
            Assert.All(new[] { account, currency }, combo =>
            {
                Assert.True(combo.Focusable);
                Assert.True(KeyboardNavigation.GetIsTabStop(combo));
                var origin = combo.TransformToAncestor(view).Transform(new Point());
                Assert.InRange(origin.X + combo.ActualWidth, 1, width);
                Assert.True(origin.Y + combo.ActualHeight <= grid.TransformToAncestor(view).Transform(new Point()).Y);
                Assert.Equal(((SolidColorBrush)view.Resources["PtjTextPrimaryBrush"]).Color, ((SolidColorBrush)combo.Foreground).Color);
            });
            double ay = account.TransformToAncestor(view).Transform(new Point()).Y;
            double cy = currency.TransformToAncestor(view).Transform(new Point()).Y;
            if (width == 480) Assert.True(cy > ay + account.ActualHeight);
            else Assert.Equal(ay, cy, 1);
            currency.SelectedItem = "EUR";
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            var frame = new System.Windows.Threading.DispatcherFrame();
            _ = vm.LoadTask.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)),
                CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            vm.LoadTask.GetAwaiter().GetResult();
            Layout();
            Assert.Equal("EUR", vm.SelectedCurrency);
            Assert.Equal("EUR", currency.SelectedItem);
            Assert.Single(vm.MonthData!.Currencies);
            Assert.All(vm.Weeks.SelectMany(w => w.Days).SelectMany(d => d.WeeklySummaries), s => Assert.Equal("EUR", s.Currency));
            var filter = (CheckBox)view.FindName("JournalFilter");
            var totals = vm.MonthlySummaries;
            var feedback = (WrapPanel)view.FindName("CalendarFeedback");
            Assert.Equal(Visibility.Collapsed, feedback.Visibility);
            filter.IsChecked = true;
            Layout();
            Assert.True(vm.OnlyDaysWithoutCompletedJournal);
            Assert.Equal(Visibility.Visible, feedback.Visibility);
            var active = Assert.Single(Descendants(grid).OfType<CalendarDayHost>(), day => day.IsEnabled);
            Assert.Equal(new DateOnly(2026, 9, 8), ((CalendarDayCell)active.DataContext).Date);
            Assert.Same(totals, vm.MonthlySummaries);
            filter.IsChecked = false;
            Layout();
            Assert.All(Descendants(grid).OfType<CalendarDayHost>(), day => Assert.True(day.IsEnabled));
            if (width < 840) Assert.True(grid.ScrollableWidth > 0);
            var bitmap = new RenderTargetBitmap(width * dpi / 96, 980 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
            if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY") is { Length: > 0 } output)
            {
                Directory.CreateDirectory(output);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, $"calendar-filters-{theme}-{width}-{dpi}.png"));
                encoder.Save(file);
            }
        });
    }

    [Theory]
    [InlineData("Light", 1100, 96, Key.Enter)]
    [InlineData("Dark", 1100, 96, Key.Space)]
    [InlineData("Light", 480, 240, Key.Space)]
    [InlineData("Dark", 480, 240, Key.Enter)]
    public async Task DaySelectionByKeyboardAndMouseRendersResponsiveDetailsAndExactViewTargets(string theme, int width, int dpi, Key key)
    {
        var reader = new FakeTradingCalendarDayReader
        {
            Handler = (q, ct) => Task.FromResult(TradingCalendarDayDetails.Create(q.Date,
                q.Date == new DateOnly(2026, 8, 31) ? [] :
                [CalendarDayDetailsTests.Row(q.Date, -285m, null), CalendarDayDetailsTests.Row(q.Date, 10m, 9m) with { Currency = "EUR" }], ct))
        };
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync(reader);
        await OnSta(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            var view = new CalendarView { DataContext = vm };
            view.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"/PersonalTradingJournal.Desktop;component/Resources/Themes/{theme}Theme.xaml", UriKind.Relative),
            });
            foreach (string name in new[] { "PtjButtonStyle", "PtjIconButtonStyle", "PtjSecondaryButtonStyle" })
                view.Resources[name] = new Style(typeof(Button));
            foreach (string name in new[] { "PtjSectionTitleTextStyle", "PtjCaptionTextStyle", "PtjBodyTextStyle" })
                view.Resources[name] = new Style(typeof(TextBlock));
            view.Resources["PtjComboBoxStyle"] = new Style(typeof(ComboBox));
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            void Layout()
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                view.Measure(new Size(width, 980));
                view.Arrange(new Rect(0, 0, width, 980));
                view.UpdateLayout();
            }
            void FinishLoad()
            {
                var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                var frame = new System.Windows.Threading.DispatcherFrame();
                _ = vm.DayLoadTask.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)),
                    CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                vm.DayLoadTask.GetAwaiter().GetResult();
            }
            Layout();
            Border Cell(int month, int day) => Assert.Single(Descendants(view).OfType<Border>(), b => b.Focusable &&
                b.DataContext is CalendarDayCell cell && cell.Date == new DateOnly(2026, month, day));
            Border saturday = Cell(9, 5);
            Assert.True(KeyboardNavigation.GetIsTabStop(saturday));
            Assert.Contains("Enter or Space", AutomationProperties.GetHelpText(saturday));
            var keyEvent = new KeyEventArgs(Keyboard.PrimaryDevice, new TestPresentationSource(view), 0, key)
                { RoutedEvent = Keyboard.KeyDownEvent };
            saturday.RaiseEvent(keyEvent);
            Assert.True(keyEvent.Handled);
            FinishLoad();
            Layout();
            Assert.Equal(new DateOnly(2026, 9, 5), vm.SelectedDate);
            Assert.True(((CalendarDayCell)saturday.DataContext).IsSelected);
            Assert.Null(view.FindName("DayDetailsPanel"));
            var panel = new CalendarDayDetailsView { DataContext = vm, Resources = SharedThemeResources(theme) };
            panel.Measure(new Size(width, 650));
            panel.Arrange(new Rect(0, 0, width, 650));
            panel.UpdateLayout();
            Assert.Equal(Visibility.Visible, panel.Visibility);
            Assert.True(panel.ActualWidth <= width);
            AssertDayChrome();
            Assert.Contains(Descendants(panel).OfType<TextBlock>(), t => t.Text == "Estimated");
            Assert.Equal(new decimal?[] { 9m, -285m }, vm.DaySummaries.OrderBy(summary => summary.Currency).Select(summary => summary.Amount));
            foreach (var summary in vm.DaySummaries)
                Assert.Contains(Descendants(panel).OfType<TextBlock>(), t => t.Text == summary.AmountText);
            Assert.Equal(new decimal?[] { 9m, -285m }, Descendants(panel).OfType<DayPerformanceChart>()
                .OrderBy(chart => chart.Series!.Currency).Select(chart => Assert.Single(chart.Series!.Points).Value));
            var trades = (ItemsControl)panel.FindName("DayTradesList");
            Assert.Equal(vm.DayTrades, trades.Items.Cast<CalendarTradePresentation>());
            Assert.Equal(9, ((Grid)panel.FindName("DayTradesHeader")).ColumnDefinitions.Count);
            Button[] views = Descendants(panel).OfType<Button>().Where(b => b.Content?.ToString() == "View").ToArray();
            Assert.Equal(2, views.Length);
            Assert.All(views, b =>
            {
                Assert.Same(vm.ViewTradeCommand, b.Command);
                Assert.Contains(vm.DayTrades, row => ReferenceEquals(row.Trade, b.CommandParameter));
                Assert.True(KeyboardNavigation.GetIsTabStop(b));
                Assert.True(b.ActualWidth >= 48);
            });
            var scroller = (ScrollViewer)panel.FindName("DayContentScroller");
            ScrollViewer table = Assert.Single(Descendants(panel).OfType<ScrollViewer>(), s =>
                NestedTableWheelRouting.GetForwardVerticalWheel(s) && s.Content is StackPanel);
            foreach (UIElement surface in new UIElement[] { views[0], table,
                Descendants(panel).OfType<Border>().First(b => b.Tag is CalendarDayPerformancePoint) })
            {
                scroller.ScrollToTop();
                panel.UpdateLayout();
                var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
                    { RoutedEvent = UIElement.PreviewMouseWheelEvent };
                surface.RaiseEvent(wheel);
                Assert.True(wheel.Handled);
                panel.UpdateLayout();
                Assert.True(scroller.VerticalOffset > 0);
                Assert.Equal(0, table.VerticalOffset);
            }
            if (table.ScrollableWidth > 0)
            {
                table.ScrollToHorizontalOffset(100);
                panel.UpdateLayout();
                Assert.True(table.HorizontalOffset > 0);
            }
            scroller.ScrollToBottom();
            panel.UpdateLayout();
            Assert.True(scroller.VerticalOffset > 0);
            SaveRender("populated");
            if (table.ScrollableWidth > 0) SaveRender("populated-actions", showActions: true);

            void AssertDayChrome()
            {
                Assert.Contains(Descendants(panel).OfType<TextBlock>(), t => t.Text == vm.SelectedDateLabel);
                var scope = (TextBlock)panel.FindName("DayScopeLabel");
                Assert.Contains(vm.SelectedAccount.Name, scope.Text);
                Assert.Contains(vm.SelectedCurrency, scope.Text);
                Assert.Contains("Local time", scope.Text);
                Assert.Contains(Descendants(panel).OfType<TextBlock>(), t => t.Text == "Day Journal");
                Assert.DoesNotContain(Descendants(panel).OfType<TextBlock>(), t => t.Text == "Day Performance" || t.Text == vm.DayTradeCountText);
                Assert.DoesNotContain(Descendants(panel).OfType<Button>(), button => Equals(button.Content, "Retry") ||
                    button.Content is string label && label.StartsWith("Assess day Rules", StringComparison.Ordinal));
                Assert.Equal(Visibility.Collapsed, ((WrapPanel)panel.FindName("DayReadFeedback")).Visibility);
            }

            void SaveRender(string scenario, bool showActions = false)
            {
                if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY") is not { Length: > 0 } output) return;
                const int height = 1060;
                panel.Measure(new Size(width, height));
                panel.Arrange(new Rect(0, 0, width, height));
                panel.UpdateLayout();
                scroller.ScrollToTop();
                if (showActions) table.ScrollToRightEnd();
                else table.ScrollToLeftEnd();
                panel.UpdateLayout();
                var bitmap = new RenderTargetBitmap(width * dpi / 96, height * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                bitmap.Render(panel);
                Directory.CreateDirectory(output);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, $"calendar-day-{theme}-{width}-{dpi}-{scenario}.png"));
                encoder.Save(file);
            }

            Border adjacent = Cell(8, 31);
            var mouse = CalendarDayModalTests.ClickDate(adjacent.Child); // Bubble from the cell body.
            Assert.True(mouse.Handled);
            FinishLoad();
            Layout();
            Assert.Equal(new DateOnly(2026, 8, 31), vm.SelectedDate);
            Assert.False(((CalendarDayCell)saturday.DataContext).IsSelected);
            Assert.Equal(2, reader.Calls.Count);
            panel.UpdateLayout();
            AssertDayChrome();
            Assert.Empty(vm.DaySummaries);
            Assert.Empty(trades.Items);
            Assert.Empty(Descendants(panel).OfType<DayPerformanceChart>());
            var emptyMessage = Assert.Single(Descendants(panel).OfType<TextBlock>(), element => element.Text.StartsWith("No closed Trades", StringComparison.Ordinal));
            Assert.Equal("No closed Trades match this trading date, account and currency.", emptyMessage.Text);
            Assert.Equal(Visibility.Visible, emptyMessage.Visibility);
            Assert.True(emptyMessage.ActualHeight > 0);
            Assert.Equal(Visibility.Collapsed, table.Visibility);
            Assert.Equal(Visibility.Visible, ((Button)panel.FindName("DayJournalAction")).Visibility);
            SaveRender("empty");

            TextBlock weekLabel = Assert.Single(Descendants(saturday).OfType<TextBlock>(), t => t.Text == "Week 1");
            var weeklyClick = CalendarDayModalTests.ClickDate(weekLabel);
            FinishLoad();
            Layout();
            Assert.True(weeklyClick.Handled);
            Assert.Equal(new DateOnly(2026, 9, 5), vm.SelectedDate);
            TextBlock dailyAmount = Assert.Single(Descendants(Cell(9, 4)).OfType<TextBlock>(),
                t => t.DataContext is CalendarPnlSummary s && t.Text == s.AmountText);
            var amountClick = CalendarDayModalTests.ClickDate(dailyAmount);
            FinishLoad();
            Layout();
            Assert.True(amountClick.Handled);
            Assert.Equal(new DateOnly(2026, 9, 4), vm.SelectedDate);
            Assert.Equal(4, reader.Calls.Count);
        });
    }

    [Theory]
    [InlineData("Light", 1100, 96)]
    [InlineData("Dark", 1100, 96)]
    [InlineData("Light", 640, 240)]
    [InlineData("Dark", 640, 240)]
    public async Task PopulatedGridRendersSignsAndCenteredWeeklyOnlySaturdayAcrossThemes(string theme, int width, int dpi)
    {
        var eveningClose = new DateTimeOffset(2026, 9, 23, 22, 12, 0, TimeSpan.Zero);
        CalendarViewModel vm = await CalendarSummaryFixture.CreateAsync(additionalFact: new(Guid.NewGuid(),
            PersonalTradingJournal.Domain.Trades.TradeStatus.Closed, eveningClose.AddHours(-1), eveningClose,
            "USD", null, 12m, 0m, 12m));
        await OnSta(() =>
        {
            var view = new CalendarView { DataContext = vm };
            view.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"/PersonalTradingJournal.Desktop;component/Resources/Themes/{theme}Theme.xaml", UriKind.Relative),
            });
            foreach (string key in new[] { "PtjButtonStyle", "PtjIconButtonStyle", "PtjSecondaryButtonStyle" })
                view.Resources[key] = new Style(typeof(Button));
            foreach (string key in new[] { "PtjSectionTitleTextStyle", "PtjCaptionTextStyle", "PtjBodyTextStyle" })
                view.Resources[key] = new Style(typeof(TextBlock));
            view.Resources["PtjComboBoxStyle"] = new Style(typeof(ComboBox));
            view.SetResourceReference(Control.BackgroundProperty, "PtjBackgroundBrush");
            view.Measure(new Size(width, 980));
            view.Arrange(new Rect(0, 0, width, 980));
            view.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width * dpi / 96, 980 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
            if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_RENDER_DIRECTORY") is { Length: > 0 } output)
            {
                Directory.CreateDirectory(output);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, $"calendar-{theme}-{width}-{dpi}.png"));
                encoder.Save(file);
            }

            Border Cell(int month, int day) => Assert.Single(Descendants(view).OfType<Border>(), b => b.Focusable &&
                b.DataContext is CalendarDayCell c && c.Date == new DateOnly(2026, month, day));
            Color Brush(string key) => ((SolidColorBrush)view.Resources[key]).Color;
            Assert.Equal(Brush("PtjSuccessSurfaceBrush"), ((SolidColorBrush)Cell(9, 1).Background).Color);
            Assert.Equal(Brush("PtjDangerSurfaceBrush"), ((SolidColorBrush)Cell(9, 2).Background).Color);
            Assert.Equal(Brush("PtjSurfaceBrush"), ((SolidColorBrush)Cell(9, 3).Background).Color);
            Assert.Equal(Brush("PtjCalendarAdjacentBrush"), ((SolidColorBrush)Cell(8, 31).Background).Color);
            Assert.Equal(Brush("PtjSurfaceBrush"), ((SolidColorBrush)Cell(9, 5).Background).Color);
            Assert.Equal(Brush("PtjBorderBrush"), ((SolidColorBrush)Cell(9, 9).BorderBrush).Color);
            Assert.Equal(1d, Cell(9, 9).Opacity);
            Assert.Empty(((CalendarDayCell)Cell(9, 23).DataContext).DailySummaries);
            Assert.Contains(Descendants(Cell(9, 24)).OfType<TextBlock>(), t => t.Text == "12.00 USD");
            foreach (TextBlock amount in Descendants(view).OfType<TextBlock>().Where(t =>
                         t.DataContext is CalendarPnlSummary summary && t.Text == summary.AmountText))
            {
                var summary = (CalendarPnlSummary)amount.DataContext;
                string key = summary.Amount > 0 ? "PtjSuccessBrush" : summary.Amount < 0 ? "PtjDangerBrush" : "PtjTextPrimaryBrush";
                Assert.Equal(Brush(key), ((SolidColorBrush)amount.Foreground).Color);
                Assert.Equal(TextWrapping.Wrap, amount.TextWrapping);
                Assert.True(amount.ActualHeight > 0);
            }
            Border saturday = Cell(9, 5);
            Border weekly = Assert.Single(Descendants(saturday).OfType<Border>(),
                b => AutomationProperties.GetName(b) == "Weekly summary area");
            ItemsControl dailyItems = Assert.Single(Descendants(saturday).OfType<ItemsControl>(),
                i => ReferenceEquals(i.ItemsSource, ((CalendarDayCell)saturday.DataContext).DailySummaries));
            Assert.Equal(Visibility.Collapsed, ((StackPanel)VisualTreeHelper.GetParent(dailyItems)).Visibility);
            Assert.Equal(0d, weekly.BorderThickness.Top);
            Assert.InRange(Math.Abs(weekly.TransformToAncestor(saturday).Transform(new Point(0, weekly.ActualHeight / 2)).Y
                - saturday.ActualHeight / 2), 0, 21);
            Assert.Contains(Descendants(saturday).OfType<TextBlock>(), t => t.Text == "Week 1");
            Assert.Contains(Descendants(weekly).OfType<TextBlock>(), t => t.Text == "-205.00 USD");
            Assert.Contains(Descendants(weekly).OfType<TextBlock>(), t => t.Text == "7 Trades");
            Border quietSaturday = Cell(9, 12);
            Border quietWeek = Assert.Single(Descendants(quietSaturday).OfType<Border>(),
                b => AutomationProperties.GetName(b) == "Weekly summary area");
            Assert.InRange(Math.Abs(quietWeek.TransformToAncestor(quietSaturday).Transform(new Point(0, quietWeek.ActualHeight / 2)).Y
                - quietSaturday.ActualHeight / 2), 0, 21);
            Assert.Contains(Descendants(quietWeek).OfType<TextBlock>(), t => t.Text == "Week 2");
            Assert.Contains(Descendants(quietWeek).OfType<TextBlock>(), t => t.Text == "3 Trades");
            Assert.Contains(Descendants(Cell(9, 7)).OfType<TextBlock>(), t => t.Text == "— USD");
            Assert.Contains(Descendants(Cell(9, 3)).OfType<TextBlock>(), t => t.Text == "1 Trade");
            Assert.DoesNotContain(Descendants(Cell(9, 10)).OfType<TextBlock>(), t => t.DataContext is CalendarPnlSummary);
            Assert.Equal(2, Descendants(Cell(9, 8)).OfType<TextBlock>().Count(t =>
                t.DataContext is CalendarPnlSummary s && t.Text == s.AmountText));
            var scroll = (ScrollViewer)view.FindName("CalendarScroller");
            if (width < 840) Assert.True(scroll.ScrollableWidth > 0);
        });
    }

    [Theory]
    [InlineData("Dark", 2021, 2, 4, 960, 96)]
    [InlineData("Light", 2026, 9, 5, 960, 96)]
    [InlineData("Dark", 2026, 8, 6, 640, 240)]
    [InlineData("Light", 2026, 8, 6, 640, 240)]
    public async Task CompiledGridKeepsSevenAlignedColumnsAndFocusableDaysAcrossThemesAndSizes(
        string theme, int year, int month, int rows, int width, int dpi)
    {
        await OnSta(() =>
        {
                CalendarViewModel vm;
                using (CalendarStaTest.Phase($"ViewModel construction: {theme}/{year}-{month}/{width}/{dpi}"))
                    vm = new CalendarViewModel(new EmptyReader(), new FixedClock(new(2026, 9, 9, 12, 0, 0, TimeSpan.Zero)), new FakeTradingCalendarDayReader(), new FakeTradingAccountReader());
                using (CalendarStaTest.Phase("ViewModel month navigation"))
                {
                    int distance = year * 12 + month - (vm.SelectedMonth.Year * 12 + vm.SelectedMonth.Month);
                    for (int step = 0; step < Math.Abs(distance); step++)
                    {
                        DateOnly previous = vm.SelectedMonth;
                        var command = distance > 0 ? vm.NextCommand : vm.PreviousCommand;
                        Assert.True(command.CanExecute(null));
                        command.Execute(null);
                        Assert.Equal(previous.AddMonths(Math.Sign(distance)), vm.SelectedMonth);
                    }
                    Assert.Equal(new DateOnly(year, month, 1), vm.SelectedMonth);
                }
                CalendarView view;
                using (CalendarStaTest.Phase("CalendarView construction")) view = new CalendarView();
                using (CalendarStaTest.Phase("CalendarView DataContext assignment")) view.DataContext = vm;
                foreach (string file in new[] { $"Themes/{theme}Theme" })
                using (CalendarStaTest.Phase("pack resource loading: " + file))
                    view.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri($"/PersonalTradingJournal.Desktop;component/Resources/{file}.xaml", UriKind.Relative),
                    });
                using (CalendarStaTest.Phase("detached control style assignment"))
                {
                    foreach (string key in new[] { "PtjButtonStyle", "PtjIconButtonStyle", "PtjSecondaryButtonStyle" })
                        view.Resources[key] = new Style(typeof(Button));
                    foreach (string key in new[] { "PtjSectionTitleTextStyle", "PtjCaptionTextStyle", "PtjBodyTextStyle" })
                        view.Resources[key] = new Style(typeof(TextBlock));
                    view.Resources["PtjComboBoxStyle"] = new Style(typeof(ComboBox));
                }
                using (CalendarStaTest.Phase("Measure")) view.Measure(new Size(width, 760));
                using (CalendarStaTest.Phase("Arrange")) view.Arrange(new Rect(0, 0, width, 760));
                using (CalendarStaTest.Phase("UpdateLayout")) view.UpdateLayout();
                RenderTargetBitmap bitmap;
                using (CalendarStaTest.Phase($"RenderTargetBitmap construction: {width * dpi / 96}x{760 * dpi / 96}, {dpi} DPI"))
                    bitmap = new RenderTargetBitmap(width * dpi / 96, 760 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                using (CalendarStaTest.Phase("RenderTargetBitmap.Render")) bitmap.Render(view);

                using var assertions = CalendarStaTest.Phase("layout assertions");
                var dayCells = Descendants(view).OfType<Border>()
                    .Where(b => b.DataContext is CalendarDayCell && b.Focusable)
                    .ToArray();
                Assert.Equal(rows * 7, dayCells.Length);
                Assert.All(dayCells, cell =>
                {
                    Assert.True(cell.Focusable);
                    Assert.True(KeyboardNavigation.GetIsTabStop(cell));
                    Assert.True(cell.ActualWidth >= 90);
                    Assert.True(cell.ActualHeight >= 112);
                });
                var columns = Descendants(view).OfType<UniformGrid>().ToArray();
                Assert.Equal(rows + 1, columns.Length); // One weekday header and one grid per week.
                Assert.All(columns, column => Assert.Equal(7, column.Columns));
                Assert.All(columns.Skip(1), column => Assert.Equal(columns[0].ActualWidth, column.ActualWidth, 1));
                var saturdayAreas = Descendants(view).OfType<Border>()
                    .Where(b => AutomationProperties.GetName(b) == "Weekly summary area" && b.Visibility == Visibility.Visible)
                    .ToArray();
                Assert.Equal(rows, saturdayAreas.Length);
                Assert.All(saturdayAreas, area => Assert.True(area.ActualHeight > 0));
                if (dayCells.Any(cell => ((CalendarDayCell)cell.DataContext).IsToday))
                {
                    Border today = Assert.Single(dayCells, cell => ((CalendarDayCell)cell.DataContext).IsToday);
                    Assert.Equal(((SolidColorBrush)view.Resources["PtjBorderBrush"]).Color,
                        ((SolidColorBrush)today.BorderBrush).Color);
                }
                var scroller = Assert.IsType<ScrollViewer>(view.FindName("CalendarScroller"));
                if (width < 700) Assert.True(scroller.ExtentWidth > scroller.ViewportWidth);
                Assert.Equal("Previous calendar month", AutomationProperties.GetName(
                    Assert.Single(Descendants(view).OfType<Button>(), b => AutomationProperties.GetName(b) == "Previous calendar month")));
                Assert.Contains(Descendants(view).OfType<TextBlock>(), t => t.Text == "Saturday");
        });
    }

    // The native child has one process-owned STA, like the application's UI thread.
    // Its unchanged styles may be shared by windows; never share WPF resources across
    // dispatchers or cache them for the grid/other tests that tear down their STA.
    [ThreadStatic] private static Dictionary<string, ResourceDictionary>? _nativeThemeResources;

    internal static ResourceDictionary SharedThemeResources(string theme)
    {
        if (Environment.GetEnvironmentVariable("PTJ_CALENDAR_MODAL_TEST_HOST") != "1")
            return LoadThemeResources(theme);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("Native theme resources require their owning STA.");
        _nativeThemeResources ??= new(StringComparer.Ordinal);
        if (!_nativeThemeResources.TryGetValue(theme, out var resources))
            _nativeThemeResources.Add(theme, resources = LoadThemeResources(theme));
        return resources;
    }

    private static ResourceDictionary LoadThemeResources(string theme)
    {
        using var timing = CalendarStaTest.Timing("theme resource loading");
        // Detached component hosts have no Application.Resources: flatten the unchanged shared
        // declarations so Popup templates resolve them without cross-thread global resources.
        DirectoryInfo? repository = new(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "PersonalTradingJournal.sln"))) repository = repository.Parent;
        string resourcePath = Path.Combine(repository!.FullName, "src/PersonalTradingJournal.Desktop/Resources");
        var declarations = new[] { $"Themes/{theme}Theme", "Typography", "Spacing", "Icons", "Controls" }
            .Select(file => System.Xml.Linq.XDocument.Load(Path.Combine(resourcePath, file + ".xaml")).Root!).ToArray();
        var combined = new System.Xml.Linq.XElement(declarations[^1]);
        combined.RemoveNodes();
        foreach (var declaration in declarations) combined.Add(declaration.Elements());
        combined.Add(System.Xml.Linq.XDocument.Load(Path.Combine(resourcePath, "../Views/Trades/TradeEntryForm.xaml")).Root!.Elements());
        combined.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "system", "clr-namespace:System;assembly=System.Runtime");
        combined.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "trades", "clr-namespace:PersonalTradingJournal.Desktop.Views.Trades");
        foreach (string prefix in new[] { "converters", "validation", "trades" })
        {
            var attribute = combined.Attribute(System.Xml.Linq.XNamespace.Xmlns + prefix)!;
            string oldNamespace = attribute.Value;
            attribute.Value += ";assembly=PersonalTradingJournal.Desktop";
            foreach (var element in combined.Descendants().Where(e => e.Name.NamespaceName == oldNamespace))
                element.Name = System.Xml.Linq.XNamespace.Get(attribute.Value) + element.Name.LocalName;
            foreach (var attached in combined.Descendants().SelectMany(e => e.Attributes()).Where(a => a.Name.NamespaceName == oldNamespace).ToArray())
            {
                attached.Parent!.SetAttributeValue(System.Xml.Linq.XNamespace.Get(attribute.Value) + attached.Name.LocalName, attached.Value);
                attached.Remove();
            }
        }
        return (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(combined.ToString());
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (DependencyObject nested in Descendants(child)) yield return nested;
        }
    }

    private static readonly Lazy<Task> LayoutHost = new(() => IsolatedTestProcess.RunSuiteAsync(
        typeof(CalendarViewLayoutTests), "calendar-grid", "PTJ_CALENDAR_LAYOUT_TEST_HOST",
        TimeSpan.FromMinutes(2), caseHangTimeout: TimeSpan.FromSeconds(30)));

    private static Task OnSta(Action action, [System.Runtime.CompilerServices.CallerMemberName] string scenario = "") =>
        Environment.GetEnvironmentVariable("PTJ_CALENDAR_LAYOUT_TEST_HOST") == "1"
            ? CalendarStaTest.RunAsync(action, scenario)
            : LayoutHost.Value;

    private sealed class EmptyReader : ITradingCalendarReader
    {
        public Task<TradingCalendarMonth> GetAsync(TradingCalendarQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TradingCalendarMonth(query.MonthStart, query.GridStart, query.GridEnd, [], []));
    }

    private sealed class FixedClock(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }

    private sealed class TestPresentationSource(Visual visual) : PresentationSource
    {
        public override Visual RootVisual { get; set; } = visual;
        public override bool IsDisposed => false;
        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }
}
