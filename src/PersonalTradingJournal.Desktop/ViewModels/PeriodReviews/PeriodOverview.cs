using PersonalTradingJournal.Application.PeriodReviews;

namespace PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

public sealed record ReviewTrades(PeriodReviewQuery Query, string Label, IReadOnlyList<Guid> Ids, int Total)
{
    public int Count => Ids.Count;
    public string Caption => $"{Count} of {Total} trades";
    public decimal Share => Total == 0 ? 0 : (decimal)Count / Total;
    public string Percentage => Total == 0 ? "—" : $"{Share * 100:0.#}%";
    public string Help => $"{Label} · {Query.FirstDate:dd MMM yyyy} – {Query.LastDate:dd MMM yyyy} · {Caption}";
}

public sealed record ReviewNet(string Currency, decimal? Amount, ReviewTrades? Missing)
{
    public string Label => $"Net P&L · {Currency}";
    public string Value => Amount is { } amount ? amount.ToString("+#,##0.00;-#,##0.00;0.00") : "Unavailable";
    public bool IsPositive => Amount > 0;
    public bool IsNegative => Amount < 0;
}

public sealed record ReviewMistake(Guid Id, string Name, string Days, ReviewTrades Current, ReviewTrades? Previous)
{
    public decimal Change => Math.Abs(Current.Share - (Previous?.Share ?? 0));
    public bool HasPrevious => Previous is not null;
    public bool CurrentOnly => Previous is null;
}

/// <summary>Project the already calculated closed population. No example sampling, FX, or activity trades.</summary>
public sealed class PeriodOverview
{
    public PeriodOverview(PeriodReviewComparison comparison, DateOnly today)
    {
        var current = comparison.Current;
        var query = current.Evidence.Query;
        IsWeek = query.Kind == ReviewPeriodKind.Week;
        TradingDays = current.ActiveDays.Count;
        Completed = current.Evidence.Journals.Count(j => !j.IsDraft);
        Drafts = current.Evidence.Journals.Count - Completed;
        Closed = new(query, "Closed trades", current.Population.Closed.TradeIds, current.Population.Closed.Count);
        Net = current.Currencies.Where(c => c.Statistics.Population.Closed.Count > 0).Select(c =>
        {
            var outcomes = c.Statistics.Net.Outcomes;
            var missing = outcomes.Unavailable;
            string reason = missing.Count == c.Statistics.Population.ClosedUnknownCosts.Count ? "Missing costs" : "Incomplete P&L";
            return new ReviewNet(c.Currency, outcomes.Metrics.Total, missing.Count == 0 ? null :
                new(query, $"{reason} · {c.Currency}", missing.TradeIds, c.Statistics.Population.Closed.Count));
        }).ToArray();

        var previous = comparison.Previous;
        PreviousMonth = previous.Evidence.Query.FirstDate.ToString("MMMM");
        CurrentMonth = query.FirstDate.ToString("MMMM");
        Status = IsWeek ? "" : query.FirstDate > today ? "Upcoming"
            : query.LastDate >= today ? "In progress"
            : Closed.Count == 0 || previous.Population.Closed.Count == 0 ? "No comparable closed trades"
            : comparison.ClosedTrades.PercentStatus != PeriodPercentStatus.Defined ||
              !current.Evidence.ClosedTrades.Select(t => (t.Account.Id, t.PricingCurrency)).ToHashSet()
                  .SetEquals(previous.Evidence.ClosedTrades.Select(t => (t.Account.Id, t.PricingCurrency)))
                ? "No comparable account and currency groups" : "";
        Compare = !IsWeek && Status.Length == 0;
        var now = Index(comparison.CurrentPatterns);
        var before = Compare ? Index(comparison.PreviousPatterns) : [];
        var days = current.ActiveDays.SelectMany(day => day.ClosedTrades.TradeIds.Select(id => (id, day.Date)))
            .ToDictionary(x => x.id, x => x.Date);
        var ids = now.Keys.Union(before.Keys).ToArray();
        string Name(Guid id) => now.GetValueOrDefault(id)?.Mistake.Name ?? before.GetValueOrDefault(id)?.Mistake.Name ?? "Unavailable mistake";
        var repeatedNames = ids.GroupBy(Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        AllMistakes = ids.Select(id =>
        {
            string name = Name(id);
            if (repeatedNames.Contains(name)) name += $" · {id.ToString("N")[..8]}";
            var selected = Trades(current, now.GetValueOrDefault(id), name);
            string dates = IsWeek ? string.Join(", ", selected.Ids.Select(i => days[i]).Distinct().Order().Select(d => d.ToString("ddd"))) : "";
            return new ReviewMistake(id, name, dates, selected,
                Compare ? Trades(previous, before.GetValueOrDefault(id), name) : null);
        }).OrderByDescending(row => row.Change).ThenByDescending(row => row.Current.Count)
          .ThenBy(row => row.Name).ThenBy(row => row.Id).ToArray();
        Highlights = AllMistakes.Where(row => !IsWeek || row.Current.Count >= 2).Take(2).ToArray();
    }

    private static Dictionary<Guid, PeriodMistakeSummary> Index(PeriodReviewPatterns patterns) =>
        patterns.Mistakes.Where(m => m.ClosedFrequency > 0).ToDictionary(m => m.Mistake.Id);

    private static ReviewTrades Trades(PeriodReviewStatistics period, PeriodMistakeSummary? summary, string name) =>
        new(period.Evidence.Query, name, summary?.Accounts.SelectMany(a => a.ClosedTradeIds).Distinct().ToArray() ?? [],
            period.Population.Closed.Count);

    public bool IsWeek { get; }
    public bool Compare { get; }
    public bool CanCompareResults => IsWeek || Compare;
    public string PreviousMonth { get; }
    public string CurrentMonth { get; }
    public string Status { get; }
    public string Heading => IsWeek ? "Repeated mistakes" : "Mistakes on closed trades";
    public IReadOnlyList<ReviewMistake> AllMistakes { get; }
    public IReadOnlyList<ReviewMistake> Highlights { get; }
    public string Empty => Highlights.Count > 0 ? "" : Closed.Count == 0 ? "No closed trades in this period."
        : IsWeek ? "No mistake was marked on two or more closed trades." : "No mistakes marked on closed trades.";
    public ReviewTrades Closed { get; }
    public int TradingDays { get; }
    public int Completed { get; }
    public int Drafts { get; }
    public string JournalLabel => $"{Completed} completed" + (Drafts == 0 ? "" : $" · {Drafts} draft{(Drafts == 1 ? "" : "s")}");
    public bool NoNet => Net.Count == 0;
    public IReadOnlyList<ReviewNet> Net { get; }
}
