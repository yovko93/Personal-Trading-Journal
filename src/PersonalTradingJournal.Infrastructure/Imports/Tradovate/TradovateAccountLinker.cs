using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Mapping;

namespace PersonalTradingJournal.Infrastructure.Imports.Tradovate;

internal sealed class TradovateAccountLinker(IDbContextFactory<JournalDbContext> factory, TimeProvider? clock = null)
    : ITradovateAccountLinker
{
    public async Task<bool> TryLinkAsync(TradovateImportAccountSnapshot destination, TradovateCostSources sources,
        CancellationToken cancellationToken)
    {
        if (sources.SharedAccountId is not { } id || !sources.HasUsdCash ||
            destination.Currency != "USD" || !string.IsNullOrWhiteSpace(destination.ExternalAccountId))
            return false;

        // Read under the SQLite write lock so a concurrent account edit cannot be overwritten.
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var row = await db.TradingAccounts.SingleOrDefaultAsync(a => a.Id == destination.TradingAccountId, cancellationToken);
        if (row is null || destination != new TradovateImportAccountSnapshot(row.Id, row.Name, row.AccountType,
                row.ProviderName, row.ExternalAccountId, row.Currency, row.IsActive))
            return false;

        var account = TradingAccountPersistenceMapper.ToDomain(row);
        account.UpdateDetails(account.Name, account.AccountType, account.ProviderName, id,
            account.Currency, account.StartingBalance, (clock ?? TimeProvider.System).GetUtcNow());
        if (account.ExternalAccountId != id) return false;

        row.ExternalAccountId = account.ExternalAccountId;
        row.UpdatedAtUtc = account.UpdatedAtUtc;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
