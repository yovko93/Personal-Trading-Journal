using System.Globalization;
using System.Text.Json;
using PersonalTradingJournal.Application.DailyReview.Coaching;

namespace PersonalTradingJournal.Desktop.ViewModels.DailyReview;

/// <summary>Read the frozen packet once. The live selectors and their newer data are unrelated to this prompt.</summary>
internal sealed record ManualPromptSummary(string Scope, string Trades, string Comparison, string Journals)
{
    public static ManualPromptSummary Read(ManualReviewDraft draft)
    {
        var request = draft.Request;
        bool daily = request.Kind == ManualReviewKind.Daily;
        string date = request.Date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
        string scope = $"{date} · New York · {request.AccountLabel}";
        string dailyJournals = daily ? ReviewJournalCounts.ForPrompt(draft.EvidenceJson) : "";
        try
        {
            using var packet = JsonDocument.Parse(draft.EvidenceJson);
            if (daily)
            {
                var trades = packet.RootElement.GetProperty("content").GetProperty("recordedTradeFacts");
                int closed = trades.EnumerateArray().Count(t => t.GetProperty("inclusion").GetString() == "ClosedOnDate");
                return new(scope, $"{Activity(closed, trades.GetArrayLength() - closed)} · all recorded trades", "", dailyJournals);
            }

            var projection = packet.RootElement.GetProperty("providerProjection");
            var sources = projection.GetProperty("sources");
            string TradeCounts(string side)
            {
                var population = sources.EnumerateArray().Single(s => s.GetProperty("id").GetString() == side + ":statistics")
                    .GetProperty("content").GetProperty("population");
                int closed = population.GetProperty("closed").GetInt32();
                int excluded = population.GetProperty("openActivityExcluded").GetInt32() +
                    population.GetProperty("unavailableLifecycleExcluded").GetInt32();
                int examples = sources.EnumerateArray().Count(s => IsSource(s, side, "Trade"));
                return $"{Activity(closed, excluded)} · {examples} trade example{(examples == 1 ? "" : "s")}";
            }
            // Only projected entries are copied. The local snapshot can contain additional entries and drafts.
            string JournalCounts(string side)
            {
                int entries = 0, drafts = 0;
                foreach (var source in sources.EnumerateArray())
                {
                    if (!IsSource(source, side, "Journal")) continue;
                    entries++;
                    if (source.GetProperty("content").GetProperty("isDraft").GetBoolean()) drafts++;
                }
                return entries == 0 ? "0 entries" :
                    $"{entries} {(entries == 1 ? "entry" : "entries")} ({drafts} draft{(drafts == 1 ? "" : "s")})";
            }
            scope = $"{Dates(projection.GetProperty("currentPeriod"))} · New York · {request.AccountLabel}";
            return new(scope, TradeCounts("current"),
                $"{Dates(projection.GetProperty("previousPeriod"))} · {TradeCounts("previous")}",
                $"Selected · {JournalCounts("current")}\nPrevious · {JournalCounts("previous")}");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return new(scope, "Coverage unavailable. Check the exact prompt before copying.", "", dailyJournals);
        }
    }

    private static bool IsSource(JsonElement source, string side, string kind) =>
        source.GetProperty("period").GetString() == side && source.GetProperty("kind").GetString() == kind;
    private static string Dates(JsonElement period)
    {
        DateOnly Date(string key) => DateOnly.ParseExact(period.GetProperty(key).GetString() ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return FormattableString.Invariant($"{Date("firstDate"):dd MMM yyyy} – {Date("lastDate"):dd MMM yyyy}");
    }
    private static string Activity(int closed, int excluded) => $"{closed} closed" +
        (excluded == 0 ? "" : $" · {excluded} other activity");
}
