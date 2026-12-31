using System.Text.Json;
using System.Text.Json.Nodes;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Desktop.Tests.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;
using PersonalTradingJournal.Domain.Rules;

namespace PersonalTradingJournal.Desktop.Tests.PeriodReviews;

public sealed class PeriodOverviewTests
{
    internal sealed class Goals : IPeriodGoalRepository
    {
        public readonly Dictionary<PeriodReviewQuery, PeriodGoal> Values = [];
        public Task<PeriodGoal> GetAsync(PeriodReviewQuery period, CancellationToken cancellationToken = default)
            => Task.FromResult(Values.GetValueOrDefault(period, PeriodGoal.Empty));

        public Task<PeriodGoal> SaveAsync(PeriodReviewQuery period, string text, long expectedRevision, CancellationToken cancellationToken = default)
        {
            if (Values.GetValueOrDefault(period, PeriodGoal.Empty).Revision != expectedRevision) throw new PeriodGoalConflictException();
            return Task.FromResult(Values[period] = new(text.Trim(), expectedRevision + 1));
        }

        public Task<PeriodGoal> ClearHistoricalAsync(PeriodReviewQuery period, long expectedRevision, CancellationToken cancellationToken = default)
        {
            if (period.Scope.AccountId is null || !Values.TryGetValue(period, out var current) || current.Text.Length == 0)
                throw new PeriodGoalConflictException();
            return SaveAsync(period, "", expectedRevision, cancellationToken);
        }
    }

    [Fact]
    public async Task SkeletonCoversActivationAndRefreshAndClearsOnCancellationOrFailure()
    {
        var f = new PeriodFixture(goals: new Goals());
        var vm = f.Vm;
        var query = vm.Query!;
        var pending = new TaskCompletionSource<PeriodComparisonEvidenceResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Reader.Handler = (_, _) => pending.Task;
        var initial = vm.ActivateAsync();
        Assert.True(vm.ShowLoadingSkeleton);
        pending.SetResult(new(PeriodEvidenceStatus.Ready, PeriodFixture.Pair(query), null));
        await initial;
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.NotNull(vm.Current);

        vm.GoalText = "Keep this draft";
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.ShowLoadingSkeleton);
        Assert.True(vm.CancelLoadCommand.CanExecute(null));
        vm.CancelLoadCommand.Execute(null);
        Assert.False(vm.ShowLoadingSkeleton);
        pending.SetResult(new(PeriodEvidenceStatus.Ready, PeriodFixture.Pair(query), null));
        await refresh;
        Assert.Null(vm.Current);
        Assert.Equal(query, vm.Query);
        Assert.Equal("Keep this draft", vm.GoalText);
        f.Reader.Handler = (_, _) => throw new IOException();
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.NotNull(vm.CurrentError);
        vm.Deactivate();
    }

    [Fact]
    public async Task FocusStaysScopedAndRefreshAndConflictProtectUnsavedWork()
    {
        var goals = new Goals();
        var week = new PeriodFixture(goals: goals);
        var vm = week.Vm;
        await vm.ActivateAsync();
        var q = vm.Query!;
        vm.GoalText = "Check planned entries";
        vm.NextPeriodCommand.Execute(null);
        Assert.Equal(q, vm.Query);
        Assert.False(vm.TryLeave());
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.GoalDirty);
        await vm.SaveGoalCommand.ExecuteAsync(null);
        Assert.Equal("Check planned entries", goals.Values[q].Text);
        Assert.True(vm.TryLeave());
        vm.NextPeriodCommand.Execute(null); await vm.LoadTask;
        Assert.Empty(vm.GoalText);
        vm.PreviousPeriodCommand.Execute(null); await vm.LoadTask;
        Assert.Equal("Check planned entries", vm.GoalText);
        goals.Values[q] = new("A concurrent edit", 2);
        vm.GoalText = "Retain this";
        await vm.SaveGoalCommand.ExecuteAsync(null);
        Assert.False(vm.SaveGoalCommand.CanExecute(null));
        Assert.Equal("Retain this", vm.GoalText);
        Assert.Equal("Reload", vm.UndoLabel);
        await vm.UndoGoalCommand.ExecuteAsync(null);
        Assert.Equal("A concurrent edit", vm.GoalText);
        vm.SelectedAccount = vm.Accounts.First(a => a.Id.HasValue); await vm.LoadTask;
        Assert.Empty(vm.GoalText);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(ReviewPeriodKind.Week, 4)]
    [InlineData(ReviewPeriodKind.Month, 1)]
    public async Task SavedFocusAppearsOnlyInTheFollowingPeriodForTheSameAccount(ReviewPeriodKind kind, int januaryStart)
    {
        var fixture = new PeriodFixture(kind, new DateTimeOffset(2026, 12, 30, 15, 0, 0, TimeSpan.Zero), new Goals());
        fixture.Reader.Handler = (q, _) => Task.FromResult(new PeriodComparisonEvidenceResult(
            PeriodEvidenceStatus.Ready, PeriodFixture.Pair(q, empty: true), null));
        var vm = fixture.Vm;
        await vm.ActivateAsync();
        var originalDate = vm.SelectedDate;
        vm.GoalText = "Check planned entries";
        await vm.SaveGoalCommand.ExecuteAsync(null);
        vm.SelectedAccount = vm.Accounts.Single(a => a.Id.HasValue); await vm.LoadTask;
        vm.GoalText = "Review every exit";
        await vm.SaveGoalCommand.ExecuteAsync(null);
        Assert.Null(vm.CurrentFocus);

        vm.NextPeriodCommand.Execute(null); await vm.LoadTask;
        Assert.Equal(new DateOnly(2027, 1, januaryStart), vm.Query!.FirstDate);
        Assert.Equal("Review every exit", vm.CurrentFocus);
        Assert.Empty(vm.GoalText);
        vm.SelectedAccount = vm.Accounts.Single(a => a.Id is null); await vm.LoadTask;
        Assert.Equal("Check planned entries", vm.CurrentFocus);
        vm.GoalText = "New draft";
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Check planned entries", vm.CurrentFocus);
        Assert.Equal("New draft", vm.GoalText);
        await vm.UndoGoalCommand.ExecuteAsync(null);
        vm.NextPeriodCommand.Execute(null); await vm.LoadTask;
        Assert.Null(vm.CurrentFocus);

        vm.SelectedDate = originalDate; await vm.LoadTask;
        vm.GoalText = "";
        await vm.SaveGoalCommand.ExecuteAsync(null);
        vm.NextPeriodCommand.Execute(null); await vm.LoadTask;
        Assert.Null(vm.CurrentFocus);
        vm.Deactivate();
    }

    [Fact]
    public async Task InlineAnalysisUsesTheSavedIdThenLatestOnRefreshAndNeverLeaksAcrossPeriods()
    {
        var store = new ManualReviewWorkspaceTests.Store();
        var f = new PeriodFixture(manual: store);
        var vm = f.Vm;
        await vm.ActivateAsync();
        Assert.True(vm.Insight?.ShowJournal);
        var manual = vm.Manual!;
        await manual.OpenCommand.ExecuteAsync(null);
        manual.ResponseText = ManualReviewWorkspaceTests.Response(store.Draft!);
        await manual.ValidateCommand.ExecuteAsync(null);
        var saved = PeriodReviewSnapshot.FromManual(store.Draft!, CancellationToken.None).Review;
        var newer = PeriodFixture.Saved(vm.Query!);
        f.Store.Items.Add(newer with { Summary = newer.Summary with { GeneratedAtUtc = saved.Summary.GeneratedAtUtc.AddHours(1) } });
        f.Store.Items.Add(saved);
        await manual.SaveCommand.ExecuteAsync(null);
        Assert.False(manual.IsOpen);
        Assert.True(vm.Insight?.ShowAnalysis);
        Assert.Contains("Insufficient evidence", vm.Insight!.Lines[0].Text);
        Assert.True(vm.Insight.CanSwitch);
        vm.Insight.FullReportCommand.Execute(null);
        Assert.Equal(saved.PacketId, vm.Report!.Response!.PacketId);
        vm.BackCommand.Execute(null);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Contains("Synthetic interpretation", vm.Insight!.Lines[0].Text);
        var pending = new TaskCompletionSource<SavedPeriodReview?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Store.Detail = (_, _) => { started.TrySetResult(); return pending.Task; };
        var first = vm.RefreshCommand.ExecuteAsync(null); await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(vm.ShowLoadingSkeleton);
        vm.NextPeriodCommand.Execute(null); await vm.LoadTask;
        pending.SetResult(saved); await first;
        Assert.False(vm.ShowLoadingSkeleton);
        Assert.True(vm.Insight?.ShowJournal);
        Assert.False(vm.Insight!.CanSwitch);
        Assert.Null(vm.Report);
        Assert.Empty(vm.History);
        Assert.Equal(0, f.Provider.Calls);
        vm.Deactivate();
    }

    [Fact]
    public async Task LargeMonthRetainsJournalCoverageAndReportAndRejectsBrokenLocalSources()
    {
        var store = new ManualReviewWorkspaceTests.Store();
        var f = new PeriodFixture(ReviewPeriodKind.Month, manual: store);
        var q = f.Vm.Query!;
        var sample = Example(q);
        var rules = Enumerable.Range(1, 25).Select(n =>
            TradingRuleRevision.Create(Guid.NewGuid(), new($"Rule {n}"), sample.Previous.Query.FromUtc)).ToArray();
        var pair = sample with
        {
            Previous = sample.Previous with { ApplicableRules = rules },
            Current = sample.Current with { ApplicableRules = rules, Journals = [.. sample.Current.Journals,
                ReviewFixture.Journal(ReviewFixture.AccountId, "Trading", q.FirstDate)] }
        };
        var packet = Assert.IsType<PeriodCoachingPacket>(PeriodCoachingPacketBuilder.BuildForManualReview(pair).Packet);
        var sources = JsonNode.Parse(packet.Json)!["content"]!["sources"]!.AsObject();
        Assert.DoesNotContain("brotli-base64", packet.ProviderJson);
        store.Draft = new(Guid.NewGuid(), 1, new(ManualReviewKind.Monthly, q.FirstDate, null, "All accounts"),
            q.BeforeUtc.AddDays(1), packet.Json, packet.ProviderJson, "");
        await f.Vm.ActivateAsync();
        var manual = f.Vm.Manual!;
        await manual.OpenCommand.ExecuteAsync(null);
        Assert.Equal("Selected · 2 entries (1 draft)\nPrevious · 1 entry (0 drafts)", manual.JournalCoverage);
        Assert.Equal("50 closed · 2 trade examples", manual.TradeCoverage);
        Assert.Contains("40 closed · 2 trade examples", manual.ComparisonCoverage);
        manual.ResponseText = ManualReviewWorkspaceTests.Response(store.Draft);
        await manual.ValidateCommand.ExecuteAsync(null);
        Assert.Equal(packet.PacketId, Assert.IsType<PeriodReport>(manual.Preview).Response!.PacketId);
        f.Vm.Deactivate();

        void Reject(string key, JsonNode value)
        {
            var invalid = sources.DeepClone();
            invalid[key] = value;
            Assert.Throws<JsonException>(() => PeriodSnapshotSources.Read(JsonSerializer.SerializeToElement(invalid)));
        }
        Reject("length", PeriodSnapshotSources.MaximumExpandedBytes + 1);
        Reject("sha256", "incorrect");
        Reject("completedJournals", 0);
        Reject("data", "AAAA");
    }

    [Fact]
    public async Task MissingCostsLinkToExactTradesAndHistoryWorksWithoutLiveEvidence()
    {
        var f = new PeriodFixture();
        var vm = f.Vm;
        f.Store.Items.Add(PeriodFixture.Saved(vm.Query!));
        await vm.ActivateAsync();
        var metrics = vm.Current!.Overview;
        Assert.Equal(2, metrics.Net.Count);
        Assert.Equal(-12m, metrics.Net.Single(n => n.Currency == "EUR").Amount);
        var usd = metrics.Net.Single(n => n.Currency == "USD");
        Assert.Null(usd.Amount);
        Assert.Single(usd.Missing!.Ids);
        vm.OpenTradesAsync = context =>
        {
            Assert.Equal(usd.Missing.Ids, context.Cohort.TradeIds);
            return Task.CompletedTask;
        };
        await vm.OpenTradesCommand.ExecuteAsync(usd.Missing);
        f.Reader.Handler = (_, _) => throw new IOException();
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.NotNull(vm.CurrentError);
        Assert.True(vm.Insight?.ShowAnalysis);
        vm.HistoryCommand.Execute(null);
        await vm.OpenCommand.ExecuteAsync(vm.History.Single());
        Assert.NotNull(vm.Report);
        vm.BackCommand.Execute(null);
        Assert.True(vm.ShowHistory);
        vm.Deactivate();
    }

    internal static PeriodComparisonEvidence Example(PeriodReviewQuery q, bool duplicateName = true)
    {
        var early = new DailyReviewReference(Guid.NewGuid(), "Early entry", true);
        var stop = new DailyReviewReference(Guid.NewGuid(), "Moved stop", true);
        var other = new DailyReviewReference(Guid.NewGuid(), duplicateName ? "Early entry" : "Unplanned exit", true);
        PeriodReviewEvidence Build(PeriodReviewQuery query, int total, int entries, int stops)
        {
            var trades = Enumerable.Range(0, total).Select(i =>
            {
                var day = query.FirstDate.AddDays(i % Math.Min(5, total));
                var trade = ReviewFixture.Evidence(new(day)).Trades.Single(t => t.PricingCurrency == "EUR");
                var tags = new List<DailyReviewAssignedMistake>();
                void Mark(DailyReviewReference tag) => tags.Add(new(Guid.NewGuid(), tag, trade.CreatedAtUtc, trade.CreatedAtUtc));
                if (i < entries) Mark(early);
                if (i >= total - stops) Mark(stop);
                if (i == 0) Mark(other);
                return trade with { AssignedMistakes = tags };
            }).ToArray();
            return new(query, trades, [], [ReviewFixture.Journal(null, "General journal", query.FirstDate)], [], [], []);
        }
        var previous = PeriodComparisonEvidence.PreviousQuery(q);
        return new(Build(previous, 40, 10, 2), q.Kind == ReviewPeriodKind.Week ? Build(q, 12, 3, 2) : Build(q, 50, 8, 5),
            PeriodSourceConsistency.SingleReadTransaction);
    }

    [Fact]
    public void WeeklyAndMonthlyHighlightsUseDistinctIdsAndComparableCompleteMonths()
    {
        var today = new DateOnly(2026, 12, 24);
        PeriodOverview Read(PeriodComparisonEvidence pair) => new(PeriodReviewComparisonCalculator.Calculate(pair).Comparison!, today);
        var week = Example(new(ReviewPeriodKind.Week, today));
        var weekly = Read(week);
        Assert.Equal(2, weekly.Highlights.Count);
        Assert.Equal(3, weekly.AllMistakes.Count);
        Assert.Equal(3, weekly.Highlights[0].Current.Count);
        Assert.Equal(week.Current.ClosedTrades.Take(3).Select(t => t.TradeId).Order(), weekly.Highlights[0].Current.Ids.Order());
        Assert.Equal(5, weekly.TradingDays);
        Assert.All(weekly.Highlights, row => Assert.Null(row.Previous));

        var month = Example(new(ReviewPeriodKind.Month, new(2026, 11, 12)));
        var monthly = Read(month);
        Assert.True(monthly.Compare);
        Assert.Equal(.25m, monthly.Highlights[0].Previous!.Share);
        Assert.Equal(.16m, monthly.Highlights[0].Current.Share);
        Assert.Equal(month.Previous.Query, monthly.Highlights[0].Previous!.Query);
        Assert.Equal(month.Current.Query, monthly.Highlights[0].Current.Query);
        Assert.Equal("In progress", Read(Example(new(ReviewPeriodKind.Month, today))).Status);
        Assert.False(Read(month with { Consistency = PeriodSourceConsistency.IndependentReads }).Compare);
        Assert.False(Read(month with { Previous = month.Previous with { ClosedTrades = [] } }).Compare);
    }
}
