using System.Globalization;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Formatting;

namespace PersonalTradingJournal.Desktop.ViewModels.Dashboard;

public sealed class DashboardTradeHighlight
{
    internal DashboardTradeHighlight(string label, TradeAnalyticsFact? trade, MetricCoverage? coverage, string rankingCoverage)
    {
        Label = label;
        if (trade is null)
        {
            Number = DashboardNumber.Money(null, "", "—");
            EmptyReason = coverage is null or { ClosedTradeCount: 0 }
                ? "No closed trades in this selection."
                : "P&L unavailable for the selected closed trades.";
            Description = $"{Label}. {EmptyReason}";
            return;
        }

        var pnl = EffectiveNetPnL.Resolve(trade.Status, trade.GrossPnL, trade.NetPnL);
        Number = DashboardNumber.Money(pnl.Value, trade.Currency, "—");
        Basis = pnl.IsEstimated ? "Estimated · Gross P&L" : "Verified Net";
        HasTrade = true;
        Direction = trade.Direction?.ToString() ?? "—";
        Size = trade.Size;
        InstrumentSymbol = string.IsNullOrWhiteSpace(trade.InstrumentSymbol) ? "—" : trade.InstrumentSymbol;
        EntryPrice = trade.AverageEntryPrice;
        ExitPrice = trade.AverageExitPrice;
        ClosedAtText = trade.ClosedAtUtc is { } time
            ? TradingTimestampFormatter.FormatNewYork(time, TradingTimestampFormatter.DefaultClockFormat, CultureInfo.CurrentCulture) + " New York"
            : "—";

        var size = Size?.ToString("0.############################", CultureInfo.CurrentCulture) ?? "—";
        Description = $"{Label}. {Value}. {Basis}. {Direction}, size {size}, {InstrumentSymbol}. " +
            $"Entry {EntryPrice?.ToString("F2", CultureInfo.CurrentCulture) ?? "—"}. " +
            $"Exit {ExitPrice?.ToString("F2", CultureInfo.CurrentCulture) ?? "—"}. Closed {ClosedAtText}.";
        if (pnl.IsEstimated) Description += " Commission or fees unknown.";
        if (rankingCoverage.Length > 0) Description += " " + rankingCoverage;
    }

    public string Label { get; }
    public DashboardNumber Number { get; }
    public string Value => Number.TextAt(1);
    public decimal? PnlValue => Number.Target;
    public string Basis { get; } = "";
    public string Description { get; }
    public string EmptyReason { get; } = "";
    public bool HasTrade { get; }
    public string Direction { get; } = "";
    public decimal? Size { get; }
    public string InstrumentSymbol { get; } = "";
    public decimal? EntryPrice { get; }
    public decimal? ExitPrice { get; }
    public string ClosedAtText { get; } = "";
}
