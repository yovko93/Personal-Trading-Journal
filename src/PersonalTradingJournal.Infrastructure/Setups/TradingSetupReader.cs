using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Setups;

public sealed class TradingSetupReader(IDbContextFactory<JournalDbContext> contextFactory)
    : ITradingSetupReader
{
    private readonly IDbContextFactory<JournalDbContext> _contextFactory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    public Task<IReadOnlyList<TradingSetupListItem>> GetAllAsync(CancellationToken cancellationToken = default)
        => ReadAsync(false, cancellationToken);

    public Task<IReadOnlyList<TradingSetupListItem>> GetCatalogAsync(CancellationToken cancellationToken = default)
        => ReadAsync(true, cancellationToken);

    private async Task<IReadOnlyList<TradingSetupListItem>> ReadAsync(bool withCounts, CancellationToken token)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(token);
        var rows = await context.TradingSetups.AsNoTracking()
            .Select(record => new TradingSetupListItem(record.Id, record.Name, record.Description,
                record.IsActive, record.CreatedAtUtc, record.UpdatedAtUtc)).ToListAsync(token);
        var counts = withCounts
            ? await context.Trades.Where(t => t.TradingSetupId != null).GroupBy(t => t.TradingSetupId!.Value)
                .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Id, g => g.Count, token)
            : null;
        var comparer = StringComparer.OrdinalIgnoreCase;
        var names = rows.ToLookup(row => row.Name.Trim(), comparer);
        return rows.OrderBy(row => row.Name.Trim(), comparer).ThenBy(row => row.Id)
            .Select(row => row with
            {
                TradeCount = counts?.GetValueOrDefault(row.Id) ?? 0,
                HasNameCollision = names[row.Name.Trim()].Count() > 1
            }).ToArray();
    }

    public async Task<TradingSetupDetails?> GetByIdAsync(
        Guid setupId,
        CancellationToken cancellationToken = default)
    {
        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.TradingSetups.AsNoTracking()
            .Where(record => record.Id == setupId)
            .Select(record => new TradingSetupDetails(
                record.Id,
                record.Name,
                record.Description,
                record.IsActive,
                record.CreatedAtUtc,
                record.UpdatedAtUtc)
                { TradeCount = context.Trades.Count(t => t.TradingSetupId == record.Id) })
            .SingleOrDefaultAsync(cancellationToken);
    }
}
