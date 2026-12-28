using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Desktop.ViewModels.TradingPlans;
using PersonalTradingJournal.Domain.Rules;

namespace PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

/// <summary>Limit the visual tree, never the counts. Moving between pages uses the same evidence.</summary>
public abstract class PeriodDetailTable<T> : ObservableObject
{
    private const int PageSize = 10;
    private int _offset;

    protected PeriodDetailTable(IReadOnlyList<T> rows)
    {
        Rows = rows;
        PreviousCommand = new RelayCommand(() => Move(-PageSize), () => _offset > 0);
        NextCommand = new RelayCommand(() => Move(PageSize), () => _offset + PageSize < Rows.Count);
    }

    public IReadOnlyList<T> Rows { get; }
    public bool HasRows => Rows.Count > 0;
    public bool HasPages => Rows.Count > PageSize;
    public IEnumerable<T> Page => Rows.Skip(_offset).Take(PageSize);
    public string PageLabel => HasRows ? $"{_offset + 1}–{Math.Min(_offset + PageSize, Rows.Count)} of {Rows.Count}" : "";
    public IRelayCommand PreviousCommand { get; }
    public IRelayCommand NextCommand { get; }

    private void Move(int delta)
    {
        if (_offset + delta < 0 || _offset + delta >= Rows.Count) return;
        _offset += delta;
        OnPropertyChanged(nameof(Page));
        OnPropertyChanged(nameof(PageLabel));
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }
}

// Keep exact accounts distinguishable even if two use the same display name.
internal static class PeriodDetailAccountNames
{
    public static Func<Guid?, string> For(PeriodReviewEvidence evidence, IEnumerable<(Guid? Id, string? Name)> additional)
    {
        var known = evidence.ClosedTrades.Concat(evidence.ActivityContext).Select(t => (Id: (Guid?)t.Account.Id, Name: t.Account.Name))
            .Concat(evidence.Journals.Select(j => (Id: j.TradingAccountId, Name: j.AccountName)));
        var names = additional.Concat(known).Where(a => a.Id.HasValue).GroupBy(a => a.Id!.Value)
            .ToDictionary(g => g.Key, g => g.Select(a => a.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Unavailable account");
        var repeated = names.Values.Append("All accounts").GroupBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        return id =>
        {
            if (id is null) return "All accounts";
            var name = names.GetValueOrDefault(id.Value) ?? "Unavailable account";
            return repeated.Contains(name) || name == "Unavailable account" ? $"{name} · {id.Value.ToString("N")[..8]}" : name;
        };
    }
}

public sealed record PeriodResultRow(string Account, string Currency, int Closed, decimal? WinRate, decimal? Net, decimal? Change)
{
    public string RateLabel => WinRate is { } rate ? $"{rate:0.#}%" : "—";
    public string NetLabel => Amount(Net);
    public string ChangeLabel => Amount(Change);
    private static string Amount(decimal? amount) => amount?.ToString("+#,##0.00;-#,##0.00;0.00") ?? "—";
}

public sealed class PeriodResultTable : PeriodDetailTable<PeriodResultRow>
{
    public PeriodResultTable(PeriodReviewComparison comparison, bool canCompare)
        : base(BuildRows(comparison, canCompare))
    {
        ChangeHeading = comparison.Current.Evidence.Query.Kind == ReviewPeriodKind.Week ? "vs prior week" : "vs prior month";
    }

    public string ChangeHeading { get; }
    public string Empty => HasRows ? "" : "No closed trades in this period.";

    private static IReadOnlyList<PeriodResultRow> BuildRows(PeriodReviewComparison comparison, bool canCompare)
    {
        var accountName = PeriodDetailAccountNames.For(comparison.Current.Evidence, []);
        var rows = new List<PeriodResultRow>();
        foreach (var group in comparison.Groups)
        {
            // Exclude currency totals and open-only groups. Use the same strict Net coverage as the overview.
            if (group.AccountId is null || group.Current is not { } current || current.Population.Closed.Count == 0) continue;
            var net = current.Net.Outcomes.Metrics;
            rows.Add(new(accountName(group.AccountId), group.Currency, current.Population.Closed.Count,
                net.WinRatePercent, net.Total, canCompare ? group.Net.Absolute : null));
        }
        return rows.OrderBy(r => r.Currency).ThenBy(r => r.Account, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}

public sealed record PeriodPlanRow(ReviewPlanDay Day, string Account, bool OutsidePeriod,
    ReviewPreparationRow? Latest, IReadOnlyList<ReviewPreparationRow> Earlier)
{
    public string Date => Day.Key.NewYorkDate.ToString("dd MMM yyyy");
    public string State => Day.State switch
    {
        ReviewPlanState.Ready => "Ready",
        ReviewPlanState.ReadyWithDraft => "Ready + newer draft",
        ReviewPlanState.DraftOnly => "Draft only",
        _ => "No plan",
    };
    public bool HasLatest => Latest is not null;
    public bool HasEarlier => Earlier.Count > 0;
    public string EarlierLabel => $"Earlier ({Earlier.Count})";
}

public sealed class PeriodPlanTable : PeriodDetailTable<PeriodPlanRow>
{
    public PeriodPlanTable(PeriodReviewEvidence evidence) : this(evidence, PeriodDetailAccountNames.For(evidence,
        evidence.Preparation is not { } p ? [] : p.Days.Select(d => (d.Key.AccountId, d.AccountName))
            .Concat(p.Revisions.Select(r => (r.Key.AccountId, (string?)r.Account.Name))))) { }

    private PeriodPlanTable(PeriodReviewEvidence evidence, Func<Guid?, string> accountName)
        : base(BuildRows(evidence.Preparation, accountName))
    {
        var plan = evidence.Preparation;
        if (plan is null) { Summary = "Preparation was not captured."; return; }
        var selected = plan.Days.Where(d => d.Key.NewYorkDate >= plan.FirstDate && d.Key.NewYorkDate <= plan.LastDate).ToArray();
        int readyPlans = selected.Count(d => d.State is ReviewPlanState.Ready or ReviewPlanState.ReadyWithDraft);
        int drafts = selected.Count(d => d.State == ReviewPlanState.DraftOnly);
        int missing = selected.Count(d => d.State == ReviewPlanState.NoPlan);
        var counts = new List<string>();
        if (readyPlans > 0) counts.Add($"{readyPlans} ready");
        if (drafts > 0) counts.Add($"{drafts} draft only");
        if (missing > 0) counts.Add($"{missing} without a plan");
        Summary = counts.Count == 0 ? "No plan records in this period." : string.Join(" · ", counts);

        // A Ready revision created after entry does not count as advance preparation.
        var closed = plan.Trades.Where(t => t.Inclusion == DailyReviewTradeInclusion.ClosedOnDate).ToArray();
        if (closed.Length == 0) return;
        int ready = closed.Count(t => t.Timing == ReviewPlanTiming.AtOrBeforeEntry);
        int late = closed.Count(t => t.Timing == ReviewPlanTiming.ReadyAfterEntry);
        int unknown = closed.Count(t => t.Timing == ReviewPlanTiming.UnknownEntryTime);
        EntrySummary = $"Ready by entry · {ready} of {closed.Length} closed {(closed.Length == 1 ? "trade" : "trades")}" +
            (late == 0 ? "" : $" · {late} ready later") +
            (unknown == 0 ? "" : $" · {unknown} unknown entry time");
    }

    private static IReadOnlyList<PeriodPlanRow> BuildRows(ReviewPlanEvidence? plan, Func<Guid?, string> accountName)
    {
        if (plan is null) return [];
        var revisions = plan.Revisions.ToLookup(r => (r.Key, r.Id.PlanId));
        return plan.Days.Where(d => d.State != ReviewPlanState.NoPlan)
            .OrderByDescending(d => d.Key.NewYorkDate).ThenBy(d => d.Key.AccountId).Select(day =>
        {
            var ready = day.PlanId is { } id
                ? revisions[(day.Key, id)].OrderByDescending(r => r.Id.Revision).Select(r => new ReviewPreparationRow(r)).ToArray()
                : [];
            var latest = ready.FirstOrDefault(r => r.Source.Id.Revision == day.LatestReadyRevision);
            return new PeriodPlanRow(day, accountName(day.Key.AccountId), day.Key.NewYorkDate < plan.FirstDate || day.Key.NewYorkDate > plan.LastDate,
                latest, ready.Where(r => r != latest).ToArray());
        }).ToArray();
    }

    public string Summary { get; }
    public string EntrySummary { get; } = "";
}

public sealed record PeriodRuleRow(PeriodRuleSummary Source, string Account)
{
    public string Name => Source.Rule.Definition.Name;
    public string Target => Source.TargetKind == TradingRuleTargetKind.Trade ? "Trade" : "New York-day";
    public string Heading => $"{Name} · revision {Source.Rule.Revision} · {Target} targets · {Account}";
    public string Scope => $"{Target} · {Account} · v{Source.Rule.Revision}";
    public string Qualification => Source.VersionState switch
    {
        PeriodRuleVersionState.SupersededGlobal => "Superseded · recorded only",
        PeriodRuleVersionState.NotInActiveGlobalCatalog => "Inactive or unavailable · recorded only",
        PeriodRuleVersionState.LegacyScoped => "Historical scope · recorded only",
        _ when Source.Denominator == PeriodRuleDenominator.RecordedTargetsOnly => "Recorded targets only",
        _ => "",
    };
    public string Text => $"Assessed as compliant: {Source.Compliant} · Confirmed violation: {Source.ConfirmedViolation} · " +
        $"Cannot evaluate: {Source.CannotEvaluate} · Not assessed: {Source.NotAssessed}";
    public string Sources => $"{Source.TargetCount} targets · {Source.LatestManual} manual · {Source.LatestAutomatic} calculated";
    public string Warning
    {
        get
        {
            static string? Count(int count, string label) => count == 0 ? null : $"{count} {label}{(count == 1 ? "" : "s")}";
            return string.Join(" · ", new[] { Count(Source.UnavailableTargets, "unavailable target"),
                Count(Source.ChangedTargets, "changed target"),
                Source.TargetsWithChangedOrUnavailableEvidence is > 0 and var changed ? $"{changed} with changed or unavailable evidence" : null }
                .Where(s => s is not null));
        }
    }
}

public sealed class PeriodRuleTable : PeriodDetailTable<PeriodRuleRow>
{
    public string Notice { get; }

    public PeriodRuleTable(PeriodReviewPatterns patterns) : base(BuildRows(patterns))
    {
        int excluded = patterns.UnattributedAssessments.Count;
        int total = patterns.Rules.Select(r => r.Rule.RuleId).Distinct().Count();
        int assessed = Rows.Select(r => r.Source.Rule.RuleId).Distinct().Count();
        Notice = total == 0 ? "No rules for this period." : $"Rules with assessments · {assessed} of {total}";
        if (excluded > 0) Notice += $" · {excluded} excluded due to unknown dates";
    }

    private static IReadOnlyList<PeriodRuleRow> BuildRows(PeriodReviewPatterns patterns)
    {
        var accountName = PeriodDetailAccountNames.For(patterns.Evidence, patterns.Rules.Select(rule =>
            (rule.Scope.AccountId, rule.Targets.Select(t => t.Latest?.AccountNameAtAssessment).FirstOrDefault(n => n is not null))));
        return patterns.Rules.Where(rule => rule.Assessed > 0)
            .Select(rule => new PeriodRuleRow(rule, accountName(rule.Scope.AccountId)))
            .OrderByDescending(r => r.Source.ConfirmedViolation)
            .ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenByDescending(r => r.Source.Rule.Revision).ThenBy(r => r.Source.TargetKind).ThenBy(r => r.Account).ToArray();
    }
}
