using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Domain.Rules;
using PersonalTradingJournal.Infrastructure.Persistence;

namespace PersonalTradingJournal.Infrastructure.Rules;

public sealed partial class TradingRuleRepository : IManualRuleAssessmentReader
{
    private static int PageOffset(int page, int size)
    {
        ValidateLimit(size);
        if (page < 1 || (long)(page - 1) * size > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(page));
        return (page - 1) * size;
    }

    public async Task<RuleAssessmentTargetInfo> ReadTargetAsync(TradingRuleAssessmentTarget target, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        token.ThrowIfCancellationRequested();
        if (target.TradeId is not Guid trade || target.AccountScope.AccountId is not Guid account)
            return new("Historical day assessment", false);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var snapshot = await ReadSnapshot(db, token);
        var row = await db.TradingAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == account, token);
        var scope = row is null ? $"Unavailable Account ({account})" : row.Name + (row.IsActive ? "" : " (inactive)");
        bool available = row is not null && await db.Trades.AnyAsync(t => t.Id == trade && t.TradingAccountId == account, token);
        return new($"Trade {trade} · {scope}", available);
    }

    public async Task<TradingRulePage> ReadRulesAsync(TradingRuleAssessmentTarget target, int page = 1, int pageSize = 20, CancellationToken token = default)
    {
        int offset = PageOffset(page, pageSize);
        token.ThrowIfCancellationRequested();
        if (target.Kind != TradingRuleTargetKind.Trade) return new([], 0, page, pageSize);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var snapshot = await ReadSnapshot(db, token);
        var query = db.TradingRuleRevisions.AsNoTracking().Where(r =>
            !db.TradingRuleRevisions.Any(n => n.RuleId == r.RuleId && n.Revision > r.Revision) &&
            ((r.IsGlobal && r.IsActive) ||
             db.TradingRuleAssessments.Any(a => a.RuleId == r.RuleId)));
        int total = await query.CountAsync(token);
        var rows = await query.OrderBy(r => r.RuleId).Skip(offset).Take(pageSize).ToArrayAsync(token);
        return new(await RuleDetails(db, rows, token), total, page, pageSize);
    }

    public async Task<IReadOnlyList<TradingRuleAssessmentDetails>> ReadRuleHistoryAsync(Guid ruleId, int page = 1, int pageSize = 10, CancellationToken token = default)
    {
        ValidateId(ruleId); int offset = PageOffset(page, pageSize);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var snapshot = await ReadSnapshot(db, token);
        var rows = await db.TradingRuleAssessments.AsNoTracking().Where(a => a.RuleId == ruleId)
            .OrderByDescending(a => a.RecordedAtUtc).ThenByDescending(a => a.Id).Skip(offset).Take(pageSize + 1).ToArrayAsync(token);
        return await AssessmentDetails(db, rows, token);
    }

    public async Task<IReadOnlyList<RuleEvidenceOption>> ReadEvidenceAsync(TradingRuleAssessmentTarget target,
        TradingRuleEvidenceKind kind, int page = 1, int pageSize = 20, CancellationToken token = default)
    {
        int offset = PageOffset(page, pageSize);
        if (kind is not (TradingRuleEvidenceKind.Trade or TradingRuleEvidenceKind.Journal)) throw new ArgumentOutOfRangeException(nameof(kind));
        token.ThrowIfCancellationRequested();
        if (target.TradeId is not Guid tradeId || kind != TradingRuleEvidenceKind.Trade) return [];
        await using var db = await factory.CreateDbContextAsync(token);
        await using var snapshot = await ReadSnapshot(db, token);
        var trades = await (from t in db.TradesForStatistics(target.AccountScope.AccountId)
            join b in db.TradeBrowse on t.Id equals b.TradeId into browse
            from b in browse.DefaultIfEmpty()
            join a in db.TradingAccounts on t.TradingAccountId equals a.Id
            join i in db.Instruments on t.InstrumentId equals i.Id
            where t.Id == tradeId
            orderby t.Id
            select new { t.Id, t.PricingCurrency, a.Name, i.Symbol, Gross = b == null ? null : b.GrossPnL, Net = b == null ? null : b.NetPnL })
            .Skip(offset).Take(pageSize + 1).ToArrayAsync(token);
        return trades.Select(t => new RuleEvidenceOption(new(TradingRuleEvidenceKind.Trade, t.Id),
            $"{t.Symbol} · {t.Name} · {t.PricingCurrency} · Trade {t.Id}",
            $"Gross: {t.Gross?.ToString() ?? "Unavailable"}; Net: {t.Net?.ToString() ?? "Unavailable (open activity or incomplete costs)"}. This reference includes the recorded execution lifecycle; linking it does not establish sufficiency or adherence.")).ToArray();
    }
}
