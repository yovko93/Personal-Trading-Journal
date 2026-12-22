using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Mistakes;

public sealed class TradingMistakeReader(IDbContextFactory<JournalDbContext> contextFactory)
    : ITradingMistakeReader
{
    private readonly IDbContextFactory<JournalDbContext> _factory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    public async Task<IReadOnlyList<TradingMistakeListItem>> GetAllAsync(CancellationToken token = default)
    {
        await using JournalDbContext context = await _factory.CreateDbContextAsync(token);
        var rows = await context.TradingMistakes.AsNoTracking()
            .Select(x => new TradingMistakeListItem(x.Id, x.Name, x.Description, x.IsActive,
                x.CreatedAtUtc, x.UpdatedAtUtc)
            {
                // Unique (TradeId, TradingMistakeId) makes each indexed match one distinct Trade.
                TradeCount = context.TradeMistakes.Count(link => link.TradingMistakeId == x.Id)
            }).ToListAsync(token);
        var comparer = StringComparer.OrdinalIgnoreCase;
        var names = rows.ToLookup(row => row.Name.Trim(), comparer);
        return rows.OrderBy(row => row.Name.Trim(), comparer).ThenBy(row => row.Id)
            .Select(row => row with { HasNameCollision = names[row.Name.Trim()].Count() > 1 }).ToArray();
    }

    public async Task<TradingMistakeDetails?> GetByIdAsync(
        Guid mistakeId,
        CancellationToken cancellationToken = default)
    {
        await using JournalDbContext context =
            await _factory.CreateDbContextAsync(cancellationToken);
        return await context.TradingMistakes.AsNoTracking()
            .Where(record => record.Id == mistakeId)
            .Select(record => new TradingMistakeDetails(
                record.Id,
                record.Name,
                record.Description,
                record.IsActive,
                record.CreatedAtUtc,
                record.UpdatedAtUtc)
            {
                TradeCount = context.TradeMistakes.Count(link => link.TradingMistakeId == record.Id)
            })
            .SingleOrDefaultAsync(cancellationToken);
    }
}
