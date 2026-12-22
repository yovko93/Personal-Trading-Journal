using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Setups;

public sealed class TradingSetupDeletionStore(
    IDbContextFactory<JournalDbContext> contextFactory, IPlaybookImageStorage files)
    : ITradingSetupDeletionStore
{
    private const int SqliteConstraintErrorCode = 19;
    private readonly IDbContextFactory<JournalDbContext> _contextFactory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    public async Task<bool> HasReferencesAsync(
        Guid setupId,
        CancellationToken cancellationToken = default)
    {
        ValidateSetupId(setupId);
        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReferencedAsync(context, setupId, cancellationToken);
    }

    public async Task DeleteAsync(
        Guid setupId,
        CancellationToken cancellationToken = default)
    {
        ValidateSetupId(setupId);
        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Database.OpenConnectionAsync(cancellationToken);
        await using var transaction = ((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(deferred: false);
        await context.Database.UseTransactionAsync(transaction, cancellationToken);
        if (await ReferencedAsync(context, setupId, cancellationToken))
            throw new TradingSetupDeleteBlockedException("The Setup is referenced by existing Trades or Notebook links.");
        string[] keys = await context.SetupExamples.Where(e => e.SetupId == setupId)
            .Select(e => e.StorageKey).Distinct().ToArrayAsync(cancellationToken);
        TradingSetupRecord? record = await context.TradingSetups
            .SingleOrDefaultAsync(candidate => candidate.Id == setupId, cancellationToken);
        if (record is null)
        {
            throw new KeyNotFoundException(
                $"Trading setup '{setupId}' was not found.");
        }

        context.TradingSetups.Remove(record);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqliteException
            {
                SqliteErrorCode: SqliteConstraintErrorCode,
            })
        {
            throw new TradingSetupDeleteBlockedException(
                "The trading setup is referenced by existing data and cannot be deleted.",
                exception);
        }
        var errors = new List<Exception>();
        foreach (var key in keys)
        {
            try { await files.DeleteUnreferencedAsync(key, CancellationToken.None); }
            catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count != 0) throw new SetupCleanupException(new AggregateException(errors));
    }

    private static async Task<bool> ReferencedAsync(JournalDbContext context, Guid setupId, CancellationToken token) =>
        await context.Trades.AsNoTracking().AnyAsync(trade => trade.TradingSetupId == setupId, token) ||
        await context.NotebookLinks.AsNoTracking().AnyAsync(link =>
            link.Kind == (int)PersonalTradingJournal.Domain.Notebook.NotebookTargetKind.TradingSetup && link.TargetId == setupId, token);

    private static void ValidateSetupId(Guid setupId)
    {
        if (setupId == Guid.Empty)
        {
            throw new ArgumentException(
                "A trading setup identifier is required.",
                nameof(setupId));
        }
    }
}
