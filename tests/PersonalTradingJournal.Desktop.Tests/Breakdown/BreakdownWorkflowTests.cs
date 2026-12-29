using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Breakdown;
using PersonalTradingJournal.Desktop.ViewModels.Breakdown;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Breakdown;

public sealed class BreakdownWorkflowTests
{
    [Theory]
    [InlineData("missing")]
    [InlineData("stale")]
    [InlineData("retry")]
    public async Task ResetAfterRejectedApplyRestoresReportFeedbackWithoutReading(string state)
    {
        using var f = new BreakdownFixture();
        var beta = Setup("Beta");
        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, [beta]);
        await f.Vm.ActivateSetupAsync(Guid.NewGuid(), "Alpha");
        Assert.Contains("Alpha", f.Vm.StatusMessage);
        if (state == "stale") f.Vm.OnReferenceCatalogChanged();
        if (state == "retry")
        {
            f.Reader.MakeResult = _ => throw new IOException();
            f.Vm.Currency = "JPY";
            await f.Vm.ApplyAsync();
            Assert.Contains("JPY", f.Vm.RetryScope);
        }
        var prior = (f.Vm.StatusMessage, f.Vm.ErrorMessage, f.Vm.RetryScope);
        int reads = f.Reader.Calls.Count;
        f.Vm.Currency = "";
        await f.Vm.ApplyAsync();
        Assert.NotNull(f.Vm.CurrencyValidation);
        Assert.Contains("Correct the filters", f.Vm.ErrorMessage);

        f.Vm.ResetDraftCommand.Execute(null);
        Assert.Equal("EUR", f.Vm.Currency);
        Assert.False(f.Vm.HasUnappliedChanges);
        Assert.Null(f.Vm.CurrencyValidation);
        Assert.Equal(prior, (f.Vm.StatusMessage, f.Vm.ErrorMessage, f.Vm.RetryScope));
        Assert.Equal(reads, f.Reader.Calls.Count);
        if (state == "retry")
        {
            f.Reader.MakeResult = q => BreakdownFixture.Snapshot(q);
            await f.Vm.RetryAsync();
            Assert.Equal("JPY", f.Reader.Calls.Last().Query.Currency);
            Assert.Equal("EUR", f.Vm.Currency);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshKeepsRequestedSetupUntilItsExactTradesReturn(bool initiallyPresent)
    {
        using var f = new BreakdownFixture();
        var alpha = Setup("Alpha");
        var beta = Setup("Beta");
        var id = alpha.Facts.TradingSetupId!.Value;
        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, initiallyPresent ? [alpha, beta] : [beta]);
        await f.Vm.ActivateSetupAsync(id, "Alpha");
        if (initiallyPresent) Assert.Equal(BreakdownGroupKey.ForSetup(id), f.Vm.SelectedGroupKey);

        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, [beta]);
        await f.Vm.RefreshAsync();
        Assert.Null(f.Vm.DisplayedDetails);
        Assert.True(f.Vm.ShowTable);
        Assert.False(f.Vm.ShowDetails);
        Assert.Contains("Alpha", f.Vm.StatusMessage);

        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, [alpha, beta]);
        await f.Vm.RefreshAppliedAsync();
        Assert.Equal(BreakdownGroupKey.ForSetup(id), f.Vm.SelectedGroupKey);
        Assert.Empty(f.Vm.StatusMessage);
        Guid? opened = null;
        f.Vm.OpenTradesAsync = context =>
        {
            opened = Assert.Single(context.Cohort.TradeIds);
            return Task.CompletedTask;
        };
        await f.Vm.ViewTradesCommand.ExecuteAsync(f.Vm.DisplayedDetails!.Group);
        Assert.Equal(alpha.Facts.TradeId, opened);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectingAnotherGroupOrApplyingReleasesMissingSetup(bool select)
    {
        using var f = new BreakdownFixture();
        var beta = Setup("Beta");
        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, [beta]);
        await f.Vm.ActivateSetupAsync(Guid.NewGuid(), "Alpha");
        Assert.Null(f.Vm.DisplayedDetails);
        if (select) f.Vm.SelectedGroup = Assert.Single(f.Vm.GroupRows);
        else await f.Vm.ApplyAsync();
        Assert.True(f.Vm.ShowDetails);
        Assert.Empty(f.Vm.StatusMessage);
        await f.Vm.RefreshAsync();
        Assert.Equal("Beta", f.Vm.DisplayedDetails!.Group.Label);
    }

    [Fact]
    public async Task SelectionAfterFailedRefreshReplacesSetupInRetry()
    {
        using var f = new BreakdownFixture();
        var alpha = Setup("Alpha");
        var beta = Setup("Beta");
        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, [beta]);
        await f.Vm.ActivateSetupAsync(alpha.Facts.TradingSetupId!.Value, "Alpha");
        f.Reader.MakeResult = _ => throw new IOException();
        await f.Vm.RefreshAsync();
        Assert.Contains("Alpha", f.Vm.RetryScope);

        string scope = f.Vm.RetryScope;
        f.Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(f.Vm.RetryScope)) scope = f.Vm.RetryScope;
        };
        var chosen = Assert.Single(f.Vm.GroupRows);
        f.Vm.SelectedGroup = chosen;
        Assert.DoesNotContain("Alpha", scope);
        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, [alpha, beta]);
        await f.Vm.RetryAsync();
        Assert.Equal(chosen.Key, f.Vm.SelectedGroupKey);
    }

    private static BreakdownTradeFact Setup(string name) =>
        new(FactData(name, "EUR", 1m, 1m), BreakdownFixture.AccountId, BreakdownFixture.InstrumentId, TradeDirection.Long)
        { SetupName = name, SetupIsActive = true };

    [Fact]
    public async Task FirstRetryKeepsLaterDraftVisibleDuringAndAfterAnotherFailure()
    {
        using var f = new BreakdownFixture();
        f.Reader.MakeResult = _ => throw new IOException();
        await f.Vm.ActivateAsync();
        Assert.False(f.Vm.HasUnappliedChanges);
        f.Vm.Currency = "JPY";
        Assert.True(f.Vm.HasUnappliedChanges);
        f.Reader.Drain();
        f.Reader.Hold = true;
        var retry = f.Vm.RetryAsync();
        var request = await f.Reader.Next();
        bool duringRetry = f.Vm.HasUnappliedChanges;
        request.Completion.SetException(new IOException());
        await retry;
        Assert.True(duringRetry);
        Assert.True(f.Vm.HasUnappliedChanges);
        Assert.Contains("EUR", f.Vm.RetryScope);
        Assert.Equal("JPY", f.Vm.Currency);

        f.Reader.Hold = false;
        f.Reader.MakeResult = q => BreakdownFixture.Snapshot(q);
        await f.Vm.ApplyAsync();
        Assert.Equal(new[] { "EUR", "EUR", "JPY" }, f.Reader.Calls.Select(call => call.Query.Currency));
        Assert.False(f.Vm.HasUnappliedChanges);
    }

    [Fact]
    public async Task CurrentYearRollsAtTradingDayStartOnlyWhenApplied()
    {
        var clock = new Clock();
        using var f = new BreakdownFixture(clock);
        await f.Vm.ActivateAsync();
        f.Vm.Period = DashboardPeriod.Year;
        await f.Vm.ApplyAsync();
        var prior = f.Vm.Result!.Query;
        Assert.Equal(new DateOnly(2026, 1, 1), prior.TradeFilter.ClosedFromNewYork);
        f.Vm.Deactivate();
        clock.Now = clock.Now.AddSeconds(1);
        await f.Vm.ActivateAsync();
        Assert.Contains("2027", f.Vm.DraftPeriodRange);
        Assert.True(f.Vm.HasUnappliedChanges);
        await f.Vm.RefreshAsync();
        Assert.Equal(prior, f.Vm.Result.Query);
        f.Vm.ResetDraftCommand.Execute(null);
        Assert.False(f.Vm.HasUnappliedChanges);
        Assert.Equal(DashboardPeriod.Custom, f.Vm.Period);
        f.Vm.Period = DashboardPeriod.Year;
        clock.Now = clock.Now.AddYears(1);
        await f.Vm.ApplyAsync();
        Assert.Equal(new DateOnly(2028, 12, 31), f.Vm.Result.Query.TradeFilter.ClosedThroughNewYork);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedAprilWithMayDraftAndMarchReportHasExplicitTargets(bool retry)
    {
        using var f = new BreakdownFixture();
        f.Vm.Period = DashboardPeriod.Month;
        await f.Vm.ActivateAsync();
        var march = f.Vm.Result!.Query;
        f.Vm.NextPeriodCommand.Execute(null);
        f.Reader.MakeResult = _ => throw new IOException();
        await f.Vm.ApplyAsync();
        Assert.True(f.Vm.CanRetry);
        Assert.Contains("Apr", f.Vm.RetryScope);
        f.Vm.NextPeriodCommand.Execute(null);
        Assert.Contains("May", f.Vm.DraftChanges);
        Assert.Equal(march, f.Vm.Result.Query);
        f.Reader.MakeResult = query => BreakdownFixture.Snapshot(query);
        await (retry ? f.Vm.RetryAsync() : f.Vm.RefreshAsync());
        Assert.Equal(retry ? 4 : 3, f.Vm.Result.Query.TradeFilter.ClosedFromNewYork!.Value.Month);
        Assert.False(f.Vm.CanRetry);
        Assert.Contains("May", f.Vm.DraftPeriodRange);
        f.Vm.Currency = "";
        f.Vm.ResetDraftCommand.Execute(null);
        Assert.Null(f.Vm.CurrencyValidation);
        Assert.False(f.Vm.HasUnappliedChanges);
        Assert.Equal(3, f.Reader.Calls.Count);
    }

    [Fact]
    public async Task FirstLoadAndCancellationDoNotPromiseAnEarlierReport()
    {
        using var f = new BreakdownFixture();
        f.Reader.Hold = true;
        var loading = f.Vm.ActivateAsync();
        var request = await f.Reader.Next();
        Assert.False(f.Vm.HasUnappliedChanges);
        Assert.DoesNotContain("Last successful", f.Vm.StatusMessage);
        f.Vm.CancelCommand.Execute(null);
        request.Completion.SetCanceled();
        await loading;
        Assert.True(f.Vm.CanRetry);
        Assert.False(f.Vm.RefreshCommand.CanExecute(null));
        Assert.DoesNotContain("retained", f.Vm.StatusMessage);
    }

    [Fact]
    public async Task CatalogRefreshKeepsDraftAndResolvesRenamedAndInactiveAccountsById()
    {
        using var f = new BreakdownFixture();
        var other = Guid.NewGuid();
        f.Accounts.Rows = [BreakdownFixture.Account(other), BreakdownFixture.Account(BreakdownFixture.AccountId)];
        await f.Vm.ActivateAsync();
        f.Vm.SelectedAccount = f.Vm.Accounts.Single(o => o.Id == other);
        Assert.Contains(other.ToString(), f.Vm.SelectedAccount.Name);
        await f.Vm.ApplyAsync();
        f.Vm.Currency = "";
        f.Vm.Deactivate();
        f.Accounts.Rows = [BreakdownFixture.Account(other) with { Name = "Renamed" }];
        f.Vm.OnReferenceCatalogChanged();
        Assert.True(f.Vm.IsStale);
        await f.Vm.ActivateAsync();
        Assert.Equal(other, f.Vm.SelectedAccount.Id);
        Assert.Equal("Renamed · inactive", f.Vm.SelectedAccount.Name);
        Assert.Contains("Renamed", f.Vm.CompactContext);
        Assert.NotNull(f.Vm.CurrencyValidation);
        Assert.Equal("", f.Vm.Currency);
    }

    [Fact]
    public async Task DuplicateLabelsAndUnclassifiedHaveDistinctActionsAndAccurateContributors()
    {
        using var f = new BreakdownFixture();
        f.Vm.Grouping = BreakdownGrouping.TradingSetup;
        f.Vm.Currency = "USD";
        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q, new[] { "ABC", "abc", "Unclassified", null }
            .Select(name => Fact(name, 1m, 1m)));
        await f.Vm.ActivateAsync();
        Assert.Equal(4, f.Vm.GroupRows.Select(r => r.AccessibleDescription).Distinct().Count());
        foreach (var row in f.Vm.GroupRows)
        {
            if (row.Key.ReferenceId is Guid id) Assert.Contains(id.ToString(), row.Label);
            else Assert.Equal("Unclassified", row.Label);
            f.Vm.OpenTradesAsync = context =>
            {
                Assert.Equal(row.Label, context.GroupLabel);
                Assert.Equal(row.Source.Metrics.TradeIds, context.Cohort.TradeIds);
                return Task.CompletedTask;
            };
            await f.Vm.ViewTradesCommand.ExecuteAsync(row);
        }
    }

    [Fact]
    public async Task AverageChartAndRiskSortAreLocalAndPreserveSelection()
    {
        using var f = new BreakdownFixture();
        f.Vm.Grouping = BreakdownGrouping.TradingSetup;
        f.Vm.Currency = "USD";
        f.Vm.Mode = BreakdownCalculationMode.Gross;
        f.Reader.MakeResult = q => BreakdownMetricCalculator.Calculate(q,
            [Fact("Z", 5, 5), Fact("A", 10, 5), Fact("C", 1, null), Fact("B", 0, 5)]);
        await f.Vm.ActivateAsync();
        f.Vm.SelectedGroup = f.Vm.GroupRows[0];
        f.Vm.ChartMetric = BreakdownChartMetric.Average;
        Assert.Equal(10, f.Vm.SelectedChartRow!.Value);
        f.Vm.ChartMetric = BreakdownChartMetric.AverageR;
        Assert.Equal(2, f.Vm.SelectedChartRow.Value);
        f.Vm.SortMetricCommand.Execute(null);
        Assert.Equal(new[] { "B", "Z", "A", "C" }, f.Vm.GroupRows.Select(r => r.Label));
        f.Vm.SortMetricCommand.Execute(null);
        Assert.Equal(new[] { "A", "Z", "B", "C" }, f.Vm.GroupRows.Select(r => r.Label));
        f.Vm.NaturalOrderCommand.Execute(null);
        Assert.Equal(new[] { "A", "B", "C", "Z" }, f.Vm.GroupRows.Select(r => r.Label));
        Assert.Equal("A", f.Vm.SelectedGroup!.Label);
        Assert.Single(f.Reader.Calls);
    }

    [Fact]
    public void FormattingPreservesTinyValuesAndRateBoundaries()
    {
        var stats = BreakdownMetricCalculator.Calculate(new("USD"), [Fact(null, -.01m, 1), Fact(null, 0, 1), Fact(null, 0, 1)]);
        var metrics = new BreakdownMetricPresentation(stats.Summary, "USD");
        Assert.Equal($"{(-.01m / 3):G2} USD", metrics.Average);
        Assert.StartsWith("-", metrics.AverageR);
        var tiny = BreakdownPresentationTests.Group(1, .00333m);
        var presentation = BreakdownPresentationTests.Snapshot([tiny]);
        var chart = new BreakdownChartPresentation(presentation.Rows, BreakdownChartMetric.Pnl, "USD", "Net");
        Assert.Equal($"+{.00333m:G2} USD", chart.Rows[0].ValueText);
        Assert.StartsWith("<", presentation.Rows[0].Metrics.WinRate);
        Assert.Equal($"{.00333m:G2}", presentation.Rows[0].Metrics.ProfitFactor);
        foreach (var boundary in new[] { .05m, 99.95m })
            Assert.Equal($"{boundary:N2}%", BreakdownPresentationTests.Snapshot([BreakdownPresentationTests.Group(2, boundary)]).Rows[0].Metrics.WinRate);
        Assert.StartsWith(">", BreakdownPresentationTests.Snapshot([BreakdownPresentationTests.Group(2, 99.99m)]).Rows[0].Metrics.WinRate);
    }

    [Fact]
    public void AverageRUsesOnlyVerifiedTradesAndRetainsCoverageOnOverflow()
    {
        var fallback = Fact(null, 4, 1);
        fallback = fallback with { Facts = fallback.Facts with { NetPnL = null, TotalCosts = null } };
        var report = BreakdownMetricCalculator.Calculate(new("USD"), [fallback, Fact(null, 0, 2), Fact(null, 100, null), Fact(null, 4, 2)]);
        Assert.Equal(1m, report.Summary.AverageR);
        Assert.Equal(2, report.Summary.AverageRTradeCount);
        var outside = BreakdownMetricCalculator.Calculate(new("USD"), [Fact(null, decimal.MaxValue, .01m)]);
        Assert.Null(outside.Summary.AverageR);
        Assert.Equal(1, outside.Summary.AverageRTradeCount);
    }

    private static BreakdownTradeFact Fact(string? setup, decimal amount, decimal? risk) =>
        new(FactData(setup, "USD", amount, risk), BreakdownFixture.AccountId, BreakdownFixture.InstrumentId, TradeDirection.Long)
        { SetupName = setup };

    private static TradeAnalyticsFact FactData(string? setup, string currency, decimal amount, decimal? risk) =>
        new(Guid.NewGuid(), TradeStatus.Closed, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            currency, setup is null ? null : Guid.NewGuid(), amount, 0m, amount) { InitialRisk = risk };

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 31, 22, 59, 59, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
