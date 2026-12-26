using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.PeriodReviews;
using static PersonalTradingJournal.Desktop.Tests.PeriodReviews.PeriodViewTests;

namespace PersonalTradingJournal.Desktop.Tests.PeriodReviews;

public sealed class PeriodDetailTableViewTests
{
    private const string Host = "PTJ_DETAIL_TABLE_HOST";
    private static readonly Lazy<Task> Suite = new(() => IsolatedTestProcess.RunSuiteAsync(typeof(PeriodDetailTableViewTests),
        "period-detail-tables", Host, TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(30)));

    [Theory]
    [InlineData("Light", 440, ReviewPeriodKind.Week)]
    [InlineData("Dark", 920, ReviewPeriodKind.Month)]
    public async Task BoundTablesKeepRevisionCommandsAndCoverageVisible(string theme, int width, ReviewPeriodKind kind)
    {
        if (Environment.GetEnvironmentVariable(Host) != "1") { await Suite.Value; return; }
        await CalendarStaTest.RunAsync(() =>
        {
            var app = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
            var plans = PeriodDetailTableTests.Plans(kind);
            var rules = PeriodDetailTableTests.Rules(kind);
            ReviewPlanRevision? opened = null;
            var planView = new PeriodPlanTableView { Table = plans, OpenCommand = new RelayCommand<ReviewPlanRevision>(r => opened = r) };
            var ruleView = new PeriodRuleTableView { DataContext = rules, Margin = new(0, 20, 0, 0) };
            var root = new Border { Padding = new(10), Child = new StackPanel { Children = { planView, ruleView } } };
            root.SetResourceReference(Border.BackgroundProperty, "PtjBackgroundBrush");
            void Layout()
            {
                root.Measure(new(width, 900));
                root.Arrange(new(0, 0, width, 900));
                root.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            }
            Layout();
            var row = Assert.Single(plans.Rows, r => r.HasLatest);
            var earlier = Assert.Single(Descendants(planView).OfType<Expander>(), e => Equals(e.Header, row.EarlierLabel));
            Assert.False(earlier.IsExpanded);
            var captions = Descendants(ruleView).OfType<TextBlock>().Select(t => t.Text).ToArray();
            foreach (var caption in new[] { "Compliant", "Confirmed violation", "Cannot evaluate", "Not assessed" })
                Assert.Contains(caption, captions);
            Assert.All(Descendants(ruleView).OfType<TextBlock>().Where(t => t.Text.Contains("manual")), t => Assert.Equal(Visibility.Collapsed, t.Visibility));
            var bitmap = new RenderTargetBitmap(width, 900, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            if (Environment.GetEnvironmentVariable("PTJ_PERIOD_RENDER_DIRECTORY") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(directory, $"period-{theme}-{width}-tables.png"));
                png.Save(file);
            }
            earlier.IsExpanded = true;
            rules.ShowSources = true;
            Layout();
            foreach (var revision in new[] { row.Latest!.Source, Assert.Single(row.Earlier).Source })
            {
                var link = Assert.Single(Descendants(planView).OfType<Button>(), b => ReferenceEquals(b.CommandParameter, revision));
                Assert.True(link.Focusable && link.IsTabStop);
                Assert.InRange(link.TranslatePoint(new(link.ActualWidth, 0), root).X, 0, width);
                link.Command!.Execute(link.CommandParameter);
                Assert.Same(revision, opened);
            }
            Assert.Contains(Descendants(ruleView).OfType<TextBlock>(), t => t.Visibility == Visibility.Visible && t.Text.Contains("1 manual"));
            root.Child = null;
        }, shutdownDispatcher: false);
    }
}
