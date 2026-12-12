using PersonalTradingJournal.Application.Analytics;

namespace PersonalTradingJournal.Desktop.ViewModels.Dashboard;

/// <summary>Comparison of authoritative EffectiveNet averages, never their totals or Profit Factor.</summary>
public sealed record AverageWinLossPresentation(PnlMetrics? Metrics, string Currency)
{
    public decimal? Win => Metrics?.AverageWin.Value;
    public decimal? LossMagnitude => Metrics?.AverageLoss.Value;
    public decimal? Ratio
    {
        get
        {
            if (Win is not { } win || LossMagnitude is not > 0m) return null;
            try { return win / LossMagnitude.Value; }
            catch (OverflowException) { return null; }
        }
    }
    public bool HasComparison => Ratio.HasValue;
    public decimal WinShare
    {
        get
        {
            if (!HasComparison) return 0m;
            decimal win = Win!.Value, loss = LossMagnitude!.Value, scale = Math.Max(win, loss);
            return (win / scale) / (win / scale + loss / scale);
        }
    }
    public DashboardNumber WinAmount => DashboardNumber.Money(Win, Currency);
    public DashboardNumber LossAmount => DashboardNumber.Money(-LossMagnitude, Currency);
    public DashboardNumber RatioNumber => new(Ratio);
    public string WinText => WinAmount.TextAt(1);
    public string LossText => LossAmount.TextAt(1);
    public string RatioText => RatioNumber.TextAt(1);
    public string Description => $"Average Win {WinText}; Average Loss {LossText}. Win/loss ratio {RatioText}. " +
        (HasComparison ? "Average win divided by positive average loss magnitude; comparison bar uses these averages, not total P&L."
            : "Ratio/comparison requires both known averages and a positive loss denominator within decimal range.") +
        (Metrics?.IsEstimated == true ? " Estimated — commission/fees unknown." : "");
}
