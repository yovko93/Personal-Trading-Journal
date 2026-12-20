using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Analytics;

/// <summary>Pure rules over authoritative facts. Never reconstructs economics from prices.</summary>
public static class DashboardMetricCalculator
{
    public static DashboardAnalyticsSnapshot Calculate(
        IEnumerable<TradeAnalyticsFact> trades,
        CancellationToken cancellationToken = default,
        Func<DateTimeOffset, DateOnly>? getCloseDate = null) => CalculateCore(trades, null, cancellationToken, getCloseDate);

    /// <summary>Reference metadata must cover the selected population; absent IDs are marked Missing.</summary>
    public static DashboardAnalyticsSnapshot Calculate(
        IEnumerable<TradeAnalyticsFact> trades,
        IReadOnlyCollection<TradingSetupAnalyticsReference> setupReferences,
        CancellationToken cancellationToken = default,
        Func<DateTimeOffset, DateOnly>? getCloseDate = null)
    {
        ArgumentNullException.ThrowIfNull(setupReferences);
        return CalculateCore(trades, setupReferences, cancellationToken, getCloseDate);
    }

    private static DashboardAnalyticsSnapshot CalculateCore(
        IEnumerable<TradeAnalyticsFact> trades,
        IReadOnlyCollection<TradingSetupAnalyticsReference>? setupReferences,
        CancellationToken cancellationToken,
        Func<DateTimeOffset, DateOnly>? getCloseDate)
    {
        ArgumentNullException.ThrowIfNull(trades);
        cancellationToken.ThrowIfCancellationRequested();
        getCloseDate ??= GetNewYorkCloseDate;
        Dictionary<Guid, TradingSetupAnalyticsReference>? references = null;
        if (setupReferences is not null)
        {
            references = new();
            foreach (TradingSetupAnalyticsReference reference in setupReferences)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reference is null || reference.TradingSetupId == Guid.Empty ||
                    string.IsNullOrWhiteSpace(reference.Name) || !references.TryAdd(reference.TradingSetupId, reference))
                    throw new ArgumentException("Provide one valid reference per Setup ID.", nameof(setupReferences));
            }
        }
        var selected = new List<TradeAnalyticsFact>();
        var identities = new HashSet<Guid>();
        foreach (TradeAnalyticsFact trade in trades)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Validate(trade);
            if (!identities.Add(trade.TradeId))
                throw new ArgumentException("Analytics requires one fact per Trade, not duplicate/join rows.", nameof(trades));
            selected.Add(trade);
        }

        var currencies = new List<CurrencyTradeMetrics>();
        foreach (var currency in selected.GroupBy(t => t.Currency, StringComparer.Ordinal)
                     .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            TradeAnalyticsFact[] closed = currency.Where(t => t.Status == TradeStatus.Closed)
                .OrderBy(t => t.ClosedAtUtc).ThenBy(t => t.TradeId).ToArray();
            var days = new List<DailyTradeMetrics>();
            var weeks = new List<WeeklyTradeMetrics>();
            var dailyPnl = new List<PnlChartPoint>();
            var cumulativePnl = new List<PnlChartPoint>();
            var cumulativeDays = new ClosedMetricsAccumulator();
            foreach (var day in closed.GroupBy(t => getCloseDate(t.ClosedAtUtc!.Value)).OrderBy(g => g.Key))
            {
                var period = new ClosedMetricsAccumulator();
                foreach (TradeAnalyticsFact trade in day)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    period.Add(trade);
                    cumulativeDays.Add(trade);
                }
                var metrics = new DailyTradeMetrics(day.Key, period.Snapshot(), cumulativeDays.Snapshot());
                days.Add(metrics);
                dailyPnl.Add(new(day.Key, metrics.Metrics));
                cumulativePnl.Add(new(day.Key, metrics.CumulativeMetrics));
            }
            var cumulativeWeeks = new ClosedMetricsAccumulator();
            foreach (var week in closed.GroupBy(t => GetWeekStartingMonday(getCloseDate(t.ClosedAtUtc!.Value)))
                         .OrderBy(g => g.Key))
            {
                var period = new ClosedMetricsAccumulator();
                foreach (TradeAnalyticsFact trade in week)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    period.Add(trade);
                    cumulativeWeeks.Add(trade);
                }
                weeks.Add(new(week.Key, period.Snapshot(), cumulativeWeeks.Snapshot()));
            }
            SetupTradeMetrics[] setups = closed.GroupBy(t => t.TradingSetupId)
                .OrderBy(g => g.Key)
                .Select(g =>
                {
                    var metrics = new SetupTradeMetrics(g.Key, Summarize(g.ToArray(), cancellationToken));
                    if (g.Key is not { } id || references is null) return metrics;
                    return references.TryGetValue(id, out TradingSetupAnalyticsReference? reference)
                        ? metrics with { Name = reference.Name, IsActive = reference.IsActive,
                            ReferenceStatus = SetupReferenceStatus.Available }
                        : metrics with { ReferenceStatus = SetupReferenceStatus.Missing };
                }).ToArray();
            var (best, worst) = FindTradeExtremes(closed, cancellationToken);
            var averageR = CalculateAverageR(closed);
            currencies.Add(new(currency.Key, currency.Count() - closed.Length,
                cumulativeDays.Snapshot(), days.AsReadOnly(), weeks.AsReadOnly(), Array.AsReadOnly(setups),
                dailyPnl.AsReadOnly(), cumulativePnl.AsReadOnly())
            {
                AverageR = averageR.Value,
                AverageRTradeCount = averageR.Count,
                BestTrade = best,
                WorstTrade = worst,
                RecentTrades = Array.AsReadOnly(closed.OrderByDescending(t => t.ClosedAtUtc)
                    .ThenBy(t => t.TradeId).Take(10).ToArray())
            });
        }

        return new(selected.Count, selected.Count(t => t.Status == TradeStatus.Open), currencies.AsReadOnly());
    }

    /// <summary>New York civil date of closure, not broker TradeDay or a futures-session rollover.</summary>
    public static DateOnly GetNewYorkCloseDate(DateTimeOffset closedAtUtc) =>
        DateOnly.FromDateTime(TradingTimePolicy.ConvertUtcToTradingTime(closedAtUtc).DateTime);

    public static DateOnly GetWeekStartingMonday(DateOnly newYorkDate) =>
        newYorkDate.AddDays(-(((int)newYorkDate.DayOfWeek + 6) % 7));

    internal static (decimal? Value, int Count) CalculateAverageR(IEnumerable<TradeAnalyticsFact> closed)
    {
        var trades = closed.Where(t => t.InitialRisk is > 0m && t.NetPnL.HasValue).ToArray();
        if (trades.Length == 0) return (null, 0);
        try
        {
            return (trades.Average(trade => trade.NetPnL!.Value / trade.InitialRisk!.Value), trades.Length);
        }
        catch (OverflowException)
        {
            // An individual ratio or intermediate total can exceed decimal even when the average fits.
            double average = trades.Average(trade => (double)trade.NetPnL!.Value / (double)trade.InitialRisk!.Value);
            return (Math.Abs(average) < (double)decimal.MaxValue ? (decimal)average : null, trades.Length);
        }
    }

    private static (TradeAnalyticsFact? Best, TradeAnalyticsFact? Worst) FindTradeExtremes(
        TradeAnalyticsFact[] orderedClosedTrades, CancellationToken token)
    {
        TradeAnalyticsFact? best = null, worst = null;
        decimal highest = 0m, lowest = 0m;
        // Already ordered by close time then ID. Keep the first Trade in a tie.
        foreach (var trade in orderedClosedTrades)
        {
            token.ThrowIfCancellationRequested();
            if (EffectiveNetPnL.Resolve(trade.Status, trade.GrossPnL, trade.NetPnL).Value is not { } value) continue;
            if (best is null || value > highest)
            {
                best = trade;
                highest = value;
            }
            if (worst is null || value < lowest)
            {
                worst = trade;
                lowest = value;
            }
        }
        return (best, worst);
    }

    private static ClosedTradeMetrics Summarize(TradeAnalyticsFact[] closed, CancellationToken token)
    {
        var accumulator = new ClosedMetricsAccumulator();
        foreach (TradeAnalyticsFact trade in closed)
        {
            token.ThrowIfCancellationRequested();
            accumulator.Add(trade);
        }
        return accumulator.Snapshot();
    }

    // Running accumulators avoid rescanning every prefix. Snapshots contain values, not mutable state.
    // The same M12.1 rules serve overall, Setup, daily, weekly and cumulative results.
    private sealed class ClosedMetricsAccumulator
    {
        private int _count, _unknownCosts;
        private readonly PnlAccumulator _gross = new(PnlBasis.Gross);
        private readonly PnlAccumulator _net = new(PnlBasis.Net);
        private readonly PnlAccumulator _effectiveNet = new(PnlBasis.EffectiveNet);
        public void Add(TradeAnalyticsFact trade)
        {
            _count = checked(_count + 1);
            if (!trade.TotalCosts.HasValue) _unknownCosts = checked(_unknownCosts + 1);
            _gross.Add(trade.GrossPnL);
            _net.Add(trade.NetPnL);
            EffectiveNetPnL effective = EffectiveNetPnL.Resolve(trade.Status, trade.GrossPnL, trade.NetPnL);
            _effectiveNet.Add(effective.Value, effective.IsEstimated);
        }
        public ClosedTradeMetrics Snapshot() => new(_count, _unknownCosts, _gross.Snapshot(_count),
            _net.Snapshot(_count), _effectiveNet.Snapshot(_count));
    }

    internal static void Validate(TradeAnalyticsFact trade)
    {
        ArgumentNullException.ThrowIfNull(trade);
        if (trade.TradeId == Guid.Empty || trade.TradingSetupId == Guid.Empty || !Enum.IsDefined(trade.Status))
            throw new ArgumentException("Analytics requires valid Trade/Setup identities and lifecycle status.", nameof(trade));
        if (string.IsNullOrWhiteSpace(trade.Currency) || trade.Currency != trade.Currency.Trim().ToUpperInvariant())
            throw new ArgumentException("Use the canonical historical pricing currency, not an inferred account currency.", nameof(trade));
        if (trade.OpenedAtUtc.Offset != TimeSpan.Zero ||
            trade.ClosedAtUtc is { } close && (close.Offset != TimeSpan.Zero || close < trade.OpenedAtUtc) ||
            (trade.Status == TradeStatus.Closed) != trade.ClosedAtUtc.HasValue)
            throw new ArgumentException("Analytics requires consistent lifecycle timestamps with zero UTC offsets.", nameof(trade));
        if (trade.TotalCosts < 0m ||
            trade.NetPnL.HasValue && (!trade.GrossPnL.HasValue || !trade.TotalCosts.HasValue) ||
            trade.Status == TradeStatus.Open && (trade.GrossPnL.HasValue || trade.NetPnL.HasValue))
            throw new ArgumentException("Use authoritative final P&L; unknown costs cannot supply Net and open Trades have no final P&L.", nameof(trade));
    }
}
