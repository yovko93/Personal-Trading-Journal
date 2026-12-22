using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Domain.Setups;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Mapping;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Setups;

public sealed class TradingSetupStore(IDbContextFactory<JournalDbContext> contextFactory)
    : ITradingSetupStore
{
    private readonly IDbContextFactory<JournalDbContext> _contextFactory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    public async Task AddAsync(TradingSetup setup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setup);
        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TradingSetupNameChecker.EnsureAvailableAsync(context, setup.Name, null, cancellationToken);
        context.TradingSetups.Add(TradingSetupPersistenceMapper.ToRecord(setup));
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<TradingSetup?> GetByIdAsync(Guid setupId,
        CancellationToken cancellationToken = default)
    {
        if (setupId == Guid.Empty)
        {
            throw new ArgumentException("A trading setup identifier is required.", nameof(setupId));
        }

        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        TradingSetupRecord? record = await context.TradingSetups.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == setupId, cancellationToken);
        return record is null ? null : TradingSetupPersistenceMapper.ToDomain(record);
    }

    public async Task UpdateAsync(TradingSetup setup,
        CancellationToken cancellationToken = default, TradingSetupDetails? expected = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var owner = await LoadForUpdateAsync(context, setup, expected, cancellationToken);
        owner.Name = setup.Name;
        owner.Description = setup.Description;
        owner.UpdatedAtUtc = setup.UpdatedAtUtc;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    internal static async Task<TradingSetupRecord> LoadForUpdateAsync(JournalDbContext context, TradingSetup setup,
        TradingSetupDetails? expected, CancellationToken token)
    {
        var owner = await context.TradingSetups.SingleOrDefaultAsync(row => row.Id == setup.Id, token)
            ?? throw new KeyNotFoundException("Setup no longer exists.");
        if (expected is not null && !expected.Matches(TradingSetupPersistenceMapper.ToDomain(owner)))
            throw new SetupConflictException();
        if (owner.Name != setup.Name)
            await TradingSetupNameChecker.EnsureAvailableAsync(context, setup.Name, setup.Id, token);
        return owner;
    }
}
