using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.ViewModels.Performance;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Performance;

public sealed class PerformanceViewModelTests
{
    [Fact]
    public async Task PeriodShortcutsAndArrowsApplyOneReportWithTheMatchingComparison()
    {
        var fixture = new PerformanceFixture { Now = new(2024, 3, 30, 15, 0, 0, TimeSpan.Zero) };
        using var vm = fixture.Create();
        await vm.ActivateAsync();
        Assert.False(vm.LaterCommand.CanExecute(null));
        vm.ToggleRangeCommand.Execute(null);
        Assert.True(vm.IsDateRangeOpen);
        Assert.False(vm.HasUnappliedChanges);
        vm.ShortcutCommand.Execute(PerformanceShortcut.LastMonth);
        await vm.LoadTask;
        Assert.False(vm.IsDateRangeOpen);
        Assert.Equal(2, fixture.Calls.Count);
        Assert.Equal(new DateOnly(2024, 2, 29), vm.Applied!.Report.Query.Current.ClosedThroughNewYork);
        Assert.Equal(new DateOnly(2024, 1, 31), vm.Applied.Report.Query.Previous!.ClosedThroughNewYork);
        vm.LaterCommand.Execute(null);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2024, 3, 31), vm.Applied.Report.Query.Current.ClosedThroughNewYork);
        vm.ShortcutCommand.Execute(PerformanceShortcut.LastWeek);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2024, 3, 18), vm.Applied.Report.Query.Current.ClosedFromNewYork);
        vm.ShortcutCommand.Execute(PerformanceShortcut.Today);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2024, 3, 30), vm.Applied.Report.Query.Current.ClosedFromNewYork);
        Assert.Equal(new DateOnly(2024, 3, 29), vm.Applied.Report.Query.Previous!.ClosedThroughNewYork);
        Assert.False(vm.HasUnappliedChanges);
        Assert.Equal(5, fixture.Calls.Count);
    }

    [Fact]
    public async Task CustomDatesValidateCancelAndMoveAcrossYearWithoutLosingFilterEdits()
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        await vm.ActivateAsync();
        var original = vm.RangeLabel;
        Assert.StartsWith("1 – 12 ", original);
        vm.Currency = "";
        Assert.Equal(original, vm.RangeLabel);
        vm.Currency = "USD";
        vm.ToggleRangeCommand.Execute(null);
        vm.StartText = "2026-02-31";
        await vm.ApplyAsync();
        Assert.True(vm.IsDateRangeOpen);
        Assert.NotEmpty(vm.Validation);
        vm.StartText = "2026-12-29";
        await vm.ApplyAsync();
        Assert.True(vm.IsDateRangeOpen);
        Assert.NotEmpty(vm.Validation);
        vm.Account = vm.Accounts[1];
        vm.ToggleRangeCommand.Execute(null);
        Assert.Equal(original, vm.RangeLabel);
        Assert.Empty(vm.Validation);
        Assert.Equal(fixture.AccountId, vm.Account.Id);
        vm.EarlierCommand.Execute(null);
        Assert.Single(fixture.Calls);
        Assert.True(vm.ShowPendingFilters);
        vm.ToggleRangeCommand.Execute(null);
        Assert.Equal("2026-11-01", vm.StartText);
        Assert.Equal("2026-11-30", vm.EndText);
        vm.StartDate = new DateTime(2026, 12, 29);
        vm.EndDate = new DateTime(2027, 1, 2);
        await vm.ApplyAsync();
        Assert.False(vm.IsDateRangeOpen);
        Assert.False(vm.ShowPendingFilters);
        Assert.Equal(fixture.AccountId, vm.Applied!.Report.Query.Current.TradingAccountId);
        Assert.Equal(PerformancePreset.Custom, vm.Preset);
        Assert.Contains("2026", vm.RangeLabel);
        Assert.Contains("2027", vm.RangeLabel);
        Assert.False(vm.LaterCommand.CanExecute(null));
        fixture.Now = new(2027, 1, 7, 15, 0, 0, TimeSpan.Zero);
        await vm.RefreshAsync();
        Assert.True(vm.LaterCommand.CanExecute(null));
        vm.LaterCommand.Execute(null);
        await vm.LoadTask;
        Assert.Equal(new DateOnly(2027, 1, 3), vm.Applied.Report.Query.Current.ClosedFromNewYork);
        Assert.Equal(new DateOnly(2027, 1, 7), vm.Applied.Report.Query.Current.ClosedThroughNewYork);
        Assert.Equal(new DateOnly(2026, 12, 29), vm.Applied.Report.Query.Previous!.ClosedFromNewYork);
    }

    [Fact]
    public async Task ClearFiltersAppliesFreshNewYorkDefaultsAndResetsHiddenDatesInOneRead()
    {
        var fixture = new PerformanceFixture { Now = new(2026, 5, 31, 21, 59, 0, TimeSpan.Zero) };
        using var vm = fixture.Create();
        await vm.ActivateAsync();
        vm.Account = vm.Accounts[1];
        vm.Instrument = vm.Instruments[1];
        vm.Currency = "EUR";
        vm.Compare = false;
        vm.Preset = PerformancePreset.Week;
        vm.EarlierCommand.Execute(null);
        vm.Preset = PerformancePreset.Month;
        vm.EarlierCommand.Execute(null);
        await vm.ApplyAsync();
        vm.Preset = PerformancePreset.Custom;
        vm.StartText = "bad";
        vm.EndText = "";
        vm.Currency = "";
        Assert.NotEmpty(vm.Validation);

        fixture.Now = fixture.Now.AddMinutes(2);
        await vm.ClearFiltersCommand.ExecuteAsync(null);

        Assert.Equal(3, fixture.Calls.Count);
        var today = new DateOnly(2026, 6, 1);
        Assert.Equal(new PerformanceQuery("USD", PerformancePreset.MonthToDate, today), vm.Applied!.Report.Query);
        Assert.False(vm.HasUnappliedChanges);
        Assert.Empty(vm.Validation);
        Assert.Empty(vm.DraftDates);
        Assert.Equal("2026-06-01", vm.StartText);
        Assert.Equal("2026-06-01", vm.EndText);
        foreach (var preset in new[] { PerformancePreset.Week, PerformancePreset.Month })
        {
            vm.Preset = preset;
            Assert.Contains(PerformancePresentation.Range(new PerformanceQuery("USD", preset, today).Current), vm.DraftDates);
        }
    }

    [Fact]
    public async Task OnlyFirstReportAndManualRefreshPresentThePageIncludingReplacementReads()
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Read = async (q, token) =>
        {
            await gate.Task.WaitAsync(token);
            return fixture.Sample(q);
        };
        var initial = vm.ActivateAsync();
        Assert.Equal(PerformancePagePresentation.Loading, vm.PagePresentation);
        gate.SetResult();
        await initial;
        Assert.Equal(PerformancePagePresentation.Ready, vm.PagePresentation);
        var first = vm.Applied;
        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = vm.RefreshAsync();
        Assert.Equal(PerformancePagePresentation.Loading, vm.PagePresentation);
        Assert.DoesNotContain("Showing", vm.Status);
        vm.OnDataCommitted();
        await refresh;
        Assert.Equal(PerformancePagePresentation.Loading, vm.PagePresentation);
        gate.SetResult();
        await vm.LoadTask;
        Assert.NotSame(first, vm.Applied);
        Assert.Equal(PerformancePagePresentation.Ready, vm.PagePresentation);

        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = vm.ApplyAsync();
        Assert.Equal(PerformancePagePresentation.Idle, vm.PagePresentation);
        vm.CancelCommand.Execute(null);
        await pending;
        vm.OnDataCommitted();
        Assert.Equal(PerformancePagePresentation.Idle, vm.PagePresentation);
        gate.SetResult();
        await vm.LoadTask;
        vm.Deactivate();
        await vm.ActivateAsync();
        Assert.Equal(PerformancePagePresentation.Idle, vm.PagePresentation);
        var retained = vm.Applied;
        fixture.Read = (_, _) => throw new IOException("Synthetic failure");
        await vm.RefreshAsync();
        Assert.Same(retained, vm.Applied);
        Assert.Equal(PerformancePagePresentation.Idle, vm.PagePresentation);
        Assert.Contains("Showing the last successful report", vm.Error);
    }

    [Theory]
    [InlineData(PerformancePreset.MonthToDate)]
    [InlineData(PerformancePreset.WeekToDate)]
    [InlineData(PerformancePreset.Last30Days)]
    public async Task EditAfterSessionRolloverResetPreviewsTheDatesThatApplyWillRead(PerformancePreset preset)
    {
        var fixture = new PerformanceFixture { Now = new(2026, 5, 31, 21, 59, 0, TimeSpan.Zero) };
        using var vm = fixture.Create();
        vm.Preset = preset;
        await vm.ActivateAsync();
        var applied = vm.Applied!.Report.Query;
        fixture.Now = fixture.Now.AddMinutes(2);
        vm.Compare = false;
        vm.ResetDraftCommand.Execute(null);
        Assert.False(vm.HasUnappliedChanges);
        vm.Currency = "EUR";
        var preview = vm.DraftDates;
        await vm.RefreshAsync();
        Assert.Same(applied, fixture.Calls.Last());
        Assert.Equal(preview, vm.DraftDates);
        await vm.ApplyAsync();
        var submitted = fixture.Calls.Last();
        Assert.Equal(new DateOnly(2026, 6, 1), submitted.Anchor);
        Assert.Contains(PerformancePresentation.Range(submitted.Current), preview);
        Assert.Contains(PerformancePresentation.Range(submitted.Previous!), preview);
    }

    [Fact]
    public async Task DraftPreviewUsesClippedPreviousMonthAndResetRestoresAppliedFiltersWithoutReading()
    {
        var fixture = new PerformanceFixture { Now = new(2024, 3, 30, 15, 0, 0, TimeSpan.Zero) };
        using var vm = fixture.Create();
        await vm.ActivateAsync();
        vm.Account = vm.Accounts[1];
        vm.Instrument = vm.Instruments[1];
        vm.Currency = "HIST";
        var preview = vm.DraftDates;
        await vm.ApplyAsync();
        var report = vm.Applied!.Report;
        Assert.Contains(PerformancePresentation.Range(report.Query.Current), preview);
        Assert.Contains(PerformancePresentation.Range(report.Query.Previous!), preview);
        Assert.Equal(new DateOnly(2024, 2, 29), report.Query.Previous!.ClosedThroughNewYork);
        Assert.Contains("USD", vm.Currencies);
        Assert.Contains("HIST", vm.Currencies);
        vm.Preset = PerformancePreset.Custom;
        vm.Account = vm.Accounts[0];
        vm.Instrument = vm.Instruments[0];
        vm.StartText = "bad";
        vm.Currency = "GBP";
        vm.Compare = false;
        fixture.Now = fixture.Now.AddDays(1);
        Assert.True(vm.ResetDraftCommand.CanExecute(null));
        vm.ResetDraftCommand.Execute(null);
        Assert.Equal(2, fixture.Calls.Count);
        Assert.Equal("HIST", vm.Currency);
        Assert.Equal(fixture.AccountId, vm.Account.Id);
        Assert.Equal(fixture.InstrumentId, vm.Instrument.Id);
        Assert.True(vm.Compare);
        Assert.Equal(PerformancePreset.MonthToDate, vm.Preset);
        Assert.Empty(vm.Validation);
        Assert.Empty(vm.DraftDates);
        Assert.False(vm.HasUnappliedChanges);
        Assert.Same(report, vm.Applied.Report);
        await vm.ApplyAsync();
        Assert.Equal(new DateOnly(2024, 3, 31), vm.Applied.Report.Query.Anchor);
    }

    [Fact]
    public async Task FailedApplyKeepsComparisonAndResetReturnsToTheAppliedCustomDates()
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        vm.Preset = PerformancePreset.Custom;
        vm.StartText = "2026-03-01";
        vm.EndText = "2026-03-17";
        await vm.ActivateAsync();
        vm.StartText = "2026-03-09";
        vm.Compare = false;
        Assert.Contains("Comparison off", vm.DraftDates);
        fixture.Read = (_, _) => throw new IOException();
        await vm.ApplyAsync();
        Assert.True(vm.Applied!.Comparing);
        Assert.Equal("Period comparison", vm.Applied.TableTitle);
        vm.ResetDraftCommand.Execute(null);
        Assert.Equal("2026-03-01", vm.StartText);
        Assert.True(vm.Compare);
        Assert.False(vm.HasUnappliedChanges);
    }

    [Fact]
    public async Task EpisodeShortcutsSelectExactContributorsAndUseDistinctCloseIndices()
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        var at = new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
        TradeAnalyticsFact Close(int hours, decimal value) =>
            new(Guid.NewGuid(), TradeStatus.Closed, at.AddHours(hours), at.AddHours(hours), "USD", null, value, 0, value);
        var facts = new[] { Close(0, 10), Close(1, -3), Close(24, 3), Close(25, -5), Close(25, -7),
            Close(26, 12), Close(27, -2) };
        fixture.Read = (q, token) => Task.FromResult(PerformanceCalculator.Calculate(q, facts, token));
        PerformanceTradeContext? opened = null;
        vm.OpenTradesAsync = context => { opened = context; return Task.CompletedTask; };
        await vm.ActivateAsync();
        var view = vm.Applied!;
        Assert.Same(view.Episodes[0], view.Longest);
        Assert.Same(view.Episodes[2], view.Ongoing);
        Assert.Equal("1 trading day", view.LongestRecovery);
        vm.SelectEpisodeCommand.Execute(view.Deepest);
        Assert.Same(view.Episodes[1], vm.SelectedEpisode);
        Assert.Equal((3, 4), vm.SelectedEpisode!.CloseRange);
        Assert.Contains("0 trading days", vm.SelectedEpisode.Label);
        await vm.ViewTradesCommand.ExecuteAsync(vm.SelectedEpisode);
        Assert.True(facts[3..6].Select(f => f.TradeId).ToHashSet().SetEquals(opened!.Cohort.TradeIds));
        vm.SelectEpisodeCommand.Execute(view.Ongoing);
        Assert.Equal((5, 5), vm.SelectedEpisode!.CloseRange);
        vm.SelectEpisodeCommand.Execute(view.Longest);
        Assert.Equal((1, 2), vm.SelectedEpisode!.CloseRange);
    }

    [Fact]
    public async Task DraftValidationRefreshAndFailureKeepOneAppliedSnapshot()
    {
        var reader = new PerformanceFixture();
        using var vm = reader.Create();
        await vm.ActivateAsync();
        var original = Assert.IsType<PerformancePresentation>(vm.Applied);
        Assert.Equal(new DateOnly(2026, 12, 12), original.Report.Query.Current.ClosedThroughNewYork);
        Assert.False(vm.HasUnappliedChanges);
        vm.Preset = PerformancePreset.Custom;
        vm.StartText = "2026-02-31";
        await vm.ApplyAsync();
        Assert.Equal("2026-02-31", vm.StartText);
        Assert.NotEmpty(vm.Validation);
        Assert.Same(original, vm.Applied);
        vm.StartText = "2026-12-13";
        await vm.ApplyAsync();
        Assert.Single(reader.Calls);
        Assert.NotEmpty(vm.Validation);
        vm.StartText = "2026-12-01";
        vm.Account = vm.Accounts[1];
        vm.Instrument = vm.Instruments[1];
        vm.Currency = "EUR";
        vm.Compare = false;
        await vm.RefreshAsync();
        Assert.Same(original.Report.Query, reader.Calls.Last());
        Assert.True(vm.HasUnappliedChanges);
        var refreshed = vm.Applied;
        reader.Read = (_, _) => throw new IOException("Synthetic failure");
        await vm.ApplyAsync();
        Assert.Same(refreshed, vm.Applied);
        Assert.Contains("last successful", vm.Error);
        reader.Read = null;
        await vm.ApplyAsync();
        Assert.Equal("EUR", vm.Applied!.Report.Query.Currency);
        Assert.Equal(reader.AccountId, vm.Applied.Report.Query.Current.TradingAccountId);
        Assert.Equal(reader.InstrumentId, vm.Applied.Report.Query.Current.InstrumentId);
        Assert.False(vm.Applied.Comparing);
        Assert.False(vm.HasUnappliedChanges);
        Assert.Empty(vm.Error);
    }

    [Fact]
    public async Task CommitDuringApplyReloadsSubmittedPeriodAndPreservesLaterDraft()
    {
        var reader = new PerformanceFixture();
        using var vm = reader.Create();
        await vm.ActivateAsync();
        vm.Preset = PerformancePreset.Custom;
        vm.StartText = "2026-10-01";
        vm.EndText = "2026-10-31";
        var started = new TaskCompletionSource<PerformanceQuery>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Read = async (query, _) =>
        {
            started.SetResult(query);
            await release.Task;
            return reader.Sample(query);
        };
        var applying = vm.ApplyAsync();
        try
        {
            var submitted = await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.EndText = "2026-10-15";
            reader.Read = null;
            vm.OnDataCommitted();
            await vm.LoadTask;
            Assert.Same(submitted, reader.Calls.Last());
            Assert.Same(submitted, vm.Applied!.Report.Query);
            Assert.Equal("2026-10-15", vm.EndText);
            Assert.True(vm.HasUnappliedChanges);
        }
        finally
        {
            release.TrySetResult();
            await applying;
        }
    }

    [Fact]
    public async Task ChangedOrDeletedEpisodeCannotBeReplacedByAnotherSelection()
    {
        var reader = new PerformanceFixture();
        using var vm = reader.Create();
        await vm.ActivateAsync();
        var original = vm.SelectedEpisode!;
        var changed = new PerformanceFixture();
        reader.Read = (q, _) => Task.FromResult(changed.Sample(q));
        vm.OnDataCommitted();
        await vm.LoadTask;
        Assert.Single(vm.Applied!.Episodes);
        Assert.Null(vm.SelectedEpisode);
        Assert.False(vm.ViewTradesCommand.CanExecute(original));
        Assert.Contains("episode changed", vm.Status);

        await vm.RefreshAsync();
        Assert.Null(vm.SelectedEpisode);
        Assert.False(vm.ViewTradesCommand.CanExecute(Assert.Single(vm.Applied.Episodes)));

        vm.SelectedEpisode = vm.Applied.Episodes[0];
        Assert.True(vm.ViewTradesCommand.CanExecute(vm.SelectedEpisode));
        await vm.RefreshAsync();
        Assert.Same(Assert.Single(vm.Applied.Episodes), vm.SelectedEpisode);
    }

    [Fact]
    public async Task EarlierEpisodeRenumbersSelectionButChangedBoundariesClearIt()
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        var at = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
        TradeAnalyticsFact Close(int minutes, decimal amount) =>
            new(Guid.NewGuid(), TradeStatus.Closed, at.AddMinutes(minutes), at.AddMinutes(minutes), "USD", null, amount, 0, amount);
        var peak = Close(0, 10);
        var loss = Close(1, -3);
        var trough = Close(2, -2);
        var recovery = Close(3, 5);
        List<TradeAnalyticsFact> facts = [peak, loss, trough, recovery];
        fixture.Read = (q, token) => Task.FromResult(PerformanceCalculator.Calculate(q, facts, token));
        await vm.ActivateAsync();
        var initial = vm.SelectedEpisode!;
        facts.AddRange([Close(-2, -5), Close(-1, 7)]);
        vm.OnDataCommitted();
        await vm.LoadTask;
        var second = vm.Applied!.Episodes[1];
        Assert.Same(second, vm.SelectedEpisode);
        Assert.NotEqual(initial.Label, second.Label);
        Assert.True(initial.SameSelection(second));

        foreach (var fact in new[] { peak, trough, recovery })
        {
            var original = vm.SelectedEpisode!;
            var index = facts.IndexOf(fact);
            facts[index] = fact with { ClosedAtUtc = fact.ClosedAtUtc!.Value.AddTicks(1) };
            await vm.RefreshAsync();
            Assert.Null(vm.SelectedEpisode);
            Assert.False(vm.ViewTradesCommand.CanExecute(original));
            vm.SelectedEpisode = vm.Applied!.Episodes[1];
        }
        facts[3] = recovery with { NetPnL = 4, GrossPnL = 4 };
        await vm.RefreshAsync();
        Assert.Null(vm.SelectedEpisode);
        Assert.Contains("Ongoing", vm.Applied!.Episodes[1].Label);
    }

    [Fact]
    public async Task CancelAfterCommitKeepsAppliedDatesAndRetryIgnoresDraft()
    {
        var fixture = new PerformanceFixture();
        using var vm = fixture.Create();
        await vm.ActivateAsync();
        var original = vm.Applied!;
        vm.Preset = PerformancePreset.Last30Days;
        vm.Currency = "EUR";
        fixture.Read = async (q, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return fixture.Sample(q);
        };
        vm.OnDataCommitted();
        Assert.False(vm.NeedsRetry);
        vm.CancelCommand.Execute(null);
        await vm.LoadTask;
        Assert.True(vm.NeedsRetry);
        Assert.Contains("out of date", vm.StaleNotice);
        Assert.False(vm.ViewTradesCommand.CanExecute(original.Current));
        Assert.Same(original, vm.Applied);
        fixture.Read = null;
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.NeedsRetry);
        Assert.Empty(vm.StaleNotice);
        Assert.Same(original.Report.Query, fixture.Calls.Last());
        Assert.True(vm.ViewTradesCommand.CanExecute(vm.Applied!.Current));
        Assert.Equal("EUR", vm.Currency);
        Assert.True(vm.HasUnappliedChanges);
    }

    [Fact]
    public async Task EmptyPreviousPartialDayAndStaleFailureStayExplicit()
    {
        var reader = new PerformanceFixture();
        using var vm = reader.Create();
        reader.Read = (q, _) => Task.FromResult(PerformanceCalculator.Calculate(q, []));
        await vm.ActivateAsync();
        Assert.Contains("No matching", vm.Applied!.EmptyMessage);
        Assert.Contains("No previous", vm.Applied!.ComparisonNote);
        Assert.False(vm.ViewTradesCommand.CanExecute(vm.Applied.Current));
        reader.Read = (q, _) =>
        {
            var t = q.Current.ClosedFromUtc!.Value.AddHours(1);
            return Task.FromResult(PerformanceCalculator.Calculate(q, [
                new(Guid.NewGuid(), TradeStatus.Closed, t, t, q.Currency, null, 90, 2, 88),
                new(Guid.NewGuid(), TradeStatus.Closed, t, t, q.Currency, null, null, null, null)]));
        };
        await vm.RefreshAsync();
        var partial = vm.Applied;
        Assert.Contains("1/2 evaluable", partial.Coverage);
        Assert.Contains("1 incomplete", partial.ConsistencyNote);
        Assert.Empty(partial.Drawdown.Current);
        Assert.Empty(partial.Curve.Current);
        Assert.True(vm.ViewTradesCommand.CanExecute(partial.Current));
        vm.OpenBreakdownAsync = _ => Task.CompletedTask;
        Assert.True(vm.OpenSetupBreakdownCommand.CanExecute(partial.Current));
        reader.Read = (_, _) => throw new IOException("Synthetic failure");
        vm.OnDataCommitted();
        await vm.LoadTask;
        Assert.Same(partial, vm.Applied);
        Assert.NotEmpty(vm.Error);
        Assert.True(vm.NeedsRetry);
        Assert.Contains("Opening Trades and Breakdown is disabled", vm.StaleNotice);
        Assert.False(vm.OpenSetupBreakdownCommand.CanExecute(partial.Current));
        Assert.False(vm.ViewTradesCommand.CanExecute(partial.Current));
    }

    [Theory]
    [InlineData("replace")]
    [InlineData("cancel")]
    [InlineData("leave")]
    [InlineData("dispose")]
    public async Task ObsoleteReadCannotPublishOrClearNewOwner(string action)
    {
        var reader = new PerformanceFixture();
        using var vm = reader.Create();
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Read = async (q, token) =>
        {
            started.SetResult(token);
            await release.Task;
            return reader.Sample(q);
        };
        var first = vm.ActivateAsync();
        var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        reader.Read = null;
        if (action == "replace") { vm.Currency = "EUR"; await vm.ApplyAsync(); }
        if (action == "cancel") vm.CancelCommand.Execute(null);
        if (action == "leave") vm.Deactivate();
        if (action == "dispose") vm.Dispose();
        Assert.True(token.IsCancellationRequested);
        release.SetResult();
        await first;
        Assert.False(vm.IsLoading);
        Assert.Equal(action == "replace" ? PerformancePagePresentation.Ready : PerformancePagePresentation.Idle,
            vm.PagePresentation);
        if (action == "replace") Assert.Equal("EUR", vm.Applied!.Report.Query.Currency);
        else Assert.Null(vm.Applied);
        if (action == "leave") { await vm.ActivateAsync(); Assert.NotNull(vm.Applied); }
    }

    [Fact]
    public async Task ExactTargetsAndCoverageRefreshIndependentlyOfDraft()
    {
        var reader = new PerformanceFixture();
        using var vm = reader.Create();
        PerformanceTradeContext? opened = null;
        vm.OpenTradesAsync = context => { opened = context; return Task.CompletedTask; };
        await vm.ActivateAsync();
        var view = vm.Applied!;
        Assert.Contains("Mixed", view.Coverage);
        Assert.Equal(4, view.Cards.Count);
        Assert.Equal(7, view.Rows.Count);
        Assert.Equal(2, view.Curve.Current.Count);
        Assert.Single(view.Curve.Previous);
        Assert.Equal(3, view.Drawdown.Current.Count);
        Assert.Equal(2, view.Drawdown.Current[1].Target.Cohort.TradeIds.Count);
        Assert.Equal(3, vm.SelectedEpisode!.Cohort.TradeIds.Count);
        Assert.All(view.Rows, r => Assert.Equal(ChangeDirection.Neutral, r.Direction));
        vm.Currency = "CAD";
        foreach (var target in new[] { view.Current, view.Previous!, view.Curve.Current[1].Target,
            view.Drawdown.Current[1].Target, vm.SelectedEpisode! })
        {
            await vm.ViewTradesCommand.ExecuteAsync(target);
            Assert.Same(target.Cohort, opened!.Cohort);
            Assert.Contains("USD", opened.AppliedContext);
        }
        vm.OnDataCommitted();
        await vm.LoadTask;
        Assert.False(vm.ViewTradesCommand.CanExecute(view.Current));
        Assert.Equal("CAD", vm.Currency);
        Assert.Equal("USD", vm.Applied!.Report.Query.Currency);
        Assert.NotSame(view, vm.Applied);
        vm.Deactivate();
        vm.OnDataCommitted();
        Assert.Equal(2, reader.Calls.Count);
        await vm.ActivateAsync();
        Assert.Equal(3, reader.Calls.Count);
    }
}

internal sealed class PerformanceFixture : TimeProvider, IPerformanceReader, ITradingAccountReader, IInstrumentReader
{
    public readonly Guid AccountId = Guid.NewGuid(), InstrumentId = Guid.NewGuid();
    private readonly Guid[] _ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
    public Func<PerformanceQuery, CancellationToken, Task<PerformanceReport>>? Read;
    public List<PerformanceQuery> Calls { get; } = [];
    public PerformanceViewModel Create() => new(this, this, this, this);
    public DateTimeOffset Now { get; set; } = new(2026, 12, 12, 1, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;

    public PerformanceReport Sample(PerformanceQuery q, bool comparable = false)
    {
        var start = q.Current.ClosedFromUtc!.Value.AddHours(9);
        TradeAnalyticsFact Close(int id, DateTimeOffset utc, decimal amount, decimal? cost = 0) =>
            new(_ids[id], TradeStatus.Closed, utc.AddHours(-1), utc, q.Currency, null, amount, cost, amount - cost);
        return PerformanceCalculator.Calculate(q, [
            Close(0, start, 100) with { InitialRisk = 50 }, Close(1, start.AddDays(1), -105000.75m, comparable ? 0 : null),
            Close(2, start.AddDays(1), -50), Close(3, start.AddDays(1).AddMinutes(1), 105051.35m),
            Close(4, q.Previous?.ClosedFromUtc?.AddHours(9) ?? start.AddMonths(-2), 1)]);
    }

    public Task<PerformanceReport> GetAsync(PerformanceQuery q, CancellationToken token)
    {
        Calls.Add(q);
        return Read?.Invoke(q, token) ?? Task.FromResult(Sample(q));
    }

    Task<IReadOnlyList<AccountListItem>> ITradingAccountReader.GetAllAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<AccountListItem>>([new(AccountId, "Long historical trading account in dollars",
            TradingAccountType.Personal, null, null, "USD", 0m, false)]);
    Task<IReadOnlyList<InstrumentListItem>> IInstrumentReader.GetAllAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<InstrumentListItem>>([new(InstrumentId, "TEST", "Synthetic", AssetClass.Futures,
            "CME", "USD", .25m, .5m, 2m, false)]);
    public Task<TradingAccountDetails?> GetByIdAsync(Guid id, CancellationToken token) => throw new NotSupportedException();
    Task<InstrumentDetails?> IInstrumentReader.GetByIdAsync(Guid id, CancellationToken token) => throw new NotSupportedException();
}
