using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.PeriodReviews;

public sealed class PeriodGoalRepository(IDbContextFactory<JournalDbContext> factory) : IPeriodGoalRepository
{
    public async Task<PeriodGoal> GetAsync(PeriodReviewQuery period, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(period);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await GoalRows(db, period).AsNoTracking()
            .Select(g => new PeriodGoal(g.Text, g.Revision))
            .SingleOrDefaultAsync(cancellationToken) ?? PeriodGoal.Empty;
    }

    public Task<PeriodGoal> SaveAsync(PeriodReviewQuery period, string text, long expectedRevision,
        CancellationToken cancellationToken = default) =>
        WriteAsync(period, text, expectedRevision, clearHistorical: false, cancellationToken);

    public Task<PeriodGoal> ClearHistoricalAsync(PeriodReviewQuery period, long expectedRevision,
        CancellationToken cancellationToken = default) =>
        WriteAsync(period, string.Empty, expectedRevision, clearHistorical: true, cancellationToken);

    private async Task<PeriodGoal> WriteAsync(PeriodReviewQuery period, string text, long expectedRevision,
        bool clearHistorical, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedRevision);
        cancellationToken.ThrowIfCancellationRequested();
        text = text.Trim();
        if (text.Length > PeriodGoal.MaxLength || text.Contains('\0'))
            throw new ArgumentException($"The goal must fit in {PeriodGoal.MaxLength} characters and contain no null characters.", nameof(text));

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        // Acquire the SQLite write lock before reading, including when both editors saw an empty goal.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var accountId = period.Scope.AccountId;
        var accountName = accountId is Guid id
            ? await db.TradingAccounts.Where(a => a.Id == id).Select(a => a.Name).SingleOrDefaultAsync(cancellationToken)
            : null;
        bool removed = accountId.HasValue && accountName is null;
        if (removed && !clearHistorical)
            throw new KeyNotFoundException("The selected trading account no longer exists.");
        var row = await GoalRows(db, period).SingleOrDefaultAsync(cancellationToken);
        if ((row?.Revision ?? 0) != expectedRevision) throw new PeriodGoalConflictException();
        // A failed account lookup in the UI can also mark a live account as historical.
        // Verify absence and the displayed revision together under the SQLite write lock.
        if (clearHistorical && (!removed || row is null || row.Text.Length == 0))
            throw new PeriodGoalConflictException();
        if ((row?.Text ?? string.Empty) == text) return new(text, expectedRevision);
        if (row is null)
        {
            row = new PeriodGoalRecord
            {
                Id = Guid.NewGuid(), Kind = (int)period.Kind, FirstDate = period.FirstDate, AccountId = period.Scope.AccountId
            };
            db.PeriodGoals.Add(row);
        }

        row.AccountDisplayName = accountName;
        row.Text = text;
        // A clear keeps its revision so an old editor cannot recreate a cleared goal.
        row.Revision = checked(expectedRevision + 1);
        await db.SaveChangesAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await transaction.CommitAsync(CancellationToken.None);
        return new(row.Text, row.Revision);
    }

    private static IQueryable<PeriodGoalRecord> GoalRows(JournalDbContext db, PeriodReviewQuery period) =>
        db.PeriodGoals.Where(g => g.Kind == (int)period.Kind && g.FirstDate == period.FirstDate &&
            g.AccountId == period.Scope.AccountId);
}
