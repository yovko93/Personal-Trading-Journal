using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.ViewModels.Performance;

public sealed record ComparisonRow(string Label, string Current, string Previous, string Change,
    ChangeDirection Direction, string Note, string PriorLine, bool Negative, bool Comparing);

public sealed record PerformanceTarget(string Label, string Details, TradeIdCohort Cohort, bool Previous = false)
{
    internal DateOnly? Day { get; init; }
    internal DateTimeOffset? Close { get; init; }
    internal DrawdownEpisode? Episode { get; init; }
    internal (int First, int Last)? CloseRange { get; init; }

    public override string ToString() => Label;

    // The caller already checked the applied query. Earlier imports can shift ordinal
    // labels and cumulative levels without changing the observation or its membership.
    public bool SameSelection(PerformanceTarget other)
    {
        if (Previous != other.Previous || Day != other.Day || Close != other.Close) return false;
        if (Episode is { } e && other.Episode is { } prior)
        {
            if (e.FirstUnderwater.Instant != prior.FirstUnderwater.Instant ||
                e.Recovery?.Instant != prior.Recovery?.Instant || e.Depth != prior.Depth ||
                !SameBoundary(e.Peak, prior.Peak) || !SameBoundary(e.FirstUnderwater, prior.FirstUnderwater) ||
                !SameBoundary(e.Trough, prior.Trough) || !SameBoundary(e.Last, prior.Last)) return false;
        }
        else if (Episode is not null || other.Episode is not null) return false;
        return SameTrades(Cohort, other.Cohort);
    }

    private static bool SameBoundary(CloseObservation? a, CloseObservation? b) =>
        a is null ? b is null : b is not null && a.Instant == b.Instant && SameTrades(a.Cohort, b.Cohort);

    private static bool SameTrades(TradeIdCohort a, TradeIdCohort b) =>
        a.TradeIds.Count == b.TradeIds.Count &&
        (a.TradeIds.SequenceEqual(b.TradeIds) || a.TradeIds.ToHashSet().SetEquals(b.TradeIds));
}

public sealed record PlotPoint(decimal Value, PerformanceTarget Target);
public sealed record PerformancePlot(IReadOnlyList<PlotPoint> Current, IReadOnlyList<PlotPoint> Previous,
    string Currency, bool IsDrawdown, string Summary)
{
    public int Count => Math.Max(Current.Count, Previous.Count);
    public bool HasCurrent => Current.Count > 0;
    public bool HasPrevious => Previous.Count > 0;
    public bool HasPoints => Count > 0;
    public string Help => !HasPoints ? "No complete values to plot."
        : "Use Left and Right for observations. " +
          (HasCurrent && HasPrevious ? "Use Up and Down to switch periods. " : "") +
          "Enter opens the selected Trades.";

    public string Inspect(int index, bool previous)
    {
        var selected = previous ? Previous : Current;
        var other = previous ? Current : Previous;
        return selected[index].Target.Details +
            (index < other.Count ? "\n\n" + other[index].Target.Details : "");
    }
    public double Minimum { get; } = Math.Min(0, Current.Concat(Previous).Select(p => (double)p.Value).DefaultIfEmpty().Min());
    public double Maximum { get; } = Math.Max(0, Current.Concat(Previous).Select(p => (double)p.Value).DefaultIfEmpty().Max());
}

/// <summary>All text, chart and navigation bindings come from the same applied snapshot.</summary>
public sealed class PerformancePresentation
{
    public PerformanceReport Report { get; }
    public string Scope { get; }
    public string PreviousScope { get; }
    public string Coverage { get; }
    public string Samples { get; }
    public string EmptyMessage { get; }
    public bool HasCurrent => Report.Current.Cohort.TradeIds.Count != 0;
    public bool HasPrevious => Report.Previous?.Cohort.TradeIds.Count > 0;
    public bool HasData => HasCurrent || HasPrevious;
    public string TableTitle => Comparing ? "Period comparison" : "Period metrics";
    public string ComparisonNote { get; }
    public string ConsistencyNote { get; }
    public string DrawdownNote { get; }
    public string LongestRecovery { get; }
    public bool Comparing => Report.Previous is not null;
    public IReadOnlyList<ComparisonRow> Rows { get; }
    public IReadOnlyList<ComparisonRow> Cards { get; }
    public IReadOnlyList<KeyValuePair<string, string>> Consistency { get; }
    public PerformancePlot Curve { get; }
    public PerformancePlot Drawdown { get; }
    public PerformanceTarget Current { get; }
    public PerformanceTarget? Previous { get; }
    public IReadOnlyList<PerformanceTarget> Episodes { get; }
    public PerformanceTarget? Ongoing { get; }
    public PerformanceTarget? Deepest { get; }
    public PerformanceTarget? Longest { get; }
    public bool HasEpisodes => Episodes.Count != 0;

    private string Money(decimal? amount) => DashboardCurrencyPresentation.Money(amount, Report.Query.Currency);
    private static string Count(int count, string noun, string? plural = null) =>
        $"{count:N0} {(count == 1 ? noun : plural ?? noun + "s")}";

    private static string Time(DateTimeOffset utc) =>
        TradingTimePolicy.ConvertUtcToTradingTime(utc).ToString("dd MMM yyyy HH:mm:ss.FFFFFFF zzz", CalendarDateFormat.Current);
    public static string Range(DashboardAnalyticsQuery range) =>
        string.Create(CalendarDateFormat.Current, $"{range.ClosedFromNewYork:dd MMM yyyy} – {range.ClosedThroughNewYork:dd MMM yyyy}");
    public static string Basis(PerformancePeriod period) => period.Basis switch
    {
        PerformanceBasis.Mixed => "Mixed Net/Gross",
        PerformanceBasis.Gross => "Gross fallback",
        PerformanceBasis.Net => "Net",
        _ => "Unavailable"
    };

    public static string CoverageFor(PerformancePeriod period)
    {
        var m = period.Metrics;
        if (m.Coverage.ClosedTradeCount == 0) return "No closed Trades";
        return $"{Basis(period)} · {m.Coverage.KnownTradeCount}/{m.Coverage.ClosedTradeCount} evaluable · " +
            $"{m.VerifiedTradeCount} Net · {m.EstimatedTradeCount} Gross" +
            (period.UnknownCostCount == 0 ? "" : $" · {Count(period.UnknownCostCount, "Trade")} with missing costs") +
            (m.Coverage.UnknownTradeCount == 0 ? "" : $" · {m.Coverage.UnknownTradeCount} unvalued. Full-period metrics and curve unavailable.");
    }

    public PerformancePresentation(PerformanceReport report, string account, string instrument, CancellationToken token)
    {
        Report = report;
        var c = report.Current;
        var p = report.Previous;
        Scope = $"Closed date (New York) · {Range(c.Range)} · {account} · {instrument} · {report.Query.Currency}";
        PreviousScope = p is null ? "" : $"Closed date (New York) · {Range(p.Range)} · {account} · {instrument} · {report.Query.Currency}";
        static string Sample(PerformancePeriod period) =>
            $"{Count(period.Cohort.TradeIds.Count, "closed Trade")} · {Count(period.Days.Count, "active day")}";
        Samples = $"Current · {Sample(c)}" +
            (p is null ? "" : $"     Previous · {Range(p.Range)} · {Sample(p)}");
        EmptyMessage = HasCurrent ? "" : HasPrevious
            ? "No matching closed Trades in the current period. The previous period is still available."
            : report.ExcludedOpenCount > 0
                ? $"No matching closed Trades. {Count(report.ExcludedOpenCount, "open Trade")} excluded until final close. Try a wider period."
                : "No matching closed Trades. Check the historical currency or expand the dates, account or instrument filters.";
        Coverage = $"Current · {CoverageFor(c)}" +
            (report.ExcludedOpenCount == 0 ? "" : $" · {Count(report.ExcludedOpenCount, "open Trade")} excluded (no final close)") +
            (p is null ? "" : $"\nPrevious · {CoverageFor(p)}");
        ComparisonNote = p is null ? "" : p.Cohort.TradeIds.Count == 0 ? "No previous closed Trades. Only the count can be compared."
            : !c.IsComplete || !p.IsComplete ? "Financial changes require complete values in both periods."
            : !report.ComparableEconomics ? "P&L basis or cost coverage differs or is mixed. Changes are indicative only."
            : "";
        Current = new("Current period", Scope, c.Cohort);
        if (p is not null) Previous = new("Previous period", Range(p.Range), p.Cohort, true);
        var rows = Enum.GetValues<PerformanceMetric>().ToDictionary(m => m, BuildRow);
        Rows = rows.Values.ToArray();
        Cards = [rows[PerformanceMetric.Realized], rows[PerformanceMetric.Expectancy],
            rows[PerformanceMetric.ProfitFactor], rows[PerformanceMetric.Drawdown]];
        LongestRecovery = rows[PerformanceMetric.Recovery].Current;

        int positive = c.ProfitableDays, negative = c.LosingDays, flat = c.FlatDays;
        int days = positive + negative + flat;
        int known = c.Metrics.Coverage.KnownTradeCount;
        static string Trades(int? n) => n is null ? "—" : Count(n.Value, "Trade");
        Consistency = new Dictionary<string, string>
        {
            [$"Valued Trades ({known:N0})"] = known == 0 ? "—" : $"{c.Metrics.KnownWins} / {c.Metrics.KnownLosses} / {c.Metrics.KnownBreakEvens}",
            [$"Complete days ({days:N0})"] = days == 0 ? "—" : $"{positive} / {negative} / {flat}",
            ["Best winning streak"] = Trades(c.BestWinningStreak),
            ["Longest losing streak"] = Trades(c.LongestLosingStreak),
            ["Average win"] = Money(c.Metrics.AverageWin.Value),
            ["Average loss magnitude"] = Money(c.Metrics.AverageLoss.Value)
        }.ToArray();
        ConsistencyNote = (days < c.Days.Count ? $"{Count(c.Days.Count - days, "incomplete day")} excluded. " : "") +
            (c.IsComplete && (c.BestWinningStreak is null || c.LongestLosingStreak is null)
                ? "A streak is unavailable because simultaneous closes have no verified order. " : "") +
            (c.IsComplete ? $"Averages use {Count(c.Metrics.KnownWins, "win")} and {Count(c.Metrics.KnownLosses, "loss", "losses")}. " : "") +
            $"{Basis(c)} · {report.Query.Currency}.";
        Curve = new(Daily(c, false, token), p is null ? [] : Daily(p, true, token), report.Query.Currency, false,
            $"Current {Money(c.Metrics.Total)} · {Count(c.Days.Count, "close date")}" +
            (p is null ? "" : $"   |   Previous {Money(p.Metrics.Total)} · {Count(p.Days.Count, "close date")}"));
        DrawdownNote = !c.IsComplete ? "A complete closed-Trade path is required."
            : c.Ongoing is { } ongoing ? $"Ongoing · {Money(ongoing.Last.Drawdown)} · {Count(ongoing.ActiveDays, "trading day")} below peak."
            : c.Episodes.Count == 0 ? "No drawdown." : "Recovered · current drawdown " + Money(0);
        Episodes = BuildEpisodes(c, token);
        Ongoing = c.Ongoing is null ? null : Episodes[^1];
        Deepest = Episodes.MaxBy(t => t.Episode!.Depth);
        var longest = c.LongestCompleted;
        Longest = longest is null ? null : Episodes.First(t => ReferenceEquals(t.Episode, longest));
        Drawdown = new(Closes(c, token), [], report.Query.Currency, true,
            $"Max {Money(-c.MaxDrawdown)} · {Count(c.Episodes.Count, "episode")}. {DrawdownNote}");
    }

    private PerformanceTarget[] BuildEpisodes(PerformancePeriod period, CancellationToken token)
    {
        var targets = new PerformanceTarget[period.Episodes.Count];
        int cursor = 0;
        for (int i = 0; i < targets.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var e = period.Episodes[i];
            // Both collections are chronological. The preceding peak is context only.
            while (period.Observations[cursor].Instant < e.FirstUnderwater.Instant) cursor++;
            int first = cursor;
            while (period.Observations[cursor].Instant < e.Last.Instant) cursor++;
            string status = e.Recovery is null ? "Ongoing" : "Recovered";
            targets[i] = new($"#{i + 1} · {Money(-e.Depth)} · {Count(e.ActiveDays, "trading day")} · {status} · {Time(e.FirstUnderwater.Instant)}",
                EpisodeDetail(e), e.Cohort) { Episode = e, CloseRange = (first, cursor) };
        }
        return targets;
    }

    private ComparisonRow BuildRow(PerformanceMetric metric)
    {
        var d = PerformanceComparison.For(Report, metric);
        var c = Report.Current;
        (string label, string note) = metric switch
        {
            PerformanceMetric.Realized => ("Realized P&L", "Realized P&L at final close. Basis and coverage are shown for each period."),
            PerformanceMetric.Closed => ("Closed Trades", "Includes every closed Trade, even if its value is unavailable."),
            PerformanceMetric.WinRate => ("Win rate", "Winning Trades divided by all closed Trades, including breakevens. Change in percentage points."),
            PerformanceMetric.Expectancy => ("Expectancy / Trade", "Realized P&L per closed Trade including breakevens."),
            PerformanceMetric.ProfitFactor => ("Profit factor", "Profits divided by loss magnitude. ∞ means profit without losses. All breakeven is undefined."),
            PerformanceMetric.Drawdown => ("Max drawdown", "Deepest decline from a running peak at realized closes. The period starts at zero."),
            _ => ("Longest completed recovery", "Distinct New York dates with evaluable closes after the peak date through recovery. Same-day recovery is zero. Ongoing episodes are excluded.")
        };
        string Format(decimal? value, PerformancePeriod? period, bool delta = false)
        {
            if (value is null)
            {
                if (!delta && metric == PerformanceMetric.ProfitFactor &&
                    period?.Metrics.ProfitFactor.Status == ProfitFactorStatus.NoLosses) return "∞";
                if (!delta && metric == PerformanceMetric.Recovery && period?.IsComplete == true)
                    return period.Episodes.Count == 0 ? "No drawdown" : "Ongoing only";
                return "—";
            }
            string text = metric switch
            {
                PerformanceMetric.Closed => $"{value:N0}",
                PerformanceMetric.WinRate => $"{value:N1}" + (delta ? " pp" : "%"),
                PerformanceMetric.ProfitFactor => $"{value:N2}",
                PerformanceMetric.Recovery => $"{value:N0} trading " + (Math.Abs(value.Value) == 1 ? "day" : "days"),
                _ => Money(value)
            };
            return delta && value > 0 ? "+" + text : text;
        }

        string previous = Format(d.Previous, Report.Previous);
        string change = Format(d.Change, null, true);
        // Keep the sign and direction meaningful when the normal display would round to zero.
        if (d.Change is { } delta && delta != 0 && Math.Abs(delta) < (metric == PerformanceMetric.WinRate ? .05m : .005m))
        {
            string unit = metric switch
            {
                PerformanceMetric.WinRate => " pp",
                PerformanceMetric.ProfitFactor => "",
                _ => " " + Report.Query.Currency
            };
            string sign = delta > 0 ? "+" : "";
            change = $"{sign}{delta:G2}{unit}";
            note += $" Unrounded change {sign}{delta:G29}{unit}.";
        }
        string reason = d.Change.HasValue || !Comparing ? "" : metric switch
        {
            PerformanceMetric.Recovery => "Both periods need completed recoveries.",
            PerformanceMetric.ProfitFactor => "Both periods need finite factors.",
            _ => "Both periods need complete values."
        };
        return new(label, Format(d.Current, c), previous, change, d.Direction, (note + " " + reason).Trim(),
            !Comparing ? "" : $"Previous {previous}" + (reason.Length == 0 ? $" · Change {change}" : ""),
            d.Current < 0, Comparing);
    }

    private PlotPoint[] Daily(PerformancePeriod period, bool previous, CancellationToken token)
    {
        if (!period.IsComplete) return [];
        return period.Days.Select((day, i) =>
        {
            token.ThrowIfCancellationRequested();
            string label = string.Create(CalendarDateFormat.Current,
                $"{(previous ? "Previous" : "Current")} · Day {i + 1} · {day.Date:dd MMM yyyy}");
            return new PlotPoint(day.Cumulative!.Value, new(label,
                $"{label} · New York\nDaily {Money(day.Realized)} · Cumulative {Money(day.Cumulative)}\n" +
                $"{Count(day.Cohort.TradeIds.Count, "Trade")} closed on this date · {Basis(period)}", day.Cohort, previous)
                { Day = day.Date });
        }).ToArray();
    }

    private string EpisodeDetail(DrawdownEpisode e) =>
        $"Peak {Money(e.Peak?.Cumulative ?? 0m)} · {Time(e.PeakTime)}{(e.Peak is null ? " (baseline)" : "")}\n" +
        $"First below peak {Time(e.FirstUnderwater.Instant)} · Trough {Money(-e.Depth)} at {Time(e.Trough.Instant)}\n" +
        (e.Recovery is null ? $"Ongoing at {Time(e.Last.Instant)}" : $"Recovered {Time(e.Last.Instant)}") +
        $" · {Count(e.ActiveDays, "trading day")} · elapsed {e.Elapsed:c} · New York";

    private PlotPoint[] Closes(PerformancePeriod period, CancellationToken token)
    {
        int episode = 0;
        return period.Observations.Select((point, i) =>
        {
            token.ThrowIfCancellationRequested();
            while (episode < period.Episodes.Count && point.Instant > period.Episodes[episode].Last.Instant) episode++;
            var detail = episode < period.Episodes.Count && point.Instant >= period.Episodes[episode].FirstUnderwater.Instant
                ? Episodes[episode].Details : "At the high-water mark.";
            string label = $"Close {i + 1} · {Time(point.Instant)}";
            return new PlotPoint(point.Drawdown, new(label,
                $"{label} · {Count(point.Cohort.TradeIds.Count, "Trade")}\nDrawdown {Money(point.Drawdown)} · Cumulative {Money(point.Cumulative)}\n{detail}",
                point.Cohort) { Close = point.Instant });
        }).ToArray();
    }
}
