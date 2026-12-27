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
    private IReadOnlyList<T> _visibleRows;
    private int _offset;

    protected PeriodDetailTable(IReadOnlyList<T> rows)
    {
        Rows = _visibleRows = rows;
        PreviousCommand = new RelayCommand(() => Move(-PageSize), () => _offset > 0);
        NextCommand = new RelayCommand(() => Move(PageSize), () => _offset + PageSize < _visibleRows.Count);
    }

    public IReadOnlyList<T> Rows { get; }
    public bool HasRows => _visibleRows.Count > 0;
    public bool HasPages => _visibleRows.Count > PageSize;
    public IEnumerable<T> Page => _visibleRows.Skip(_offset).Take(PageSize);
    public string PageLabel => HasRows ? $"{_offset + 1}–{Math.Min(_offset + PageSize, _visibleRows.Count)} of {_visibleRows.Count}" : "";
    public IRelayCommand PreviousCommand { get; }
    public IRelayCommand NextCommand { get; }

    protected void ShowRows(IReadOnlyList<T> rows)
    {
        _visibleRows = rows;
        _offset = 0;
        OnPropertyChanged(string.Empty);
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private void Move(int delta)
    {
        if (_offset + delta < 0 || _offset + delta >= _visibleRows.Count) return;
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
        return For(additional.Concat(known));
    }

    public static Func<Guid?, string> For(IEnumerable<(Guid? Id, string? Name)> accounts)
    {
        var names = accounts.Where(a => a.Id.HasValue).GroupBy(a => a.Id!.Value)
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

public sealed record PeriodPlanRow(ReviewPlanDay Day, string Account, bool OutsidePeriod,
    ReviewPreparationRow? Latest, IReadOnlyList<ReviewPreparationRow> Earlier, bool IsSaved)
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
    public bool HasSavedDetails => IsSaved && (HasLatest || HasEarlier);
    public IEnumerable<ReviewPreparationRow> Revisions => Latest is null ? Earlier : Earlier.Prepend(Latest);
}

public sealed class PeriodPlanTable : PeriodDetailTable<PeriodPlanRow>
{
    private static IEnumerable<(Guid? Id, string? Name)> PlanAccounts(ReviewPlanEvidence? plan) =>
        plan is null ? [] : plan.Days.Select(d => (d.Key.AccountId, d.AccountName))
            .Concat(plan.Revisions.Select(r => (r.Key.AccountId, (string?)r.Account.Name)));

    public PeriodPlanTable(PeriodReviewEvidence evidence) : this(evidence.Preparation,
        PeriodDetailAccountNames.For(evidence, PlanAccounts(evidence.Preparation)), saved: false)
    {
        PreviousLabel = $"Previous period · {evidence.Query.FirstDate:dd MMM yyyy} – {evidence.Query.LastDate:dd MMM yyyy}";
    }

    internal static PeriodPlanTable FromSaved(ReviewPlanEvidence? plan, IEnumerable<(Guid? Id, string? Name)> accounts) =>
        new(plan, PeriodDetailAccountNames.For(PlanAccounts(plan).Concat(accounts)), saved: true);

    private PeriodPlanTable(ReviewPlanEvidence? plan, Func<Guid?, string> accountName, bool saved)
        : base(BuildRows(plan, accountName, saved))
    {
        ToggleDatesCommand = new RelayCommand(() =>
        {
            _showAll = !_showAll;
            ShowRows(_showAll ? Rows : _planned);
        }, () => CanToggleDates);
        if (plan is null) { Summary = "Preparation was not captured."; return; }
        var selected = Rows.Where(r => !r.OutsidePeriod).ToArray();
        Summary = selected.Length == 0 ? "No plan records in this period." :
            $"{selected.Count(r => r.Day.State is ReviewPlanState.Ready or ReviewPlanState.ReadyWithDraft)} ready" +
            $" · {selected.Count(r => r.Day.State == ReviewPlanState.DraftOnly)} draft only" +
            $" · {selected.Count(r => r.Day.State == ReviewPlanState.NoPlan)} without a plan";
        if (saved && Rows.Any(r => r.Day.State == ReviewPlanState.NoPlan))
        {
            _planned = Rows.Where(r => r.Day.State != ReviewPlanState.NoPlan).ToArray();
            CanToggleDates = true;
            ShowRows(_planned);
        }
        // The application already resolves the actual plan per trade. A later Ready
        // revision, or one for a different account, must never be treated as eligible.
        Timing = plan.Trades.GroupBy(t => (t.AccountId, t.Inclusion)).Select(group =>
        {
            string population = group.Key.Inclusion switch
            {
                DailyReviewTradeInclusion.ClosedOnDate => "Closed trades",
                DailyReviewTradeInclusion.OpenActivityOnDate => "Open activity",
                _ => "Unknown trade status",
            };
            return new PeriodPlanTiming(accountName(group.Key.AccountId), population,
                group.Count(t => t.Timing == ReviewPlanTiming.AtOrBeforeEntry),
                group.Count(t => t.Timing == ReviewPlanTiming.ReadyAfterEntry),
                group.Count(t => t.Timing == ReviewPlanTiming.NoReadyRevision),
                group.Count(t => t.Timing == ReviewPlanTiming.UnknownEntryTime),
                group.Count(t => t.InstrumentMatch == ReviewPlanMatch.MatchesRecordedIdentity),
                group.Count(t => t.SetupMatch == ReviewPlanMatch.MatchesRecordedIdentity),
                group.Count(t => t.SetupMatch == ReviewPlanMatch.Unknown),
                group.Count(t => t.StandAsideIntent == true), group.Count(t => t.CurrencyMatches == false));
        }).ToArray();
    }

    private static IReadOnlyList<PeriodPlanRow> BuildRows(ReviewPlanEvidence? plan, Func<Guid?, string> accountName, bool saved)
    {
        if (plan is null) return [];
        var revisions = plan.Revisions.ToLookup(r => (r.Key, r.Id.PlanId));
        return plan.Days.OrderByDescending(d => d.Key.NewYorkDate).ThenBy(d => d.Key.AccountId).Select(day =>
        {
            var ready = day.PlanId is { } id
                ? revisions[(day.Key, id)].OrderByDescending(r => r.Id.Revision).Select(r => new ReviewPreparationRow(r)).ToArray()
                : [];
            var latest = ready.FirstOrDefault(r => r.Source.Id.Revision == day.LatestReadyRevision);
            return new PeriodPlanRow(day, accountName(day.Key.AccountId), day.Key.NewYorkDate < plan.FirstDate || day.Key.NewYorkDate > plan.LastDate,
                latest, ready.Where(r => r != latest).ToArray(), saved);
        }).ToArray();
    }

    public string Summary { get; }
    private readonly IReadOnlyList<PeriodPlanRow> _planned = [];
    private bool _showAll;
    public bool CanToggleDates { get; }
    public string DatesLabel => _showAll ? "Hide dates without plans" : "Show all dates";
    public IRelayCommand ToggleDatesCommand { get; }
    public string PreviousLabel { get; } = "Previous period";
    public IReadOnlyList<PeriodPlanTiming> Timing { get; } = [];
    public bool HasTiming => Timing.Count > 0;
}

public sealed record PeriodPlanTiming(string Account, string Population, int Ready, int Later, int NoReady,
    int UnknownTime, int Instruments, int Setups, int UnknownSetup, int StandAside, int CurrencyMismatches)
{
    public string Matches => $"Matches · {Instruments} instrument · {Setups} setup · {UnknownSetup} unknown setup" +
        $" · {StandAside} stand aside · {CurrencyMismatches} currency mismatches";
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
    private bool _showSources;
    public bool ShowSources { get => _showSources; set => SetProperty(ref _showSources, value); }
    public string Notice { get; }

    public PeriodRuleTable(PeriodReviewPatterns patterns) : base(BuildRows(patterns))
    {
        int excluded = patterns.UnattributedAssessments.Count;
        Notice = ((HasRows ? "" : "No rule coverage for this period.") +
            (excluded == 0 ? "" : $" {excluded} assessments excluded because their dates are unknown.")).Trim();
    }

    private static IReadOnlyList<PeriodRuleRow> BuildRows(PeriodReviewPatterns patterns)
    {
        var accountName = PeriodDetailAccountNames.For(patterns.Evidence, patterns.Rules.Select(rule =>
            (rule.Scope.AccountId, rule.Targets.Select(t => t.Latest?.AccountNameAtAssessment).FirstOrDefault(n => n is not null))));
        return patterns.Rules.Select(rule => new PeriodRuleRow(rule, accountName(rule.Scope.AccountId)))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenByDescending(r => r.Source.Rule.Revision).ThenBy(r => r.Source.TargetKind).ThenBy(r => r.Account).ToArray();
    }
}
