using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Analytics.Performance;

/// <summary>Account/instrument restrictions are applied at the read boundary, before projection.
/// No arbitrary execution order is inferred within a close instant.</summary>
public static class PerformanceCalculator
{
    public static PerformanceReport Calculate(PerformanceQuery query, IEnumerable<TradeAnalyticsFact> facts,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(facts);
        token.ThrowIfCancellationRequested();
        List<TradeAnalyticsFact> current = [], previous = [];
        HashSet<Guid> identities = [];
        int open = 0;
        foreach (var fact in facts)
        {
            token.ThrowIfCancellationRequested();
            DashboardMetricCalculator.Validate(fact);
            if (!identities.Add(fact.TradeId))
                throw new ArgumentException("Expected one observation per Trade.", nameof(facts));
            if (fact.Currency != query.Currency) continue;
            if (fact.Status == TradeStatus.Open) { open++; continue; }
            if (Contains(query.Current, fact)) current.Add(fact);
            else if (query.Previous is { } prior && Contains(prior, fact)) previous.Add(fact);
        }
        return new(query, Summarize(query.Current, current, token),
            query.Previous is null ? null : Summarize(query.Previous, previous, token), open);
    }

    private static bool Contains(DashboardAnalyticsQuery range, TradeAnalyticsFact fact) =>
        fact.ClosedAtUtc >= range.ClosedFromUtc && fact.ClosedAtUtc < range.ClosedBeforeUtc;

    private static PerformancePeriod Summarize(DashboardAnalyticsQuery range, List<TradeAnalyticsFact> rows,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Match Dashboard's summation order for Avg R. Tied closes still form one observation.
        rows.Sort((a, b) =>
        {
            int time = Nullable.Compare(a.ClosedAtUtc, b.ClosedAtUtc);
            return time != 0 ? time : a.TradeId.CompareTo(b.TradeId);
        });
        var metrics = new PnlAccumulator(PnlBasis.EffectiveNet);
        List<CloseOutcomes> outcomes = [];
        var days = new List<PerformanceDay>();
        var observations = new List<CloseObservation>();
        decimal cumulative = 0, high = 0;
        int missingCosts = 0;
        bool incomplete = false;
        foreach (var day in rows.GroupBy(r => range.GetCloseDate(r.ClosedAtUtc!.Value)))
        {
            token.ThrowIfCancellationRequested();
            List<Guid> dayIds = [];
            decimal daily = 0;
            int evaluated = 0;
            foreach (var instant in day.GroupBy(r => r.ClosedAtUtc!.Value))
            {
                List<Guid> ids = [];
                int positive = 0, negative = 0;
                decimal movement = 0;
                foreach (var trade in instant)
                {
                    token.ThrowIfCancellationRequested();
                    dayIds.Add(trade.TradeId);
                    ids.Add(trade.TradeId);
                    var effective = EffectiveNetPnL.Resolve(trade.Status, trade.GrossPnL, trade.NetPnL);
                    if (trade.TotalCosts is null) missingCosts++;
                    metrics.Add(effective.Value, effective.IsEstimated);
                    if (effective.Value is not { } amount) { incomplete = true; continue; }

                    evaluated++;
                    movement += amount;
                    if (amount > 0) positive++;
                    if (amount < 0) negative++;
                }

                outcomes.Add(new(positive, negative, ids.Count));
                daily += movement;
                if (incomplete) continue;
                cumulative += movement;
                high = Math.Max(high, cumulative);
                observations.Add(new(instant.Key, days.Count + 1, cumulative, cumulative - high, new(ids)));
            }
            days.Add(new(day.Key, evaluated == dayIds.Count ? daily : null,
                incomplete ? null : cumulative, new(dayIds.Count, evaluated), new(dayIds)));
        }

        // A missing movement invalidates the period's path. Never join across it or
        // claim that an episode at the end of the known prefix is still underwater.
        if (incomplete) observations.Clear();
        var result = metrics.Snapshot(rows.Count);
        if (observations.Count > 0 && observations[^1].Cumulative != result.Total)
            throw new InvalidOperationException("Closing observations do not reconcile to realized P&L.");
        var averageR = DashboardMetricCalculator.CalculateAverageR(rows);
        return new(range, new(rows.Select(t => t.TradeId)), result, missingCosts, days.AsReadOnly(),
            observations.AsReadOnly(), Episodes(observations, token),
            result.Total.HasValue ? LongestStreak(outcomes, static group => group.Wins, token) : null,
            result.Total.HasValue ? LongestStreak(outcomes, static group => group.Losses, token) : null)
        {
            AverageR = averageR.Value,
            AverageRTradeCount = averageR.Count
        };
    }

    private readonly record struct CloseOutcomes(int Wins, int Losses, int Total);

    private static int? LongestStreak(List<CloseOutcomes> outcomes, Func<CloseOutcomes, int> countMatches,
        CancellationToken token)
    {
        int longestPossible = 0, longestTail = 0;
        foreach (var group in outcomes)
        {
            token.ThrowIfCancellationRequested();
            int matches = countMatches(group);
            // Putting all matches first extends the preceding run. Putting them last
            // leaves the longest possible tail for the following close instant.
            longestPossible = Math.Max(longestPossible, longestTail + matches);
            longestTail = matches == group.Total ? longestTail + matches : matches;
        }
        if (longestPossible <= 1) return longestPossible;

        // Can any ordering keep every run shorter than the maximum? With k breaks,
        // there are k slots before the final tail. Fill those slots first, including
        // the run carried in from the previous instant, to minimize the next tail.
        int limit = longestPossible - 1;
        long shortestTail = 0;
        foreach (var group in outcomes)
        {
            token.ThrowIfCancellationRequested();
            int matches = countMatches(group);
            int breaks = group.Total - matches;
            shortestTail = Math.Max(0L, shortestTail + matches - (long)breaks * limit);
            if (shortestTail > limit) return longestPossible;
        }
        return null;
    }

    private static IReadOnlyList<DrawdownEpisode> Episodes(List<CloseObservation> path, CancellationToken token)
    {
        List<DrawdownEpisode> result = [];
        CloseObservation? peak = null, start = null, trough = null;
        List<Guid> contributors = [];
        foreach (var point in path)
        {
            token.ThrowIfCancellationRequested();
            if (point.Drawdown < 0)
            {
                start ??= point;
                if (trough is null || point.Drawdown < trough.Drawdown) trough = point;
                contributors.AddRange(point.Cohort.TradeIds);
                continue;
            }

            if (start is not null)
            {
                contributors.AddRange(point.Cohort.TradeIds);
                result.Add(new(peak, start, trough!, point, point, new(contributors)));
                start = trough = null;
                contributors.Clear();
            }
            peak = point; // Including an exact return or a subsequent touch at the same high.
        }
        if (start is not null)
            result.Add(new(peak, start, trough!, null, path[^1], new(contributors)));
        return result.AsReadOnly();
    }
}
