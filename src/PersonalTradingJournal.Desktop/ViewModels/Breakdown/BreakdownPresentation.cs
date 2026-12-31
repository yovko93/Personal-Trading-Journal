using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.ViewModels.Breakdown;

public enum BreakdownSortColumn { Group, Trades, WinRate, Pnl, Average, ProfitFactor, Coverage, AverageR }

/// <summary>Formatting only: never derive analytics from rows or enumerate contributing Trade IDs.</summary>
public sealed record BreakdownMetricPresentation(BreakdownMetrics Source, string Currency)
{
    public int Trades => Source.EligibleTradeCount;
    internal static string Money(decimal? value, string currency) =>
        value is decimal amount && amount != 0 && Math.Abs(amount) < .005m
            ? $"{(amount > 0 ? "+" : "")}{amount:G2} {currency}"
            : DashboardCurrencyPresentation.Money(value, currency);
    public string Pnl => Money(Source.Selected.Total, Currency);
    public string Average => Money(Source.Selected.AverageTrade.Value, Currency);
    public string AverageR => Source.AverageR switch
    {
        null => "—",
        decimal r when r != 0 && Math.Abs(r) < .005m => $"{(r > 0 ? "+" : "")}{r:G2}R",
        decimal r => $"{r:+0.00;-0.00;0.00}R"
    };
    public string RiskCoverage => $"{Source.AverageRTradeCount}/{Trades} with verified Net and positive Initial Risk";
    public string RiskSummary => $"Avg R {AverageR} · {Source.AverageRTradeCount}/{Trades} eligible";
    public string RiskDetails => $"Avg R {AverageR} · {RiskCoverage}" +
        (Source.AverageR is null && Source.AverageRTradeCount > 0 ? " · outside display range" : "");
    public string WinRate => Source.Selected.WinRatePercent switch
    {
        null => "—",
        > 0 and < .05m => $"<{.05m:N2}%",
        > 99.95m and < 100 => $">{99.95m:N2}%",
        .05m or 99.95m => $"{Source.Selected.WinRatePercent:N2}%",
        decimal rate => $"{rate:N1}%"
    };
    public string ProfitFactor => Source.Selected.ProfitFactor.Status == ProfitFactorStatus.NoLosses ? "∞"
        : Source.Selected.ProfitFactor.Value is not decimal factor ? "—"
        : factor is > 0 and < .005m ? $"{factor:G2}" : $"{factor:N2}";
    public string FactorExplanation => Source.Selected.ProfitFactor.Status switch
    {
        ProfitFactorStatus.NoLosses => "Unbounded: positive profit and no losses.",
        ProfitFactorStatus.AllBreakEven => "Undefined: all evaluable outcomes are break-even.",
        ProfitFactorStatus.NoTrades => "Unavailable: no closed Trades.",
        ProfitFactorStatus.IncompleteCoverage => "Unavailable: incomplete financial coverage.",
        _ => "Selected-basis profits divided by loss magnitude, with complete financial coverage."
    };
    public string UnavailableExplanation => Trades == 0 ? "No matching closed Trades."
        : Source.Selected.Coverage.UnknownTradeCount > 0 ? "Unavailable metrics require complete financial coverage; no partial total is shown."
        : "Win Rate uses all eligible closed Trades, including break-evens; average uses the same population and selected basis.";
    public string CoverageWarning => Trades == 0 || Source.Selected.Coverage.UnknownTradeCount > 0 ? UnavailableExplanation : "";
    public string Basis => Source.FinancialSources.Source switch
    {
        BreakdownFinancialSource.Net => "Net", BreakdownFinancialSource.NetGross => "Net/Gross",
        BreakdownFinancialSource.GrossFallback => "Gross fallback", BreakdownFinancialSource.Gross => "Gross",
        _ => "Unavailable"
    };
    public string Coverage => $"{Basis} · {Source.FinancialSources.EvaluableTradeCount}/{Trades} evaluable" +
        (Source.FinancialSources.GrossFallbackCount > 0 ? $" · {Source.FinancialSources.GrossFallbackCount} Gross fallback" : "") +
        (Source.FinancialSources.UnavailableCount > 0 ? $" · {Source.FinancialSources.UnavailableCount} unavailable" : "");
    public string CoverageDetails => $"Actual Net used: {Source.FinancialSources.NetUsedCount}; Gross fallback: {Source.FinancialSources.GrossFallbackCount}; " +
        $"explicit Gross used: {Source.FinancialSources.GrossUsedCount}; unavailable: {Source.FinancialSources.UnavailableCount}; " +
        $"missing total costs: {Source.Data.MissingCostTradeCount}. Gross fallback is not estimated Net. {UnavailableExplanation}";
    public bool IsSmallSample => Source.Selected.EvaluableTradeCount is > 0 and < 20;
    public string Sample => IsSmallSample ? "Small sample" : "";
}

public sealed record BreakdownGroupPresentation(BreakdownGroupMetrics Source, string Currency)
{
    public BreakdownGroupKey Key => Source.Key;
    public string Label { get; init; } = Source.Label;
    public BreakdownMetricPresentation Metrics { get; } = new(Source.Metrics, Currency);
    public string AccessibleDescription => $"{Label}. {Metrics.Trades} Trades. P&L {Metrics.Pnl}. Win Rate {Metrics.WinRate}. " +
        $"Average {Metrics.Average}. Profit Factor {Metrics.ProfitFactor}. {Metrics.FactorExplanation} {Metrics.Coverage}. {Metrics.Sample}";
}

public sealed record BreakdownPresentation(BreakdownAnalyticsSnapshot Source)
{
    public BreakdownMetricPresentation Summary { get; } = new(Source.Summary, Source.Query.Currency);
    public IReadOnlyList<BreakdownGroupPresentation> Rows { get; } = CreateRows(Source);

    private static BreakdownGroupPresentation[] CreateRows(BreakdownAnalyticsSnapshot source)
    {
        var seen = new HashSet<string>(source.Groups.Count, StringComparer.OrdinalIgnoreCase);
        var repeated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in source.Groups)
            if (!seen.Add(group.Label)) repeated.Add(group.Label);
        return source.Groups.Select(group =>
        {
            bool reserved = group.Key.Grouping == BreakdownGrouping.TradingSetup &&
                group.Label.Equals("Unclassified", StringComparison.OrdinalIgnoreCase);
            var label = group.Key.ReferenceId is Guid id && (reserved || repeated.Contains(group.Label))
                ? $"{group.Label} · {id:D}" : group.Label;
            return new BreakdownGroupPresentation(group, source.Query.Currency) { Label = label };
        }).ToArray();
    }
    public string GroupingNote => Source.Query.Grouping is BreakdownGrouping.EntryWeekday or BreakdownGrouping.EntryHour
        ? "Entry weekdays follow trading sessions. Entry hours use New York time. Filters use the closing session." : "";
    public string SetupCoverage => Source.Query.Grouping == BreakdownGrouping.TradingSetup
        ? $"Setup assigned: {Source.Summary.Data.SetupClassification.KnownTradeCount}/{Source.Summary.EligibleTradeCount} · " +
          $"Unclassified: {Source.Summary.Data.UnclassifiedTradeCount} · Missing Setup metadata: {Source.Summary.Data.UnavailableSetupMetadataCount}." : "";

    public IReadOnlyList<BreakdownGroupPresentation> Sort(BreakdownSortColumn? column, bool descending)
    {
        if (column is null)
        {
            if (Source.Query.Grouping is not (BreakdownGrouping.Account or BreakdownGrouping.Instrument or BreakdownGrouping.TradingSetup))
                return Rows;
            column = BreakdownSortColumn.Group;
            descending = false;
        }
        if (column is BreakdownSortColumn.Trades or BreakdownSortColumn.WinRate or BreakdownSortColumn.Pnl
            or BreakdownSortColumn.Average or BreakdownSortColumn.AverageR)
        {
            // Compute each numeric sort key once. Missing values stay last in both directions.
            var comparer = Comparer<decimal?>.Create((left, right) =>
            {
                if (!left.HasValue || !right.HasValue) return right.HasValue.CompareTo(left.HasValue);
                return descending ? right.Value.CompareTo(left.Value) : left.Value.CompareTo(right.Value);
            });
            return Rows.OrderBy(Value, comparer).ThenBy(row => row.Key).ToArray();
        }
        return Rows.Order(Comparer<BreakdownGroupPresentation>.Create((a, b) =>
        {
            int result;
            if (column == BreakdownSortColumn.Group)
                result = a.Key.Grouping is BreakdownGrouping.EntryWeekday or BreakdownGrouping.EntryHour or BreakdownGrouping.HoldingDuration
                    ? a.Key.CompareTo(b.Key) : StringComparer.OrdinalIgnoreCase.Compare(a.Label, b.Label);
            else if (column == BreakdownSortColumn.Coverage)
            {
                int ak = a.Source.Metrics.FinancialSources.EvaluableTradeCount, bk = b.Source.Metrics.FinancialSources.EvaluableTradeCount;
                int at = a.Metrics.Trades, bt = b.Metrics.Trades;
                bool am = at <= 0 || ak <= 0, bm = bt <= 0 || bk <= 0;
                if (am != bm) return am ? 1 : -1; // Empty/unavailable coverage stays last in either direction.
                // Compare exact fractions without rounding. Products of nonnegative Int32 counts fit Int64.
                result = am ? 0 : ((long)ak * bt).CompareTo((long)bk * at);
            }
            else
            {
                var av = a.Source.Metrics.Selected.ProfitFactor.Value;
                var bv = b.Source.Metrics.Selected.ProfitFactor.Value;
                bool ai = a.Source.Metrics.Selected.ProfitFactor.Status == ProfitFactorStatus.NoLosses;
                bool bi = b.Source.Metrics.Selected.ProfitFactor.Status == ProfitFactorStatus.NoLosses;
                bool am = av is null && !ai, bm = bv is null && !bi;
                if (am != bm) return am ? 1 : -1; // Missing last in BOTH directions.
                result = ai != bi ? (ai ? 1 : -1) : Nullable.Compare(av, bv);
            }
            if (result != 0) return descending ? -result : result;
            return a.Key.CompareTo(b.Key); // Stable identity tie-break, independent of direction/labels.
        })).ToArray();

        decimal? Value(BreakdownGroupPresentation row) => column switch
        {
            BreakdownSortColumn.Trades => row.Metrics.Trades,
            BreakdownSortColumn.WinRate => row.Source.Metrics.Selected.WinRatePercent,
            BreakdownSortColumn.Pnl => row.Source.Metrics.Selected.Total,
            BreakdownSortColumn.Average => row.Source.Metrics.Selected.AverageTrade.Value,
            BreakdownSortColumn.AverageR => row.Source.Metrics.AverageR,
            _ => null
        };
    }
}
