using PersonalTradingJournal.Application.Trades;

namespace PersonalTradingJournal.Desktop.Navigation;

public interface IAnalyticsTradeContext
{
    Guid NavigationId { get; }
    TradeIdCohort Cohort { get; }
    string AppliedContext { get; }
    string FinancialSource { get; }
}

public sealed record PerformanceTradeContext(Guid NavigationId, TradeIdCohort Cohort, string AppliedContext,
    string FinancialSource, string Selection) : IAnalyticsTradeContext;

public sealed record ReviewTradeContext(Guid NavigationId, TradeIdCohort Cohort, string AppliedContext,
    string FinancialSource, string Selection) : IAnalyticsTradeContext;
