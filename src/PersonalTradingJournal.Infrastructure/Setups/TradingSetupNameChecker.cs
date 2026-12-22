using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Setups;

public sealed class TradingSetupNameChecker(IDbContextFactory<JournalDbContext> contextFactory)
    : ITradingSetupNameChecker
{
    private readonly IDbContextFactory<JournalDbContext> _contextFactory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    public async Task<bool> ExistsAsync(string normalizedName, Guid? excludingSetupId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalizedName);
        string comparisonName = normalizedName.Trim();
        await using JournalDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken);
        return await ExistsAsync(context, comparisonName, excludingSetupId, cancellationToken);
    }

    private static async Task<bool> ExistsAsync(JournalDbContext db, string name, Guid? exclude, CancellationToken token)
    {
        var names = db.TradingSetups.AsNoTracking().Where(row => !exclude.HasValue || row.Id != exclude.Value)
            .Select(row => row.Name).AsAsyncEnumerable();
        await foreach (var saved in names.WithCancellation(token))
            if (string.Equals(saved.Trim(), name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // Run after acquiring SQLite's writer transaction. The earlier UI check alone can race.
    internal static async Task EnsureAvailableAsync(JournalDbContext db, string name, Guid? exclude, CancellationToken token)
    {
        if (await ExistsAsync(db, name, exclude, token))
            throw new InvalidOperationException(CreateTradingSetupUseCase.DuplicateNameMessage);
    }
}
