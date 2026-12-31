using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.DailyReview;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.PeriodReviews;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Domain.Rules;
using System.Text.Json.Nodes;

namespace PersonalTradingJournal.Desktop.Tests.PeriodReviews;

public sealed class PeriodViewTests
{
    private static readonly Lazy<Task> Host = new(() => IsolatedTestProcess.RunSuiteAsync(typeof(PeriodViewTests),
        "period-review-layout", "PTJ_PERIOD_REVIEW_HOST", TimeSpan.FromMinutes(2), caseHangTimeout: TimeSpan.FromSeconds(30)));
    [Theory]
    [InlineData("Light", 964, 672, 120, ReviewPeriodKind.Month)]
    [InlineData("Dark", 964, 672, 120, ReviewPeriodKind.Week)]
    [InlineData("Dark", 684, 522, 144, ReviewPeriodKind.Month)]
    [InlineData("Light", 684, 522, 144, ReviewPeriodKind.Week)]
    public async Task OverviewIncludesFocusAndSavedAnalysis(string theme, int width, int height, int dpi, ReviewPeriodKind kind)
    {
        if (Environment.GetEnvironmentVariable("PTJ_PERIOD_REVIEW_HOST") != "1") { await Host.Value; return; }
        var goals = new PeriodOverviewTests.Goals();
        var f = new PeriodFixture(kind, new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero), goals, new ManualReviewWorkspaceTests.Store());
        var vm = f.Vm;
        vm.SelectedDate = new(2026, 11, 19);
        goals.Values[vm.Query!] = new("Record the reason for every stop adjustment.", 1);
        var pair = PeriodOverviewTests.Example(vm.Query!, duplicateName: false);
        f.Reader.Handler = (_, _) => Task.FromResult(new PeriodComparisonEvidenceResult(PeriodEvidenceStatus.Ready, pair, null));
        var packet = PeriodCoachingPacketBuilder.Build(pair).Packet!;
        var reply = PeriodFixture.ProviderFake.Json(packet)
            .Replace("Synthetic interpretation. Verify against the recorded evidence; no adherence is inferred.",
                kind == ReviewPeriodKind.Week ? "You marked an early entry on 3 of 12 closed trades."
                : "Early entries fell from 25% of closed trades in October to 16% in November.")
            .Replace("Review one entry", "Record the entry signal for your next five trades.");
        var response = PeriodCoachingResponseValidator.Validate(reply, packet).Response;
        f.Store.Items.Add(PeriodReviewSnapshot.Create(new(PeriodCoachingStatus.Success, response, packet,
            new("Fake", "synthetic", "client"), ""), vm.Query!.BeforeUtc.AddHours(9)).Review);
        await vm.ActivateAsync();
        Assert.True(vm.Insight?.CanSwitch);
        await CalendarStaTest.RunAsync(() =>
        {
            var app = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
            var view = new PeriodReviewView { DataContext = vm };
            var root = new Border { Child = view };
            root.SetResourceReference(Border.BackgroundProperty, "PtjBackgroundBrush");
            void Layout() { root.Measure(new(width, height)); root.Arrange(new(0, 0, width, height)); root.UpdateLayout(); Flush(); }
            Layout();
            var scroll = (ScrollViewer)view.FindName("PeriodScroll");
            var goal = (TextBox)view.FindName("GoalField");
            Assert.Equal(0, scroll.ScrollableWidth);
            Assert.Equal(vm.GoalText, goal.Text);
            Assert.Equal(500, goal.MaxLength);
            Assert.True(goal.IsEnabled && goal.Focusable && goal.IsTabStop);
            Assert.Equal(vm.GoalHeading, AutomationProperties.GetName(goal));
            Assert.Single(Descendants(view).OfType<ReviewInsightView>());
            Render(root, theme, width, dpi, kind.ToString(), height);
            if (width >= 960) Assert.Equal(0, scroll.ScrollableHeight);
            var focus = (Border)view.FindName("CurrentFocusCard");
            Assert.Equal(Visibility.Collapsed, focus.Visibility);
            const string reminder = "Write down the entry signal before every trade, even on busy days.";
            goals.Values[PeriodComparisonEvidence.PreviousQuery(vm.Query!)] = new(reminder, 1);
            WaitForUi(vm.RefreshCommand.ExecuteAsync(null));
            Layout();
            Assert.Equal(Visibility.Visible, focus.Visibility);
            var heading = kind == ReviewPeriodKind.Week ? "This week’s focus" : "This month’s focus";
            Assert.Contains(Descendants(focus).OfType<TextBlock>(), t => t.Text == heading);
            var text = Assert.Single(Descendants(focus).OfType<TextBlock>(), t => t.Text == reminder);
            Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
            Assert.Equal("Record the reason for every stop adjustment.", goal.Text);
            Assert.Equal(0, scroll.ScrollableWidth);
            Render(root, theme, width, dpi, kind + "-focus", height);
            var tile = (Button)view.FindName("ClosedTradesTile");
            Assert.True(focus.TranslatePoint(new(0, focus.ActualHeight), view).Y <= tile.TranslatePoint(new(0, 0), view).Y);
            Assert.Same(vm.OpenTradesCommand, tile.Command);
            Assert.Same(vm.Current!.Overview.Closed, tile.CommandParameter);
            Assert.True(tile.IsEnabled && tile.IsTabStop);
            Assert.Contains("Closed trades", AutomationProperties.GetName(tile));
            Assert.Equal(((Grid)tile.Parent).ActualHeight, tile.ActualHeight);
            Assert.Contains(Descendants(tile).OfType<TextBlock>(), t => t.Text == "Closed trades");
            foreach (var corner in new[] { new Point(5, 5), new Point(tile.ActualWidth - 5, tile.ActualHeight - 5) })
            {
                // The detached render host has no native input source. Hit-test the actual tile geometry.
                var hit = VisualTreeHelper.HitTest(view, tile.TranslatePoint(corner, view))?.VisualHit;
                Assert.True(hit == tile || hit is not null && tile.IsAncestorOf(hit));
            }
            var hover = (DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            var normal = tile.Background;
            tile.SetValue(hover, true); Layout();
            Assert.NotSame(normal, tile.Background);
            Assert.Same(app.Resources["PtjOverflowHoverBrush"], tile.Background);
            Render(root, theme, width, dpi, kind + "-trades-hover", height);
            tile.SetValue(hover, false); Layout();
            Assert.Same(normal, tile.Background);
            var clicked = false;
            vm.OpenTradesAsync = context =>
            {
                clicked = true;
                Assert.Equal(vm.Current.Overview.Closed.Ids, context.Cohort.TradeIds);
                return Task.CompletedTask;
            };
            WaitForUi(vm.OpenTradesCommand.ExecuteAsync(tile.CommandParameter));
            Assert.True(clicked);
            Assert.Null(vm.Message);
            vm.Insight!.JournalCommand.Execute(null);
            Layout();
            Assert.True(vm.Insight.ShowJournal);
            Assert.Contains(Descendants(view).OfType<TextBlock>(), t => t.Text == "Wait for confirmation");
            var tabs = (TabControl)view.FindName("DetailTabs");
            Assert.Equal(Visibility.Collapsed, tabs.Visibility);
            var details = (Expander)view.FindName("Details");
            var toggle = (System.Windows.Controls.Primitives.ToggleButton)details.Template.FindName("HeaderSite", details);
            var chevron = (System.Windows.Shapes.Path)toggle.Template.FindName("Chevron", toggle);
            Assert.True(chevron.RenderTransform.Value.IsIdentity);
            toggle.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
            Layout(); scroll.ScrollToEnd(); Layout();
            Assert.True(details.IsExpanded);
            Assert.Equal(90, Assert.IsType<RotateTransform>(chevron.RenderTransform).Angle);
            Assert.Equal(Visibility.Visible, tabs.Visibility);
            Assert.Equal(new[] { "Results", "Rules", "Plans" }, tabs.Items.Cast<TabItem>().Select(t => t.Header.ToString()));
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.Contains(Descendants(tabs).OfType<TextBlock>(), t => t.Text == "Win rate");
            Assert.Contains(Descendants(tabs).OfType<TextBlock>(), t => t.Text == Assert.Single(vm.Current.Results.Rows).NetLabel);
            Assert.Equal(0, scroll.ScrollableWidth);
            Render(root, theme, width, dpi, kind + "-results", height);
            tabs.SelectedIndex = 1; Layout();
            Assert.Equal(1, vm.Topic);
            Assert.Single(Descendants(tabs).OfType<PeriodRuleTableView>());
            tabs.SelectedIndex = 2; Layout();
            Assert.Equal(2, vm.Topic);
            Assert.Single(Descendants(tabs).OfType<PeriodPlanTableView>());
            details.IsExpanded = false; Layout();
            Assert.True(chevron.RenderTransform.Value.IsIdentity);
            Assert.Equal(Visibility.Collapsed, tabs.Visibility);
            vm.Deactivate(); view.DataContext = null; root.Child = null;
        }, shutdownDispatcher: false);
    }

    [Theory] [InlineData("Light", 1100, 96)] [InlineData("Dark", 1100, 96)] [InlineData("Light", 480, 240)] [InlineData("Dark", 480, 240)]
    public async Task BoundReportCardsWrapScrollAndKeepActionsAccessible(string theme, int width, int dpi)
    {
        if (Environment.GetEnvironmentVariable("PTJ_PERIOD_REVIEW_HOST") != "1") { await Host.Value; return; }
        var f = new PeriodFixture(now: new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero));
        f.Reader.Handler = (query, _) =>
        {
            var pair = PeriodFixture.Pair(query);
            var rules = Enumerable.Range(1, 5).Select(i =>
                TradingRuleRevision.Create(Guid.NewGuid(), new($"Pending rule {i}"), pair.Previous.Query.FromUtc)).ToArray();
            return Task.FromResult(new PeriodComparisonEvidenceResult(PeriodEvidenceStatus.Ready, pair with
            {
                Previous = pair.Previous with { ApplicableRules = rules },
                Current = pair.Current with { ApplicableRules = rules }
            }, null));
        };
        f.Provider.Handler = (p, _) =>
        {
            var reply = PeriodFixture.ProviderFake.Success(p); var json = JsonNode.Parse(reply.ResponseJson!)!;
            foreach (var name in new[] { "strengths", "areasForImprovement" })
            {
                var finding = json[name]!["findings"]![0]!;
                bool strength = name == "strengths";
                finding["text"] = strength ? "All three accounts finished the week in profit. Net results ranged from USD 205.70 to USD 368.80."
                    : "One account closed 18 trades in a single session. Check what prompted those entries.";
                var second = finding.DeepClone();
                second["text"] = strength ? "The largest loss fell from USD 310 to USD 125."
                    : "Only two of five sessions had a plan ready before entry.";
                var third = finding.DeepClone(); third["text"] = "Net coverage needs attention. Missing costs remain unknown and must not be read as zero.";
                json[name]!["findings"]!.AsArray().Add(second); json[name]!["findings"]!.AsArray().Add(third);
            }
            json["mistakesObserved"]!["findings"]![0]!["text"] = "No repeated mistake was tagged. Untagged trades may still contain mistakes.";
            json["progressVersusPreviousPeriod"]!["findings"]![0]!["text"] = "The win rate rose from 52% to 61%.";
            var step = json["actionPlan"]!["steps"]![0]!;
            step["action"] = "Log the reason for each entry.";
            step["measure"] = "One note per trade";
            step["timeframe"] = "Next session";
            return Task.FromResult(reply with { ResponseJson = json.ToJsonString() });
        };
        await f.Vm.ActivateAsync(); await f.Vm.GenerateCommand.ExecuteAsync(null); Assert.NotNull(f.Vm.Report);
        for (int i = 1; i <= 8; i++)
        {
            var other = PeriodFixture.Saved(i == 2 ? new(ReviewPeriodKind.Month, new(2026, 11, 1)) :
                new(ReviewPeriodKind.Week, f.Vm.Query!.FirstDate.AddDays(-7 * i)));
            f.Store.Items.Add(other with { Summary = other.Summary with { GeneratedAtUtc = other.Summary.BeforeUtc } });
        }
        var before = new PeriodFixture(); await before.Vm.ActivateAsync();
        var failed = new PeriodFixture(); await failed.Vm.ActivateAsync();
        failed.Provider.Handler = (_, _) => Task.FromResult(new CoachingProviderReply(CoachingGenerationStatus.InputTooLarge, null,
            new("Groq", "synthetic", "client", InputBudget: new(500, 626, 6000, 83, 721, 512, 6800, 1000))));
        await failed.Vm.GenerateCommand.ExecuteAsync(null);
        var loading = new PeriodFixture(); var entered = new TaskCompletionSource();
        var pending = new TaskCompletionSource<PeriodComparisonEvidenceResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        loading.Reader.Handler = (_, _) => { entered.TrySetResult(); return pending.Task; };
        var activation = loading.Vm.ActivateAsync(); await entered.Task;
        var generating = new PeriodFixture(); await generating.Vm.ActivateAsync();
        var pendingGeneration = new TaskCompletionSource<CoachingProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        generating.Provider.Handler = (_, _) => pendingGeneration.Task;
        var generation = generating.Vm.GenerateCommand.ExecuteAsync(null); await generating.Provider.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await CalendarStaTest.RunAsync(() =>
        {
            var app = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
            foreach (string brush in new[] { "PtjReviewStrengthSurfaceBrush", "PtjReviewImproveSurfaceBrush", "PtjReviewProgressSurfaceBrush", "PtjReviewPlanSurfaceBrush" })
                Assert.True(Contrast(((SolidColorBrush)app.Resources["PtjTextPrimaryBrush"]).Color, ((SolidColorBrush)app.Resources[brush]).Color) >= 4.5);
            foreach (string accent in new[] { "PtjReviewStrengthAccentBrush", "PtjReviewImproveAccentBrush" })
                Assert.True(Contrast(((SolidColorBrush)app.Resources[accent]).Color, ((SolidColorBrush)app.Resources["PtjBackgroundBrush"]).Color) >= 4.5);
            var view = new PeriodReviewView { DataContext = f.Vm }; var root = new Border { Child = view };
            root.SetResourceReference(Border.BackgroundProperty, "PtjBackgroundBrush");
            void Layout() { root.Measure(new(width, 760)); root.Arrange(new(0, 0, width, 760)); root.UpdateLayout(); Flush(); }
            Layout(); var scroll = (ScrollViewer)view.FindName("PeriodScroll");
            foreach (var (vm, state) in new[] { (before.Vm, "before"), (failed.Vm, "too-large"), (loading.Vm, "loading"), (generating.Vm, "generating") })
            {
                view.DataContext = vm; Layout();
                Assert.Equal(0, scroll.ScrollableWidth);
                Assert.Equal(Visibility.Visible, ((StackPanel)view.FindName("Overview")).Visibility);
                var skeleton = (ReviewSkeleton)view.FindName("LoadingSkeleton");
                Assert.Equal(state == "loading" ? Visibility.Visible : Visibility.Collapsed, skeleton.Visibility);
                Assert.Equal(state == "loading" ? Visibility.Collapsed : Visibility.Visible, ((StackPanel)view.FindName("ReviewBody")).Visibility);
                Assert.False(skeleton.IsHitTestVisible);
                if (state == "loading") Assert.True(skeleton.ActualHeight > 350);
                Assert.DoesNotContain(Descendants(view).OfType<TextBlock>(), t => t.Text == "Your period, in perspective");
                Assert.Equal(vm.IsLoading, Descendants(view).OfType<Button>().Any(b => b.Visibility == Visibility.Visible && Equals(b.Content, "Cancel loading")));
                Assert.DoesNotContain(Descendants(view).OfType<Button>(), b => Equals(b.Content, "Generate AI Review") || Equals(b.Content, "Cancel generation"));
                Assert.Equal(Visibility.Collapsed, ((StackPanel)view.FindName("HistorySection")).Visibility);
                Assert.False(((Expander)view.FindName("Details")).IsExpanded);
                if (state == "too-large") { Assert.Contains("6,800", vm.Message); Assert.Empty(vm.History); Assert.Null(vm.Report); }
                Render(root, theme, width, dpi, state);
            }
            view.DataContext = f.Vm; Layout();
            var report = (ContentControl)view.FindName("SavedReport");
            Assert.Empty(Descendants(report).OfType<Expander>());
            Assert.Empty(Descendants(report).OfType<Button>());
            Assert.Null(view.FindName("CitationDetail"));
            Assert.Equal(0, scroll.ScrollableWidth);
            Render(root, theme, width, dpi, "summary");
            var texts = Descendants(report).OfType<TextBlock>().Select(t => t.Text).ToArray();
            foreach (string title in new[] { "Strengths", "Areas for Improvement", "Mistakes Observed", "Progress", "Action Plan" }) Assert.Contains(title, texts);
            Assert.Contains("All three accounts finished the week in profit.", texts);
            Assert.Contains("Net results ranged from USD 205.70 to USD 368.80.", texts);
            Assert.Contains("One note per trade · Next session", texts);
            Assert.DoesNotContain(texts, t => t.Contains("Net coverage needs attention.") || t.Contains("Saved calculated statistics") ||
                t.Contains("References calculated facts") || t.Contains("AI interpretation") || t.Contains("Full text"));
            Assert.DoesNotContain(texts, s => s.Contains(f.Provider.Packet!.PacketId) || s.Contains("current:statistics") || s.Contains("Source details"));
            foreach (var button in Descendants(view).OfType<Button>().Where(b => b.IsVisible && b.Content is string))
            { Assert.True(button.Focusable && button.IsTabStop); Assert.InRange(button.TranslatePoint(new(button.ActualWidth, 0), view).X, 0, width); }
            Assert.DoesNotContain(Descendants(view).OfType<Button>(), b => Equals(b.Content, "Prepare ChatGPT Prompt"));
            Assert.Equal("Trading dates", ((TextBlock)view.FindName("PeriodHeading")).Text);
            Assert.DoesNotContain(Descendants(view).OfType<Button>(), b => b.Visibility == Visibility.Visible && Equals(b.Content, "Cancel generation"));
            Render(root, theme, width, dpi, "top");
            var cards = Descendants((ContentControl)view.FindName("SavedReport")).OfType<ReviewCardsPanel>().Single();
            Assert.Equal(3, f.Vm.Report!.Cards[0].Findings.Count); Assert.Equal(3, f.Vm.Report.Cards[1].Findings.Count);
            Assert.Equal(Visibility.Collapsed, ((StackPanel)view.FindName("Overview")).Visibility);
            var first = (FrameworkElement)VisualTreeHelper.GetChild(cards, 0); var second = (FrameworkElement)VisualTreeHelper.GetChild(cards, 1);
            if (width >= 840) Assert.Equal(first.TranslatePoint(new(), cards).Y, second.TranslatePoint(new(), cards).Y);
            else Assert.True(second.TranslatePoint(new(), cards).Y > first.TranslatePoint(new(), cards).Y);
            scroll.ScrollToVerticalOffset(((ContentControl)view.FindName("SavedReport")).TranslatePoint(new(), scroll).Y); Layout(); Render(root, theme, width, dpi, "cards");
            Assert.Equal(0, scroll.ScrollableWidth);
            f.Vm.BackCommand.Execute(null); Layout();
            Assert.Equal(Visibility.Visible, ((StackPanel)view.FindName("Overview")).Visibility);
            Assert.True(f.Vm.Insight?.ShowAnalysis);
            Render(root, theme, width, dpi, "overview");
            ((Expander)view.FindName("Details")).IsExpanded = true;
            var tabs = (TabControl)view.FindName("DetailTabs");
            Assert.Equal(3, tabs.Items.Count);
            for (int topic = 0; topic < tabs.Items.Count; topic++)
            {
                f.Vm.Topic = topic; Layout();
                Assert.Equal(topic, tabs.SelectedIndex);
                Assert.Equal(0, scroll.ScrollableWidth);
                if (topic == 1)
                {
                    Assert.Contains(Descendants(tabs).OfType<TextBlock>(), t => t.Text == "Rules with assessments · 0 of 5");
                    Assert.DoesNotContain(Descendants(tabs).OfType<TextBlock>(), t => t.Text.StartsWith("Pending rule"));
                    scroll.ScrollToEnd(); Layout();
                    Render(root, theme, width, dpi, "rules");
                }
            }
            f.Vm.HistoryCommand.Execute(null); Layout();
            Assert.Equal(Visibility.Visible, ((StackPanel)view.FindName("HistorySection")).Visibility);
            Assert.Contains(Descendants(view).OfType<Button>(), b => b.Command == f.Vm.OpenCommand && AutomationProperties.GetName(b).Contains(f.Vm.History.Single().Period));
            Layout(); Assert.Equal(0, scroll.ScrollableWidth); scroll.ScrollToEnd(); Layout(); Assert.InRange(scroll.VerticalOffset, scroll.ScrollableHeight - 1, scroll.ScrollableHeight + 1);
            Render(root, theme, width, dpi, "history");
            var more = Descendants(view).OfType<Button>().Single(b => b.DataContext is PeriodHistoryRow && b.ContextMenu is not null);
            var menu = more.ContextMenu!;
            Assert.Same(app.Resources["PtjOverflowButtonStyle"], more.Style);
            Assert.Same(app.Resources["PtjEntityActionMenuStyle"], menu.Style);
            more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            try
            {
                Assert.True(menu.IsOpen);
                Assert.Same(more, menu.PlacementTarget);
                menu.ApplyTemplate();
                menu.Measure(new(width, 760));
                menu.Arrange(new Rect(menu.DesiredSize));
                Assert.True(menu.DesiredSize.Width <= width);
                var delete = Assert.Single(menu.Items.OfType<MenuItem>());
                Assert.Equal("Delete review", delete.Header);
                Assert.Same(app.Resources["PtjDeleteMenuItemStyle"], delete.Style);
                Assert.Same(f.Vm.DeleteCommand, delete.Command);
                Assert.Same(f.Vm.History.Single(), delete.CommandParameter);
                Assert.True(menu.IsOpen);
                more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(menu.IsOpen);
                Assert.Equal(0, f.Store.Deletes);
            }
            finally { menu.IsOpen = false; }
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            WaitForUi(f.Vm.AllReportsCommand.ExecuteAsync(null));
            Layout();
            Assert.Equal(9, f.Vm.DisplayedHistory.Count);
            Assert.Equal(0, scroll.ScrollableWidth);
            Render(root, theme, width, dpi, "archive");
            scroll.ScrollToEnd(); Layout();
            Assert.True(scroll.VerticalOffset > 0);
            WaitForUi(f.Vm.OpenCommand.ExecuteAsync(f.Vm.DisplayedHistory.Last()));
            Layout();
            Assert.True(f.Vm.HasReport);
            Assert.Equal(0, scroll.VerticalOffset);
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            f.Vm.Deactivate(); before.Vm.Deactivate(); failed.Vm.Deactivate(); loading.Vm.Deactivate(); generating.Vm.Deactivate(); view.DataContext = null; root.Child = null;
        }, shutdownDispatcher: false);
        pending.TrySetResult(new(PeriodEvidenceStatus.Ready, PeriodFixture.Pair(loading.Vm.Query!), null)); await activation;
        pendingGeneration.TrySetResult(PeriodFixture.ProviderFake.Success(generating.Provider.Packet!)); await generation;
        Assert.Equal(0, generating.Store.Saves);
    }
    private static void WaitForUi(Task operation)
    {
        if (!operation.IsCompleted)
        {
            var frame = new DispatcherFrame();
            operation.GetAwaiter().OnCompleted(() => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        }
        operation.GetAwaiter().GetResult();
    }

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    private static double Contrast(Color a, Color b)
    {
        static double Linear(byte value) { double c = value / 255d; return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        static double L(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        return (Math.Max(L(a), L(b)) + .05) / (Math.Min(L(a), L(b)) + .05);
    }
    internal static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var c in Descendants(child)) yield return c; } }
    private static void Render(Border root, string theme, int width, int dpi, string section, int height = 760)
    {
        var bitmap = new RenderTargetBitmap(width * dpi / 96, height * dpi / 96, dpi, dpi, PixelFormats.Pbgra32); bitmap.Render(root);
        Assert.Equal(width * dpi / 96, bitmap.PixelWidth);
        if (Environment.GetEnvironmentVariable("PTJ_PERIOD_RENDER_DIRECTORY") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(directory, $"period-{theme}-{width}-{dpi}-{section}.png")); png.Save(file);
    }
}
