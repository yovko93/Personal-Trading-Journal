using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;
namespace PersonalTradingJournal.Infrastructure.Rules;

public sealed class RuleTitleStore(IDbContextFactory<JournalDbContext> factory) : IRuleTitleStore
{
    public async Task<IReadOnlyList<RuleTitle>> ReadAsync(CancellationToken token = default)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.RuleTitles.AsNoTracking().OrderBy(x => x.Position)
            .Select(x => new RuleTitle(x.Id, x.Name, x.Position, x.Version)).ToArrayAsync(token);
    }
    public async Task<bool> SaveAsync(Guid? id, string? name, int expectedVersion, CancellationToken token = default)
    {
        if (name is not null && (string.IsNullOrWhiteSpace(name) || name.Length > RuleTitle.MaximumNameLength)) throw new ArgumentException("Use a title of 1–100 characters.");
        if (id is null && (name is null || expectedVersion != 0)) throw new ArgumentException("A new title requires a name.");
        await using var db = await factory.CreateDbContextAsync(token);
        await db.Database.OpenConnectionAsync(token);
        await using var tx = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: false);
        await db.Database.UseTransactionAsync(tx, token);
        if (id is { } key)
        {
            var row = await db.RuleTitles.SingleOrDefaultAsync(x => x.Id == key, token);
            if (row is null || row.Version != expectedVersion) return false;
            if (name is null) db.Remove(row);
            else { row.Name = name.Trim(); row.Version = checked(row.Version + 1); }
        }
        else
        {
            long position = (await db.RuleTitles.MaxAsync(x => (long?)x.Position, token) ?? 0) + 1;
            db.RuleTitles.Add(new RuleTitleRecord { Id = Guid.NewGuid(), Name = name!.Trim(), Position = position, Version = 1 });
        }
        await db.SaveChangesAsync(token); await tx.CommitAsync(token); return true;
    }
}
