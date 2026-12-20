using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Performance;
using PersonalTradingJournal.Desktop.Views.Performance;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Performance;

public sealed class PerformanceHistoryTests
{
    [Fact]
    public async Task LargeHistoryRetainsTroughsAndOpensTheLastClose()
    {
        const string host = "PTJ_PERFORMANCE_HISTORY_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(PerformanceHistoryTests), "performance-history", host,
                TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(45));
            return;
        }

        await CalendarStaTest.RunAsync(() =>
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = CalendarViewLayoutTests.SharedThemeResources("Light");
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            bool measure = Environment.GetEnvironmentVariable("PTJ_PERFORMANCE_TIMINGS") == "1";
            foreach (string scenario in new[] { "alternating", "ongoing", "both" })
            {
                var query = new PerformanceQuery("USD", PerformancePreset.Month, new(2026, 10, 1));
                var current = query.Current.ClosedFromUtc!.Value.AddHours(9);
                var prior = query.Previous!.ClosedFromUtc!.Value.AddHours(9);
                const int count = 50_000;
                var facts = Enumerable.Range(0, scenario == "both" ? 2 * count : count).Select(i =>
                {
                    var at = (i < count ? current : prior).AddSeconds(i % count);
                    decimal value = scenario == "ongoing" || i % 2 == 0 ? -1 : 1;
                    return new TradeAnalyticsFact(Guid.NewGuid(), TradeStatus.Closed, at.AddMinutes(-1), at,
                        "USD", null, value, 0, value);
                }).ToArray();
                var report = PerformanceCalculator.Calculate(query, facts);
                for (int run = 0; run < (measure ? 4 : 1); run++)
                    Verify(report, scenario, facts[count - 1], run > 0);
            }
        });
    }

    private static void Verify(PerformanceReport report, string scenario, TradeAnalyticsFact last, bool log)
    {
        var fixture = new PerformanceFixture
        {
            Now = new(2026, 10, 1, 16, 0, 0, TimeSpan.Zero),
            Read = (_, _) => Task.FromResult(report)
        };
        using var vm = fixture.Create();
        vm.Preset = PerformancePreset.Month;
        PerformanceTradeContext? opened = null;
        vm.OpenTradesAsync = context => { opened = context; return Task.CompletedTask; };

        long start = Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var prepared = new PerformancePresentation(report, "All", "All", default);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double prepare = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        GC.KeepAlive(prepared);
        // Require at least 40% less than the original 50k alternating case.
        const double budgetMiB = 87.90 * 0.60;
        Assert.True(bytes <= budgetMiB * 1048576, $"Presentation allocated {bytes:N0} bytes for {scenario}.");

        // Start from the same precomputed report, including actual background preparation and binding.
        start = Stopwatch.GetTimestamp();
        var task = vm.ActivateAsync();
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            task.GetAwaiter().OnCompleted(() => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        }
        task.GetAwaiter().GetResult();
        long render = Stopwatch.GetTimestamp();
        var view = new PerformanceView { DataContext = vm };
        var size = new Size(1280, 1000);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        new RenderTargetBitmap(1280, 1000, 96, 96, PixelFormats.Pbgra32).Render(view);
        long shown = Stopwatch.GetTimestamp();
        var chart = (PerformanceChart)view.FindName("DrawdownChart");
        long select = Stopwatch.GetTimestamp();
        bool end = chart.SelectByKey(Key.End);
        bool enter = chart.SelectByKey(Key.Enter);
        double selection = Stopwatch.GetElapsedTime(select).TotalMilliseconds;
        Assert.True(end && enter);
        Assert.Equal(last.TradeId, Assert.Single(opened!.Cohort.TradeIds));
        var points = vm.Applied!.Drawdown.Current;
        Assert.Equal(50_000, points.Count);
        Assert.Equal(last.ClosedAtUtc, points[^1].Target.Close);
        Assert.Equal(scenario == "ongoing" ? 1 : 25_000, vm.Applied.Episodes.Count);
        var trough = report.Current.Episodes[^1].Trough;
        var point = points[scenario == "ongoing" ? ^1 : ^2];
        Assert.Equal(trough.Drawdown, point.Value);
        Assert.Equal(trough.Instant, point.Target.Close);
        Assert.Same(trough.Cohort, point.Target.Cohort);
        Assert.Contains(vm.Applied.Episodes[^1].Details, point.Target.Details);
        // The last close and episode must be found in a new snapshot without walking
        // all 50,000 observations or formatting labels to compare their ordinals.
        int probes = 0;
        Assert.Equal(points.Count - 1, prepared.Drawdown.Current[^1].Target.FindIndex(points,
            p => { probes++; return p.Target; }));
        Assert.InRange(probes, 1, 16);
        probes = 0;
        Assert.Equal(vm.Applied.Episodes.Count - 1, prepared.Episodes[^1].FindIndex(vm.Applied.Episodes,
            e => { probes++; return e; }));
        Assert.InRange(probes, 1, 15);
        view.DataContext = null;
        if (log) File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "performance-wpf.log"),
            $"{scenario} {bytes / 1048576d:F2} MiB prepare={prepare:F2} ms " +
            $"first={Stopwatch.GetElapsedTime(start, shown).TotalMilliseconds:F2} ms " +
            $"WPF={Stopwatch.GetElapsedTime(render, shown).TotalMilliseconds:F2} ms End+Enter={selection:F3} ms\n");
    }
}
