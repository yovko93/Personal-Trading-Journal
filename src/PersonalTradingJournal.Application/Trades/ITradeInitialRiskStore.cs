namespace PersonalTradingJournal.Application.Trades;

public interface ITradeInitialRiskStore
{
    Task SaveInitialRiskAsync(Guid tradeId, string currency, decimal? amount, CancellationToken cancellationToken = default);
}
