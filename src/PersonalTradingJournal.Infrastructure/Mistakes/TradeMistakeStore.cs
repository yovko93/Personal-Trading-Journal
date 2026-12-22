using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Domain.Mistakes;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Mapping;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Mistakes;

public sealed class TradeMistakeStore : ITradeMistakeStore
{
    private readonly IDbContextFactory<JournalDbContext> _contextFactory;

    public TradeMistakeStore(
        IDbContextFactory<JournalDbContext> contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<bool> ExistsAsync(
        Guid tradeId,
        Guid tradingMistakeId,
        CancellationToken cancellationToken = default)
    {
        ValidateIdentifier(
            tradeId,
            nameof(tradeId),
            "A trade identifier is required.");
        ValidateIdentifier(
            tradingMistakeId,
            nameof(tradingMistakeId),
            "A trading mistake identifier is required.");

        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.TradeMistakes
            .AsNoTracking()
            .AnyAsync(
                record => record.TradeId == tradeId &&
                    record.TradingMistakeId == tradingMistakeId,
                cancellationToken);
    }

    public async Task<TradeMistake?> GetByIdAsync(
        Guid tradeMistakeId,
        CancellationToken cancellationToken = default)
    {
        ValidateIdentifier(
            tradeMistakeId,
            nameof(tradeMistakeId),
            "A trade mistake identifier is required.");

        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        TradeMistakeRecord? record = await context.TradeMistakes
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Id == tradeMistakeId,
                cancellationToken);

        return record is null
            ? null
            : TradeMistakePersistenceMapper.ToDomain(record);
    }

    public async Task AddAsync(
        TradeMistake tradeMistake,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tradeMistake);

        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        context.TradeMistakes.Add(
            TradeMistakePersistenceMapper.ToRecord(tradeMistake));
        await context.SaveChangesAsync(cancellationToken);
    }

    public Task UpdateNoteAsync(TradeMistake assignment, TradeMistakeListItem expected, CancellationToken token) =>
        ChangeAsync(assignment.Id, expected, assignment, token);

    public Task RemoveAsync(Guid tradeMistakeId, CancellationToken cancellationToken = default,
        TradeMistakeListItem? expected = null) =>
        ChangeAsync(tradeMistakeId, expected, null, cancellationToken);

    private async Task ChangeAsync(Guid tradeMistakeId, TradeMistakeListItem? expected,
        TradeMistake? update, CancellationToken token)
    {
        ValidateIdentifier(tradeMistakeId, nameof(tradeMistakeId), "A trade mistake identifier is required.");
        await using var db = await _contextFactory.CreateDbContextAsync(token);
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var record = await db.TradeMistakes.SingleOrDefaultAsync(row => row.Id == tradeMistakeId, token)
            ?? throw new KeyNotFoundException($"Trade mistake '{tradeMistakeId}' could not be found.");
        if (expected is not null && !expected.Matches(TradeMistakePersistenceMapper.ToDomain(record)))
            throw new MistakeConflictException();
        if (update is null)
            db.TradeMistakes.Remove(record);
        else
        {
            record.Note = update.Note;
            record.UpdatedAtUtc = update.UpdatedAtUtc;
        }
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
    }

    private static void ValidateIdentifier(
        Guid id,
        string parameterName,
        string message)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(message, parameterName);
        }
    }
}
