namespace PersonalTradingJournal.Application.Trades;

/// <summary>
/// Reads an authoritative, server-paged projection of persisted trades.
/// </summary>
/// <remarks>
/// Ordinary browsing includes open and closed trades regardless of reference status.
/// Dashboard can exclude inactive accounts before paging. Ordering is selected explicitly by the caller,
/// with Trade ID used as the deterministic final tie-breaker.
/// </remarks>
public interface ITradeListReader
{
    Task<TradeListPage> GetPageAsync(
        TradeListQuery query,
        CancellationToken cancellationToken = default);
}
