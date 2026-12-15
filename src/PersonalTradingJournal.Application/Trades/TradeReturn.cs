using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Application.Trades;

public static class TradeReturn
{
    // Match Dashboard Average R eligibility. Estimated gross does not establish a net return.
    public static decimal? InRiskUnits(TradeStatus status, decimal? net, decimal? initialRisk)
    {
        if (status != TradeStatus.Closed || net is null || initialRisk is not > 0m) return null;
        try { return net.Value / initialRisk.Value; }
        catch (OverflowException) { return null; }
    }
}
