using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Mistakes;

public sealed class TradingMistakeNameChecker(IDbContextFactory<JournalDbContext> contextFactory)
    : ITradingMistakeNameChecker
{
    private readonly IDbContextFactory<JournalDbContext> _factory =
        contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    public async Task<bool> ExistsAsync(string normalizedName, Guid? excludingMistakeId = null,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(normalizedName);
        await using var db = await _factory.CreateDbContextAsync(token);
        return await ExistsAsync(db, normalizedName.Trim(), excludingMistakeId, token);
    }

    private static async Task<bool> ExistsAsync(JournalDbContext db, string name, Guid? exclude, CancellationToken token)
    {
        var names = db.TradingMistakes.AsNoTracking().Where(row => !exclude.HasValue || row.Id != exclude.Value)
            .Select(row => row.Name).AsAsyncEnumerable();
        await foreach (var saved in names.WithCancellation(token))
            if (string.Equals(saved.Trim(), name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // Repeat the check under SQLite's writer lock, including names outside ASCII.
    internal static async Task EnsureAvailableAsync(JournalDbContext db, string name, Guid? exclude, CancellationToken token)
    {
        if (await ExistsAsync(db, name, exclude, token))
            throw new InvalidOperationException(CreateTradingMistakeUseCase.DuplicateNameMessage);
    }
}
