using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.DailyReview.Coaching;

namespace PersonalTradingJournal.Desktop.ViewModels.DailyReview;

/// <summary>One compact presentation for the validated preview and the saved snapshot.</summary>
public sealed class DayReport
{
    public IReadOnlyList<DayResult> Results { get; }
    public IReadOnlyList<DayHighlight> Highlights { get; }
    public string Activity { get; }

    internal DayReport(DailyReviewStatistics facts, CoachingResponse response)
    {
        Results = facts.Currencies.Where(c => c.Population.Closed.Count > 0)
            .Select(c => new DayResult(c.Currency, c.Net, c.Population)).ToArray();
        int excluded = facts.Population.ExcludedOpenActivity.Count + facts.Population.ExcludedUnavailableLifecycle.Count;
        Activity = (Results.Count, excluded) switch
        {
            (0, 0) => "No closed trades",
            (0, _) => $"No closed trades · {excluded} excluded from P&L",
            (_, 0) => "",
            _ => $"{excluded} excluded from P&L",
        };

        var highlights = new List<DayHighlight>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Add("Key takeaway", [response.DaySummary.Text]);
        Add("Observation", response.BehaviorObservations.Concat(response.ExecutionObservations).Select(o => o.Text));
        Add("Next step", response.ImprovementSuggestions.Select(s => s.Text));
        Add("What’s unclear", response.Uncertainties.Select(s => s.Text));
        Highlights = highlights;

        void Add(string heading, IEnumerable<string> candidates)
        {
            foreach (var text in candidates)
            {
                string line = Lead(text.Trim());
                if (line.Length == 0 || !seen.Add(line)) continue;
                highlights.Add(new(heading, line));
                break;
            }
        }
    }

    // Older reports can contain several paragraphs per item. Prefer a complete sentence,
    // keeping decimal amounts intact. Full statements stay available in the saved analysis.
    private static string Lead(string text)
    {
        const int limit = 160;
        for (int i = 0; i < Math.Min(text.Length - 1, limit); i++)
            if (text[i] is '\r' or '\n' || (text[i] is '.' or '!' or '?' && char.IsWhiteSpace(text[i + 1])))
                return text[..(i + 1)].TrimEnd();
        if (text.Length <= limit) return text;
        int end = text.LastIndexOf(' ', limit - 1);
        if (end <= 0) end = char.IsHighSurrogate(text[limit - 2]) ? limit - 2 : limit - 1;
        return text[..end].TrimEnd() + "…";
    }
}

public sealed record DayHighlight(string Heading, string Text);

public sealed record DayResult(string Currency, DailyReviewPnlStatistics Net, DailyReviewPopulation Population)
{
    private int Closed => Population.Closed.Count;
    public string Amount => Net.Metrics.Total is decimal total
        ? $"{total:+#,0.00;-#,0.00;0.00} {Currency}" : $"Unavailable · {Currency}";
    public int Sign => Math.Sign(Net.Metrics.Total ?? 0m);
    public string Outcomes => Net.Metrics.Total is null
        ? Population.ClosedUnknownCosts.Count > 0
            ? $"{Closed} closed · Missing costs on {Population.ClosedUnknownCosts.Count}"
            : $"{Closed} closed · Net known for {Net.Known.Count}/{Closed}"
        : $"{Closed} closed · {Net.Wins.Count} {(Net.Wins.Count == 1 ? "win" : "wins")} · " +
          $"{Net.Losses.Count} {(Net.Losses.Count == 1 ? "loss" : "losses")}" +
          (Net.BreakEvens.Count > 0 ? $" · {Net.BreakEvens.Count} flat" : "");
}
