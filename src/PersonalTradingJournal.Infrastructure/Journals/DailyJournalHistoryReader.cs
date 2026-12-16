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
        string search = filter?.Search?.Trim() ?? "";
        await db.Database.OpenConnectionAsync(cancellationToken);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        await using var transaction = connection.BeginTransaction(deferred: true);
        await db.Database.UseTransactionAsync(transaction, cancellationToken);
        if (search.Length > 0)
        {
            // SQLite NOCASE handles ASCII only. Keep the comparison Unicode-aware and literal.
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
        // Compute short excerpts inside SQLite. The page and its count share one read snapshot.
        connection.CreateFunction<string, string, string?>("ptj_journal_excerpt", Excerpt, isDeterministic: true);
        var snippets = db.Database.SqlQuery<Snippets>($"""
            SELECT Id, ptj_journal_excerpt(Text, {search}) AS Body,
                ptj_journal_excerpt(WentWell, {search}) AS Well,
                ptj_journal_excerpt(NeedsImprovement, {search}) AS Improve,
                ptj_journal_excerpt(NextTradingDay, {search}) AS NextDay
            FROM DailyJournals
            """);
        var ordered = filter?.RecentlyUpdatedFirst == true
            ? journals.OrderByDescending(j => j.UpdatedAtUtc).ThenByDescending(j => j.TradingDate).ThenBy(j => j.Id)
            : journals.OrderByDescending(j => j.TradingDate).ThenBy(j => j.Id);
        var rows = await (from j in ordered.Skip(offset).Take(pageSize)
            join snippet in snippets on j.Id equals snippet.Id
            join account in db.TradingAccounts.AsNoTracking() on j.TradingAccountId equals (Guid?)account.Id into accounts
            from account in accounts.DefaultIfEmpty()
            select new { Item = new JournalHistoryItem(j.Id, j.TradingDate, j.TradingAccountId,
                account == null ? null : account.Name,
                j.TradingAccountId == null ? DailyJournalAccountState.AllAccounts
                    : account == null ? DailyJournalAccountState.Unavailable
                    : account.IsActive ? DailyJournalAccountState.Active : DailyJournalAccountState.Inactive,
                j.IsDraft, j.Revision, j.UpdatedAtUtc), snippet })
            .ToArrayAsync(cancellationToken);
        var items = rows.Select(row => row.Item with { Excerpt = row.snippet.FirstMatch() }).ToArray();
        return new(items, count, page, pageSize);
    }

    private sealed record Snippets(Guid Id, string? Body, string? Well, string? Improve, string? NextDay)
    {
        public JournalHistoryExcerpt? FirstMatch() =>
            Body is not null ? new(JournalHistoryField.Text, Body) :
            Well is not null ? new(JournalHistoryField.WentWell, Well) :
            Improve is not null ? new(JournalHistoryField.NeedsImprovement, Improve) :
            NextDay is not null ? new(JournalHistoryField.NextTradingDay, NextDay) : null;
    }

    private static string? Excerpt(string text, string search)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        int match = text.IndexOf(search, StringComparison.OrdinalIgnoreCase);
        if (match < 0) return null;
        const int length = JournalHistoryExcerpt.MaximumLength;
        int start = Math.Max(0, match - Math.Clamp(length - search.Length, 0, 24));
        if (start > 0 && char.IsLowSurrogate(text[start]))
            start += match - start + search.Length < length ? -1 : 1;
        int end = start + JournalHistoryExcerpt.VisibleLength(text.AsSpan(start));
        return (start > 0 ? "…" : "") + text[start..end].Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
            + (end < text.Length ? "…" : "");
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
