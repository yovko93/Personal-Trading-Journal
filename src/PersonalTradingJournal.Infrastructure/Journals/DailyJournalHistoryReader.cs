using Microsoft.Data.Sqlite;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Domain.Trades;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Journals;

public sealed class DailyJournalHistoryReader(IDbContextFactory<JournalDbContext> factory) : IDailyJournalHistoryReader, IJournalActivityReader
{
    public async Task<JournalHistoryPage<JournalHistoryItem>> BrowseAsync(Guid? accountId, int page = 1,
        int pageSize = 20, CancellationToken cancellationToken = default, JournalHistoryFilter? filter = null)
    {
        int offset = JournalHistoryPaging.Offset(page, pageSize);
        if (accountId == Guid.Empty) throw new ArgumentException("Select an explicit Account scope.", nameof(accountId));
        cancellationToken.ThrowIfCancellationRequested();
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (filter?.From > filter?.Through) throw new ArgumentException("Invalid date range.", nameof(filter));
        IQueryable<Persistence.Records.DailyJournalRecord> journals = db.DailyJournals;
        if (filter?.Search?.Trim() is { Length: > 0 } search)
        {
            // SQLite NOCASE handles ASCII only. Keep the comparison Unicode-aware and literal.
            await db.Database.OpenConnectionAsync(cancellationToken);
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            connection.CreateFunction<string, string, bool>("ptj_contains",
                static (value, needle) => value.Contains(needle, StringComparison.OrdinalIgnoreCase), isDeterministic: true);
            journals = db.DailyJournals.FromSqlInterpolated($"""
                SELECT * FROM DailyJournals
                WHERE ptj_contains(Text, {search}) OR ptj_contains(WentWell, {search})
                   OR ptj_contains(NeedsImprovement, {search}) OR ptj_contains(NextTradingDay, {search})
                """);
        }
        journals = journals.AsNoTracking();
        if (filter?.From is { } from) journals = journals.Where(j => j.TradingDate >= from);
        if (filter?.Through is { } through) journals = journals.Where(j => j.TradingDate <= through);
        if (filter?.IsDraft is { } draft) journals = journals.Where(j => j.IsDraft == draft);
        if (accountId.HasValue) journals = journals.Where(j => j.TradingAccountId == accountId);
        int count = await journals.CountAsync(cancellationToken);
        var items = await (from j in journals
            join account in db.TradingAccounts.AsNoTracking() on j.TradingAccountId equals (Guid?)account.Id into accounts
            from account in accounts.DefaultIfEmpty()
            orderby j.TradingDate descending, j.Id
            select new JournalHistoryItem(j.Id, j.TradingDate, j.TradingAccountId,
                account == null ? null : account.Name,
                j.TradingAccountId == null ? DailyJournalAccountState.AllAccounts
                    : account == null ? DailyJournalAccountState.Unavailable
                    : account.IsActive ? DailyJournalAccountState.Active : DailyJournalAccountState.Inactive,
                j.IsDraft, j.Revision, j.UpdatedAtUtc))
            .Skip(offset).Take(pageSize).ToArrayAsync(cancellationToken);
        return new(items, count, page, pageSize);
    }

    // The date boundary matches the closed Trades shown in the standalone Journal.
    public async Task<JournalActivity> ReadActivityAsync(Guid? accountId, DateOnly through, CancellationToken cancellationToken)
    {
        var from = through.AddDays(-29);
        var bounds = new DashboardAnalyticsQuery(accountId, null, from, through);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var completed = await db.DailyJournals.Where(j => !j.IsDraft && j.TradingDate >= from && j.TradingDate <= through
                && (accountId == null || j.TradingAccountId == accountId))
            .Select(j => j.TradingDate).Distinct().ToListAsync(cancellationToken);
        var trades = from trade in db.Trades
                     join row in db.TradeBrowse on trade.Id equals row.TradeId
                     where (accountId == null || trade.TradingAccountId == accountId) &&
                         row.Status == TradeStatus.Closed && row.ClosedAtUtc >= bounds.ClosedFromUtc &&
                         row.ClosedAtUtc < bounds.ClosedBeforeUtc
                     select row.ClosedAtUtc!.Value;
        var days = new HashSet<DateOnly>();
        await foreach (var time in trades.AsAsyncEnumerable().WithCancellation(cancellationToken))
            days.Add(bounds.GetCloseDate(time));
        var ordered = days.OrderDescending().ToArray();
        return new(days.Count, ordered.TakeWhile(completed.Contains).Count(), ordered.Except(completed).ToArray());
    }
}
