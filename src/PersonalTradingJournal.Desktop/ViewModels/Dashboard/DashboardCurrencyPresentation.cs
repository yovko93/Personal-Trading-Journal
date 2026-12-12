using System.Globalization;
using PersonalTradingJournal.Application.Analytics;

namespace PersonalTradingJournal.Desktop.ViewModels.Dashboard;

public sealed record DashboardCard(string Label, DashboardNumber Number, string Explanation,
    bool IsEstimated = false, string Date = "", WinRatePresentation? Ring = null, ProfitFactorPresentation? Factor = null,
    AverageWinLossPresentation? Averages = null, decimal? PnlValue = null, string Coverage = "")
{
    public string Value => Number.TextAt(1);
}

public interface IOutcomeRingPresentation
{
    bool IsAvailable { get; }
    decimal WinsShare { get; }
    decimal LossesShare { get; }
    decimal BreakEvenShare { get; }
    string Description { get; }
}

public sealed record WinRatePresentation(PnlMetrics? Metrics) : IOutcomeRingPresentation
{
    public bool IsEmpty => Metrics is null || Metrics.Coverage.ClosedTradeCount == 0;
    public bool IsAvailable => Metrics is { WinRatePercent: not null, Coverage.ClosedTradeCount: > 0 };
    public decimal WinsShare => IsAvailable ? (decimal)Metrics!.KnownWins / Metrics.Coverage.ClosedTradeCount : 0m;
    public decimal LossesShare => IsAvailable ? (decimal)Metrics!.KnownLosses / Metrics.Coverage.ClosedTradeCount : 0m;
    public decimal BreakEvenShare => IsAvailable ? (decimal)Metrics!.KnownBreakEvens / Metrics.Coverage.ClosedTradeCount : 0m;
    public DashboardNumber Wins => DashboardNumber.Count(Metrics?.KnownWins ?? 0, IsAvailable || IsEmpty ? " wins" : " known wins");
    public DashboardNumber Losses => DashboardNumber.Count(Metrics?.KnownLosses ?? 0, IsAvailable || IsEmpty ? " losses" : " known losses");
    public DashboardNumber BreakEvens => DashboardNumber.Count(Metrics?.KnownBreakEvens ?? 0, " break-even");
    public DashboardNumber Percentage => IsEmpty ? new(0, "0", "%") : new(IsAvailable ? Metrics!.WinRatePercent : null, "N1", "%");
    public string WinsText => Wins.TextAt(1);
    public string LossesText => Losses.TextAt(1);
    public string BreakEvensText => BreakEvens.TextAt(1);
    public bool HasBreakEvens => Metrics?.KnownBreakEvens > 0;
    public string Value => Percentage.TextAt(1);
    public string Description => IsAvailable
        ? $"Win rate {Value}. {Metrics!.KnownWins} wins, {Metrics.KnownLosses} losses, {Metrics.KnownBreakEvens} break-even Trades.{(Metrics.IsEstimated ? " Estimated — commission/fees unknown." : "")}"
        : IsEmpty ? "No closed Trades. Zero counts and 0% are empty-display values; no win rate has been calculated."
        : "Win rate unavailable: incomplete outcome coverage. Counts show known outcomes only.";
}

public sealed record ProfitFactorPresentation(PnlMetrics? Metrics, string Currency) : IOutcomeRingPresentation
{
    public bool IsEmpty => Metrics is null || Metrics.Coverage.ClosedTradeCount == 0;
    public bool HasCompleteEconomics => Metrics?.Coverage.Status == MetricCoverageStatus.Complete;
    public decimal? Profit => IsEmpty ? 0m : HasCompleteEconomics ? Metrics!.KnownProfitSum : null;
    public decimal? Loss => IsEmpty ? 0m : HasCompleteEconomics ? Metrics!.KnownLossMagnitude : null;
    public bool IsAvailable => HasCompleteEconomics && (Profit > 0m || Loss > 0m);
    // Normalize before adding so two individually valid decimal sums cannot overflow their visual denominator.
    public decimal WinsShare
    {
        get
        {
            if (!IsAvailable) return 0m;
            decimal profit = Profit!.Value, loss = Loss!.Value, scale = Math.Max(profit, loss);
            return (profit / scale) / (profit / scale + loss / scale);
        }
    }
    public decimal LossesShare => IsAvailable ? 1m - WinsShare : 0m;
    public decimal BreakEvenShare => 0m;
    public DashboardNumber FactorNumber => new(Metrics?.ProfitFactor.Value);
    public DashboardNumber ProfitAmount => DashboardNumber.Money(Profit, Currency);
    public DashboardNumber LossAmount => DashboardNumber.Money(Loss, Currency);
    public string Value => FactorNumber.TextAt(1);
    public string ProfitText => ProfitAmount.TextAt(1);
    public string LossText => LossAmount.TextAt(1);
    public string Description => $"Profit Factor {Value}: winning EffectiveNet {ProfitText}; absolute losing EffectiveNet {LossText}. " +
        $"{(IsEmpty ? "No closed Trades." : Metrics!.ProfitFactor.Status.ToString())}" +
        (Metrics?.IsEstimated == true ? " Estimated — commission/fees unknown." : "");
}
public sealed record DashboardChartRow(DateOnly Date, decimal? Value, bool IsEstimated, string Currency, string Coverage, int TradeCount)
{
    public string AmountText => DashboardCurrencyPresentation.Money(Value, Currency);
    public string TradeCountText => $"{TradeCount.ToString(CultureInfo.CurrentCulture)} Trades";
    public string Description => $"{Date:yyyy-MM-dd}: {AmountText} · {TradeCountText}{(IsEstimated ? " · estimated — unknown costs use Gross as Net" : "")} · {Coverage}";
}

public sealed class DashboardCurrencyPresentation
{
    public DashboardCurrencyPresentation(CurrencyTradeMetrics? source, DateOnly? periodStart = null)
    {
        Source = source;
        PeriodStart = periodStart ?? source?.DailyPnl.FirstOrDefault()?.NewYorkDate;
        PnlMetrics? net = source?.Metrics.EffectiveNet;
        string note = net is null ? "No closed Trades in this scope. No currency or economics are inferred." : Coverage(net);
        bool estimated = net?.IsEstimated == true;
        DailyPnl = (source?.DailyPnl ?? []).Select(p => Row(p, Currency)).ToArray();
        CumulativePnl = (source?.CumulativeRealizedPnl ?? []).Select(p => Row(p, Currency)).ToArray();
        // Do not rank a known subset as a complete Best/Worst result. Earliest date wins ties.
        bool rankable = DailyPnl.Count > 0 && DailyPnl.All(p => p.Value.HasValue);
        BestDay = rankable ? DailyPnl.OrderByDescending(p => p.Value).ThenBy(p => p.Date).First() : null;
        WorstDay = rankable ? DailyPnl.OrderBy(p => p.Value).ThenBy(p => p.Date).First() : null;
        var coverage = net?.Coverage;
        TradeRankingCoverage = coverage?.Status == MetricCoverageStatus.Partial
            ? $"P&L available for {coverage.KnownTradeCount} of {coverage.ClosedTradeCount} closed trades."
            : "";
        BestTrade = new("Best Trade", source?.BestTrade, coverage, TradeRankingCoverage);
        WorstTrade = new("Worst Trade", source?.WorstTrade, coverage, TradeRankingCoverage);
        var averages = new AverageWinLossPresentation(net, Currency);
        var winRate = new WinRatePresentation(net);
        var profitFactor = new ProfitFactorPresentation(net, Currency);
        int closed = source?.Metrics.ClosedTradeCount ?? 0;
        int rTradeCount = source?.AverageRTradeCount ?? 0;
        string rCoverage = $"{rTradeCount:N0} of {closed:N0} closed {(closed == 1 ? "trade" : "trades")}";
        string rExplanation = rTradeCount > 0 && source?.AverageR is null
            ? "The calculated Avg R is outside the displayable range."
            : "Avg R averages verified Net P&L divided by Initial Risk per eligible Trade.";
        Cards = [
            new("Net P&L", DashboardNumber.Money(IsEmpty ? 0m : net!.Total, Currency, "—"), note, estimated,
                PnlValue: IsEmpty ? 0m : net!.Total),
            new("Win Rate", winRate.Percentage, note, estimated, Ring: winRate),
            new("Profit Factor", profitFactor.FactorNumber, $"{note} · {net?.ProfitFactor.Status}", estimated, Factor: profitFactor),
            new("Avg Win / Avg Loss", averages.RatioNumber, averages.Description, estimated, Averages: averages),
            DayCard("Best Day", BestDay),
            DayCard("Worst Day", WorstDay),
            new("Total Trades", DashboardNumber.Count(closed), "Fully closed Trades in this period and currency; excludes open and partially exited Trades."),
            new("Avg R", new(source?.AverageR, "+0.00;-0.00;0.00", "R", "Unavailable"),
                $"{rCoverage} have recorded Initial Risk and verified Net P&L. {rExplanation}",
                Coverage: rCoverage)
        ];
        int setupsUsed = source?.Setups.Count(group => group.TradingSetupId.HasValue) ?? 0;
        int unassigned = source?.Setups.FirstOrDefault(group => group.TradingSetupId is null)?.Metrics.ClosedTradeCount ?? 0;
        SetupCoverage = new(setupsUsed, closed, unassigned, Currency);
    }

    public CurrencyTradeMetrics? Source { get; }
    public bool IsEmpty => Source is null || !Source.HasClosedTrades;
    public DateOnly? PeriodStart { get; }
    public string Currency => Source?.Currency ?? "";
    public IReadOnlyList<DashboardCard> Cards { get; }
    public IReadOnlyList<DashboardChartRow> DailyPnl { get; }
    public IReadOnlyList<DashboardChartRow> CumulativePnl { get; }
    public DashboardChartRow? BestDay { get; }
    public DashboardChartRow? WorstDay { get; }
    public DashboardTradeHighlight BestTrade { get; }
    public DashboardTradeHighlight WorstTrade { get; }
    public string TradeRankingCoverage { get; }
    public DashboardSetupCoverage SetupCoverage { get; }
    public string SetupSummary => SetupCoverage.TextAt(1);
    public string CoverageNote => Source is null ? "No closed Trades in this scope." : Coverage(Source.Metrics.EffectiveNet);
    public static string Money(decimal? value, string currency) => value is { } amount ? $"{amount:N2} {currency}".TrimEnd() : "—";
    private DashboardCard DayCard(string label, DashboardChartRow? day) => new(label,
        DashboardNumber.Money(day?.Value, Currency), day?.Description ?? "Unavailable: no closed Trades or incomplete daily outcome coverage.",
        day?.IsEstimated == true, day?.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture) ?? "", PnlValue: day?.Value);
    private static string Coverage(PnlMetrics metrics) =>
        $"{(metrics.IsEstimated ? "Estimated — commission/fees unknown; Gross used as Net" : metrics.Basis == PnlBasis.Gross ? "Gross" : "Verified Net")} · " +
        $"{metrics.Coverage.KnownTradeCount}/{metrics.Coverage.ClosedTradeCount} available · {metrics.EstimatedTradeCount} estimated · {metrics.Coverage.Status}";
    private static DashboardChartRow Row(PnlChartPoint point, string currency) =>
        new(point.NewYorkDate, point.Metrics.EffectiveNet.Total, point.Metrics.EffectiveNet.IsEstimated,
            currency, Coverage(point.Metrics.EffectiveNet), point.Metrics.ClosedTradeCount);
}
