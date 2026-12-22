namespace PersonalTradingJournal.Desktop.ViewModels.Breakdown;

public enum BreakdownChartMetric { Pnl, Trades, WinRate, Average, AverageR }

/// <summary>Display coordinates only. Raw decimal values and metrics remain unchanged.</summary>
public sealed record BreakdownChartRow(BreakdownGroupPresentation Group, decimal? Value, BreakdownChartMetric Metric,
    double Minimum, double Maximum)
{
    public double ZeroPosition => -Minimum / (Maximum - Minimum);
    public double? ValuePosition => Value is { } v ? ((double)v - Minimum) / (Maximum - Minimum) : null;
    public string MetricName => Metric switch
    {
        BreakdownChartMetric.Trades => "Eligible closed Trades",
        BreakdownChartMetric.WinRate => "Win Rate",
        BreakdownChartMetric.Average => "Average trade",
        BreakdownChartMetric.AverageR => "Avg R",
        _ => "Selected P&L"
    };
    public string ValueText => Value is null ? "— Unavailable" : Metric switch
    {
        BreakdownChartMetric.Trades => $"{Group.Metrics.Trades:N0} Trades",
        BreakdownChartMetric.WinRate => Group.Metrics.WinRate,
        BreakdownChartMetric.AverageR => Group.Metrics.AverageR,
        BreakdownChartMetric.Average => Group.Metrics.Average,
        _ => (Value >= .005m ? "+" : "") + Group.Metrics.Pnl
    };
    public string Sample
    {
        get
        {
            var count = Metric == BreakdownChartMetric.AverageR
                ? Group.Source.Metrics.AverageRTradeCount : Group.Source.Metrics.Selected.EvaluableTradeCount;
            string label = Metric == BreakdownChartMetric.AverageR ? $"{count}/{Group.Metrics.Trades} with R inputs"
                : $"{Group.Metrics.Trades} trades";
            return count is > 0 and < 20 ? $"{label} · Small sample" : label;
        }
    }
    public string AccessibleDescription => $"{Group.Label}. {MetricName}: {ValueText}. {Sample}. {Group.Metrics.Coverage}. " +
        (Metric == BreakdownChartMetric.AverageR ? Group.Metrics.RiskDetails : Group.Metrics.UnavailableExplanation);
}

public sealed class BreakdownChartPresentation
{
    public BreakdownChartPresentation(IReadOnlyList<BreakdownGroupPresentation> groups, BreakdownChartMetric metric,
        string currency, string basis)
    {
        Metric = metric;
        Title = metric switch
        {
            BreakdownChartMetric.Trades => "Eligible closed Trades by group · count",
            BreakdownChartMetric.WinRate => "Win Rate by group · %",
            BreakdownChartMetric.Average => $"Average trade by group · {currency} · {basis}",
            BreakdownChartMetric.AverageR => "Avg R by group · verified Net / Initial Risk",
            _ => $"Selected P&L by group · {currency} · {basis}"
        };
        // Convert only for geometry. Double safely spans the entire decimal range, including min/max together.
        double min = 0, max = metric == BreakdownChartMetric.WinRate ? 100 : 0;
        if (metric != BreakdownChartMetric.WinRate)
            foreach (var group in groups)
                if (Value(group) is { } value) { min = Math.Min(min, (double)value); max = Math.Max(max, (double)value); }
        if (min == max) max = 1; // Known zero and empty/unavailable populations have a finite zero-origin scale.
        Minimum = min; Maximum = max;
        Rows = groups.Select(g => new BreakdownChartRow(g, Value(g), metric, min, max)).ToArray();
        AxisDescription = metric switch
        {
            BreakdownChartMetric.WinRate => "Common scale: 0–100%. — means unavailable, not 0%.",
            BreakdownChartMetric.Trades => $"Common scale: 0 to {max:N0} Trades. Zero baseline shown.",
            BreakdownChartMetric.AverageR => $"Common scale: {min:G4} to {max:G4} R. Verified Net and positive Initial Risk only.",
            _ => $"Common scale: {min:G4} to {max:G4} {currency}. Zero baseline shown; — means unavailable."
        };
        EmptyMessage = groups.Count == 0 ? "No matching groups to compare." : "";

        decimal? Value(BreakdownGroupPresentation g) => metric switch
        {
            BreakdownChartMetric.Trades => g.Metrics.Trades,
            BreakdownChartMetric.WinRate => g.Source.Metrics.Selected.WinRatePercent,
            BreakdownChartMetric.Average => g.Source.Metrics.Selected.AverageTrade.Value,
            BreakdownChartMetric.AverageR => g.Source.Metrics.AverageR,
            _ => g.Source.Metrics.Selected.Total
        };
    }
    public BreakdownChartMetric Metric { get; }
    public string Title { get; }
    public string AxisDescription { get; }
    public string EmptyMessage { get; }
    public double Minimum { get; }
    public double Maximum { get; }
    public IReadOnlyList<BreakdownChartRow> Rows { get; }
}

public sealed record BreakdownGroupDetails(BreakdownGroupPresentation Group, string Context)
{
    public string ViewTradesLabel => $"View {Group.Metrics.Trades} trades →";
    public string Counts => $"{Group.Metrics.Trades} eligible · {Group.Source.Metrics.Selected.EvaluableTradeCount} financially evaluable";
    public string Outcomes => $"Known outcomes: {Group.Source.Metrics.Selected.Wins} wins · {Group.Source.Metrics.Selected.Losses} losses · {Group.Source.Metrics.Selected.BreakEvens} break-even";
    public string Averages => $"Average trade: {Group.Metrics.Average}\nAverage winner: {BreakdownMetricPresentation.Money(Group.Source.Metrics.Selected.AverageWin.Value, Group.Currency)}\nAverage loss (magnitude): {BreakdownMetricPresentation.Money(Group.Source.Metrics.Selected.AverageLoss.Value, Group.Currency)}";
    public string Performance => $"Selected P&L: {Group.Metrics.Pnl}\nWin Rate: {Group.Metrics.WinRate}\nProfit Factor: {Group.Metrics.ProfitFactor}";
    public string Classification => Group.Key.Grouping == Application.Analytics.Breakdown.BreakdownGrouping.TradingSetup
        ? $"Setup assigned: {Group.Source.Metrics.Data.SetupClassification.KnownTradeCount}/{Group.Metrics.Trades} · Unclassified: {Group.Source.Metrics.Data.UnclassifiedTradeCount} · Missing metadata: {Group.Source.Metrics.Data.UnavailableSetupMetadataCount}" : "";
}
