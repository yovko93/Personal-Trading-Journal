using System.Globalization;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Formatting;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed class TradingSessionConsistencyTests
{
    [Fact]
    public void MondayEveningLossesBelongToTuesdayInCalendarAndDashboard()
    {
        var monday = new DateOnly(2026, 12, 28);
        var tuesday = monday.AddDays(1);
        var cutoff = new DateTimeOffset(2026, 12, 28, 23, 0, 0, TimeSpan.Zero);
        var facts = new[]
        {
            Close(cutoff.AddHours(-8.5), 432.70m),
            Close(cutoff.AddMinutes(9), -431.58m),
            Close(cutoff.AddHours(15), -194.80m)
        }.Concat(Enumerable.Range(1, 11).Select(i => Close(cutoff.AddMinutes(10 + i), i == 1 ? -48.38m : -48.20m))).ToArray();

        var dashboard = new DashboardCurrencyPresentation(Assert.Single(DashboardMetricCalculator.Calculate(facts).Currencies));
        Assert.Equal(monday, dashboard.BestDay!.Date);
        Assert.Equal(432.70m, dashboard.BestDay.Value);
        Assert.Equal(tuesday, dashboard.WorstDay!.Date);
        Assert.Equal(-1156.76m, dashboard.WorstDay.Value);
        foreach (var day in dashboard.DailyPnl)
        {
            var calendar = TradingCalendarDayQuery.ForTradingDate(day.Date);
            var trades = facts.Where(t => t.ClosedAtUtc >= calendar.ClosedFromUtc && t.ClosedAtUtc < calendar.ClosedBeforeUtc).ToArray();
            Assert.Equal(trades.Length, day.TradeCount);
            Assert.Equal(trades.Sum(t => t.NetPnL), day.Value);
        }

        static TradeAnalyticsFact Close(DateTimeOffset close, decimal net) =>
            new(Guid.NewGuid(), TradeStatus.Closed, close.AddMinutes(-1), close, "USD", null, net, 0m, net);
    }

    [Theory]
    [InlineData(2026, 12, 28, 23, "2026-12-28 01:00 UTC+2")]
    [InlineData(2026, 3, 16, 22, "2026-03-16 00:00 UTC+2")]
    [InlineData(2026, 7, 6, 22, "2026-07-06 01:00 UTC+3")]
    [InlineData(2026, 10, 26, 22, "2026-10-26 00:00 UTC+2")]
    public void SundayEveningStartsMondayEverywhereRegardlessOfDisplayZone(int year, int month, int day, int hour, string sofia)
    {
        var monday = new DateOnly(year, month, day);
        var start = new DateTimeOffset(monday.AddDays(-1).ToDateTime(new(hour, 0), DateTimeKind.Utc));
        var daily = new DailyReviewQuery(monday);
        var weekly = new PeriodReviewQuery(ReviewPeriodKind.Week, monday);
        var performance = new PerformanceQuery("USD", PerformancePreset.Week, monday);
        var trades = TradeClosurePeriod.For(TradePeriodFilter.Day, monday)!;
        Assert.Equal(start, daily.FromUtc);
        Assert.Equal(start, weekly.FromUtc);
        Assert.Equal(start, performance.Current.ClosedFromUtc);
        Assert.Equal(weekly.BeforeUtc, performance.Current.ClosedBeforeUtc);
        Assert.Equal(start, trades.FromUtc);
        Assert.Equal(daily.BeforeUtc, trades.BeforeUtc);
        Assert.Equal(monday.AddDays(-1), TradingTimePolicy.TradingDate(start.AddTicks(-1)));
        Assert.Equal(monday, TradingTimePolicy.TradingDate(start));
        Assert.Equal(sofia, TradingTimestampFormatter.FormatLocal(start, "yyyy-MM-dd HH:mm",
            CultureInfo.InvariantCulture, TimeZoneInfo.FindSystemTimeZoneById("Europe/Sofia")));
        Assert.Equal(LocalClock.Stamp(start, "yyyy-MM-dd HH:mm"),
            TradingTimestampFormatter.FormatLocal(start, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
    }
}
