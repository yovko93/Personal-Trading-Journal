using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.ViewModels.Performance;

public sealed record ComparisonRow(string Label, string Current, string Previous, string Change,
    ChangeDirection Direction, string Note, string PriorLine, bool Negative, bool Comparing)
{
    // ItemsControl uses this as the accessible name of the row in both layouts.
    public override string ToString() => Comparing
        ? $"{Label}. Current {Current}. Previous {Previous}. Change {Change}"
        : $"{Label}. Current {Current}";
}

// Built on the report worker, then inspected on the UI thread. Keep selection identity
// independent of the text cache, including when WPF asks for just a picker label.
public abstract class PerformanceTarget(TradeIdCohort cohort, int index, bool previous = false)
{
    private string? _label, _details;
    public string Label => _label ??= FormatLabel();
    public string Details => _details ??= FormatDetails();
    protected abstract string FormatLabel();
    protected abstract string FormatDetails();
    public TradeIdCohort Cohort { get; } = cohort;
    public bool Previous { get; } = previous;
    internal int Index { get; } = index;
    internal virtual DateOnly? Day => null;
    internal virtual DateTimeOffset? Close => null;
    internal virtual DrawdownEpisode? Episode => null;
    internal virtual (int First, int Last)? CloseRange => null;

    public override string ToString() => Label;

    // Each series has a unique, chronological key. Locate the candidate before
    // comparing membership so restoring a late selection does not scan the UI list.
    internal int FindIndex<T>(IReadOnlyList<T> series, Func<T, PerformanceTarget> target)
    {
        int first = 0, last = series.Count - 1;
        while (first <= last)
        {
            int mid = first + (last - first) / 2;
            var candidate = target(series[mid]);
            int order = Day is not null ? Nullable.Compare(candidate.Day, Day)
                : Nullable.Compare(candidate.Close ?? candidate.Episode?.FirstUnderwater.Instant,
                    Close ?? Episode?.FirstUnderwater.Instant);
            if (order == 0) return SameSelection(candidate) ? mid : -1;
            if (order < 0) first = mid + 1;
            else last = mid - 1;
        }
        return -1;
    }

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
    public string ChangeHeading { get; } = "";
    public bool HasExplanation => ChangeHeading.Length != 0;
    public string ChangeExplanation { get; } = "";
    public string AverageR { get; }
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
        token.ThrowIfCancellationRequested();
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
        Current = new PeriodTarget(Scope, c.Cohort, false);
        if (p is not null) Previous = new PeriodTarget(Range(p.Range), p.Cohort, true);
        var rows = Enum.GetValues<PerformanceMetric>().ToDictionary(m => m, BuildRow);
        Rows = rows.Values.ToArray();
        Cards = [rows[PerformanceMetric.Realized], rows[PerformanceMetric.Expectancy],
            rows[PerformanceMetric.ProfitFactor], rows[PerformanceMetric.Drawdown]];
        LongestRecovery = rows[PerformanceMetric.Recovery].Current;
        if (report.ExplainChange() is { } change)
        {
            ChangeHeading = $"Realized P&L change   {Signed(change.Total)}";
            ChangeExplanation = $"{Signed(change.FromTradeCount)} · Trade count at the previous average\n" +
                $"{Signed(change.FromAverage)} · Average P&L per Trade at the current count";
        }
        AverageR = $"Current   {RiskResult(c)}" + (p is null ? "" : $"\nPrevious   {RiskResult(p)}");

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
        token.ThrowIfCancellationRequested();
        Episodes = BuildEpisodes(c, token);
        Ongoing = c.Ongoing is null ? null : Episodes[^1];
        Deepest = Episodes.MaxBy(t => t.Episode!.Depth);
        var longest = c.LongestCompleted;
        Longest = longest is null ? null : Episodes.First(t => ReferenceEquals(t.Episode, longest));
        Drawdown = new(Closes(c, token), [], report.Query.Currency, true,
            $"Max {Money(-c.MaxDrawdown)} · {Count(c.Episodes.Count, "episode")}. {DrawdownNote}");
        token.ThrowIfCancellationRequested();
    }

    private string Signed(decimal amount)
    {
        string sign = amount > 0 ? "+" : "";
        return amount != 0 && Math.Abs(amount) < .005m
            ? $"{sign}{amount:G2} {Report.Query.Currency}" : sign + Money(amount);
    }

    private static string RiskResult(PerformancePeriod period)
    {
        int closed = period.Metrics.Coverage.ClosedTradeCount;
        int eligible = period.AverageRTradeCount;
        string value = period.AverageR switch
        {
            null when closed == 0 => "No closed Trades",
            null when period.Metrics.VerifiedTradeCount == 0 => "No verified Net",
            null when eligible == 0 => "No positive Initial Risk on verified Trades",
            null => "Outside display range",
            decimal r when r != 0 && Math.Abs(r) < .005m => $"{(r > 0 ? "+" : "")}{r:G2}R",
            decimal r => $"{r:+0.00;-0.00;0.00}R"
        };
        return $"{value} · {eligible:N0}/{closed:N0} eligible";
    }

    private PerformanceTarget[] BuildEpisodes(PerformancePeriod period, CancellationToken token)
    {
        var targets = new PerformanceTarget[period.Episodes.Count];
        int cursor = 0;
        // A single episode or a stretch at the high-water mark can span the whole history.
        int AdvanceTo(DateTimeOffset boundary)
        {
            while (period.Observations[cursor].Instant < boundary)
            {
                token.ThrowIfCancellationRequested();
                cursor++;
            }
            return cursor;
        }

        for (int i = 0; i < targets.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var e = period.Episodes[i];
            // Both collections are chronological. The preceding peak is context only.
            int first = AdvanceTo(e.FirstUnderwater.Instant);
            int last = AdvanceTo(e.Last.Instant);
            targets[i] = new EpisodeTarget(e, i, (first, last), Report.Query.Currency);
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
        string reason = d.Change.HasValue || !Comparing ? ""
            : d.Current.HasValue && d.Previous.HasValue ? "The change is outside the displayable decimal range."
            : metric switch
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
            return new PlotPoint(day.Cumulative!.Value,
                new DayTarget(day, i, previous, Report.Query.Currency, Basis(period)));
        }).ToArray();
    }

    private PlotPoint[] Closes(PerformancePeriod period, CancellationToken token)
    {
        int episode = 0;
        var points = new PlotPoint[period.Observations.Count];
        for (int i = 0; i < points.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var point = period.Observations[i];
            var target = episode < Episodes.Count ? Episodes[episode] : null;
            var range = target?.CloseRange;
            points[i] = new(point.Drawdown, new CloseTarget(point, i, Report.Query.Currency,
                i >= range?.First ? target : null));
            if (i == range?.Last) episode++;
        }
        return points;
    }

    private sealed class PeriodTarget(string details, TradeIdCohort cohort, bool previous)
        : PerformanceTarget(cohort, -1, previous)
    {
        protected override string FormatLabel() => Previous ? "Previous period" : "Current period";
        protected override string FormatDetails() => details;
    }

    private abstract class ObservationTarget(TradeIdCohort cohort, int index, string currency, bool previous = false)
        : PerformanceTarget(cohort, index, previous)
    {
        protected string Money(decimal? amount) => DashboardCurrencyPresentation.Money(amount, currency);
    }

    private sealed class DayTarget(PerformanceDay day, int index, bool previous, string currency, string basis)
        : ObservationTarget(day.Cohort, index, currency, previous)
    {
        internal override DateOnly? Day => day.Date;
        protected override string FormatLabel() => string.Create(CalendarDateFormat.Current,
            $"{(Previous ? "Previous" : "Current")} · Day {Index + 1} · {day.Date:dd MMM yyyy}");
        protected override string FormatDetails() =>
            $"{Label} · New York\nDaily {Money(day.Realized)} · Cumulative {Money(day.Cumulative)}\n" +
            $"{Count(Cohort.TradeIds.Count, "Trade")} closed on this date · {basis}";
    }

    private sealed class EpisodeTarget(DrawdownEpisode e, int index, (int First, int Last) range, string currency)
        : ObservationTarget(e.Cohort, index, currency)
    {
        internal override DrawdownEpisode Episode => e;
        internal override (int First, int Last)? CloseRange => range;
        protected override string FormatLabel() =>
            $"#{Index + 1} · {Money(-e.Depth)} · {Count(e.ActiveDays, "trading day")} · " +
            $"{(e.Recovery is null ? "Ongoing" : "Recovered")} · {Time(e.FirstUnderwater.Instant)}";
        protected override string FormatDetails() =>
            $"Peak {Money(e.Peak?.Cumulative ?? 0m)} · {Time(e.PeakTime)}{(e.Peak is null ? " (baseline)" : "")}\n" +
            $"First below peak {Time(e.FirstUnderwater.Instant)} · Trough {Money(-e.Depth)} at {Time(e.Trough.Instant)}\n" +
            (e.Recovery is null ? $"Ongoing at {Time(e.Last.Instant)}" : $"Recovered {Time(e.Last.Instant)}") +
            $" · {Count(e.ActiveDays, "trading day")} · elapsed {e.Elapsed:c} · New York";
    }

    private sealed class CloseTarget(CloseObservation point, int index, string currency, PerformanceTarget? episode)
        : ObservationTarget(point.Cohort, index, currency)
    {
        internal override DateTimeOffset? Close => point.Instant;
        protected override string FormatLabel() => $"Close {Index + 1} · {Time(point.Instant)}";
        protected override string FormatDetails() =>
            $"{Label} · {Count(Cohort.TradeIds.Count, "Trade")}\nDrawdown {Money(point.Drawdown)} · Cumulative {Money(point.Cumulative)}\n" +
            (episode?.Details ?? "At the high-water mark.");
    }
}
