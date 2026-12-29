using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Persistence;

/// <summary>Live statistics only. Exact selection keeps historical access, while All accounts
/// excludes currently inactive IDs in the same SQL snapshot. Missing references retain their
/// existing unavailable state. Raw history and saved reports do not use this scope.</summary>
internal static class StatisticsScope
{
    internal static IQueryable<Guid> InactiveAccountIds(this JournalDbContext db) =>
        db.TradingAccounts.Where(a => !a.IsActive).Select(a => a.Id);

    internal static IQueryable<TradeRecord> TradesForStatistics(this JournalDbContext db, Guid? accountId)
    {
        var trades = db.Trades.AsNoTracking();
        if (accountId is Guid id) return trades.Where(t => t.TradingAccountId == id);

        var inactive = db.InactiveAccountIds();
        return trades.Where(t => !inactive.Contains(t.TradingAccountId));
    }

    internal static IQueryable<DailyJournalRecord> JournalsForStatistics(this JournalDbContext db, Guid? accountId)
    {
        var journals = db.DailyJournals.AsNoTracking();
        if (accountId is Guid id) return journals.Where(j => j.TradingAccountId == id);

        var inactive = db.InactiveAccountIds();
        return journals.Where(j => j.TradingAccountId == null || !inactive.Contains(j.TradingAccountId.Value));
    }
}
