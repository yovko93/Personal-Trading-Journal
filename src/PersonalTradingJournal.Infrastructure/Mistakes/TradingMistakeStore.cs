using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Domain.Mistakes;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Mapping;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Mistakes;

public sealed class TradingMistakeStore(IDbContextFactory<JournalDbContext> contextFactory)
    : ITradingMistakeStore
{
    private readonly IDbContextFactory<JournalDbContext> _factory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    public async Task AddAsync(TradingMistake mistake, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(mistake);
        await using var db = await _factory.CreateDbContextAsync(token);
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await TradingMistakeNameChecker.EnsureAvailableAsync(db, mistake.Name, null, token);
        db.TradingMistakes.Add(TradingMistakePersistenceMapper.ToRecord(mistake));
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
    }

    public async Task<TradingMistake?> GetByIdAsync(Guid mistakeId, CancellationToken token = default)
    {
        if (mistakeId == Guid.Empty) throw new ArgumentException("A trading mistake identifier is required.", nameof(mistakeId));
        await using var db = await _factory.CreateDbContextAsync(token);
        TradingMistakeRecord? record = await db.TradingMistakes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == mistakeId, token);
        return record is null ? null : TradingMistakePersistenceMapper.ToDomain(record);
    }

    public async Task UpdateAsync(TradingMistake mistake, CancellationToken token = default,
        TradingMistakeDetails? expected = null)
    {
        ArgumentNullException.ThrowIfNull(mistake);
        await using var db = await _factory.CreateDbContextAsync(token);
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var row = await db.TradingMistakes.SingleOrDefaultAsync(x => x.Id == mistake.Id, token)
            ?? throw new KeyNotFoundException("Mistake no longer exists.");
        if (expected is not null && !expected.Matches(TradingMistakePersistenceMapper.ToDomain(row)))
            throw new MistakeConflictException();
        if (row.Name != mistake.Name)
            await TradingMistakeNameChecker.EnsureAvailableAsync(db, mistake.Name, mistake.Id, token);
        row.Name = mistake.Name;
        row.Description = mistake.Description;
        row.IsActive = mistake.IsActive;
        row.UpdatedAtUtc = mistake.UpdatedAtUtc;
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
    }
}
