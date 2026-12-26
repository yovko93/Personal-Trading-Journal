using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.PeriodReviews;
using PersonalTradingJournal.Desktop.Tests.TradingPlans;
using PersonalTradingJournal.Desktop.ViewModels.TradingPlans;

namespace PersonalTradingJournal.Desktop.Tests.Navigation;

public sealed partial class MainWindowViewModelTests
{
    [Theory]
    [InlineData(ReviewPeriodKind.Week, false)]
    [InlineData(ReviewPeriodKind.Month, true)]
    public async Task ReadyRevisionVisitRetainsUnsavedFocusAndReturnsToTheSamePeriod(ReviewPeriodKind kind, bool sidebar)
    {
        await using var plan = await TradingPlanWorkspaceTests.Fixture.CreateAsync(seed: true);
        var revision = ReviewPlanRevision.From(await TradingPlanHistoryTests.Ready(plan));
        var goals = new PeriodOverviewTests.Goals();
        var week = new PeriodFixture(goals: goals);
        var month = new PeriodFixture(ReviewPeriodKind.Month, goals: goals);
        var source = kind == ReviewPeriodKind.Week ? week : month;
        using var shell = CreateFixture(tradingPlan: plan.Vm, periods: new(week.Vm, month.Vm)).Main;
        shell.NavigateCommand.Execute(kind == ReviewPeriodKind.Week ? NavigationDestination.WeeklyReview : NavigationDestination.MonthlyReview);
        await source.Vm.LoadTask;
        source.Vm.DetailsOpen = true;
        source.Vm.Topic = 2;
        source.Vm.GoalText = "Check planned entries";
        var query = source.Vm.Query!;
        var evidence = source.Vm.Current;
        int writes = plan.Store.Writes;

        await source.Vm.OpenPreparationCommand.ExecuteAsync(revision);
        Assert.Equal(NavigationDestination.TradingPlan, shell.CurrentDestination);
        Assert.True(plan.Vm.IsReviewSource);
        Assert.True(plan.Vm.CanReturnToReview);
        var previousReturn = plan.Vm.ReturnToReview!;
        if (sidebar)
        {
            shell.NavigateCommand.Execute(NavigationDestination.WeeklyReview);
            await shell.PlanNavigationTask;
        }
        else plan.Vm.ReturnToReviewCommand.Execute(null);

        Assert.Same(source.Vm, shell.CurrentContentViewModel);
        Assert.Equal(query, source.Vm.Query);
        Assert.Same(evidence, source.Vm.Current);
        Assert.True(source.Vm.DetailsOpen);
        Assert.Equal(2, source.Vm.Topic);
        Assert.True(source.Vm.GoalDirty);
        Assert.Equal("Check planned entries", source.Vm.GoalText);
        Assert.False(plan.Vm.IsReviewSource);
        Assert.False(plan.Vm.CanReturnToReview);
        Assert.Null(source.Dialogs.ConfirmationRequest);
        Assert.Empty(goals.Values);
        Assert.Equal(writes, plan.Store.Writes);

        // A missing revision returns automatically and never consumes the focus.
        plan.Store.ReadyRead = (_, _) => Task.FromResult<Domain.TradingPlans.TradingPlanReadyRevision?>(null);
        await source.Vm.OpenPreparationCommand.ExecuteAsync(revision);
        Assert.Same(source.Vm, shell.CurrentContentViewModel);
        Assert.False(plan.Vm.CanReturnToReview);
        Assert.Null(source.Dialogs.ConfirmationRequest);
        Assert.True(source.Vm.SaveGoalCommand.CanExecute(null));
        await source.Vm.SaveGoalCommand.ExecuteAsync(null);
        Assert.Equal("Check planned entries", goals.Values[query].Text);
        shell.NavigateCommand.Execute(NavigationDestination.TradingPlan);
        previousReturn();
        Assert.Equal(NavigationDestination.TradingPlan, shell.CurrentDestination);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeavingThePlanPermanentlyGuardsTheRetainedFocusEvenOnWindowClose(bool close)
    {
        await using var plan = await TradingPlanWorkspaceTests.Fixture.CreateAsync(seed: true);
        var revision = ReviewPlanRevision.From(await TradingPlanHistoryTests.Ready(plan));
        var goals = new PeriodOverviewTests.Goals();
        var week = new PeriodFixture(goals: goals);
        goals.Values[week.Vm.Query!] = new("Saved focus", 1);
        var month = new PeriodFixture(ReviewPeriodKind.Month);
        using var shell = CreateFixture(tradingPlan: plan.Vm, periods: new(week.Vm, month.Vm)).Main;
        shell.NavigateCommand.Execute(NavigationDestination.WeeklyReview);
        await week.Vm.LoadTask;
        week.Vm.GoalText = "Unsaved change";
        await week.Vm.OpenPreparationCommand.ExecuteAsync(revision);
        Assert.Null(week.Dialogs.ConfirmationRequest);

        async Task<bool> LeaveAsync()
        {
            if (close) return shell.TryCloseWindow();
            shell.NavigateCommand.Execute(NavigationDestination.Dashboard);
            await shell.PlanNavigationTask;
            return shell.CurrentDestination == NavigationDestination.Dashboard;
        }

        Assert.False(await LeaveAsync());
        Assert.Equal("Discard unsaved focus?", week.Dialogs.ConfirmationRequest?.Title);
        Assert.True(plan.Vm.IsReviewSource);
        Assert.True(plan.Vm.CanReturnToReview);
        Assert.Equal("Unsaved change", week.Vm.GoalText);
        week.Dialogs.ConfirmationResult = true;
        Assert.True(await LeaveAsync());
        Assert.False(plan.Vm.CanReturnToReview);
        Assert.False(week.Vm.GoalDirty);
        Assert.Equal("Saved focus", goals.Values[week.Vm.Query!].Text);
        if (!close)
        {
            shell.NavigateCommand.Execute(NavigationDestination.WeeklyReview);
            await week.Vm.LoadTask;
            Assert.Equal("Saved focus", week.Vm.GoalText);
        }
    }

    [Fact]
    public async Task CancellingEitherGuardKeepsThePlanEditorAndReviewFocus()
    {
        await using var plan = await TradingPlanWorkspaceTests.Fixture.CreateAsync(seed: true);
        var revision = ReviewPlanRevision.From(await TradingPlanHistoryTests.Ready(plan));
        var week = new PeriodFixture(goals: new PeriodOverviewTests.Goals());
        var month = new PeriodFixture(ReviewPeriodKind.Month);
        using var shell = CreateFixture(tradingPlan: plan.Vm, periods: new(week.Vm, month.Vm)).Main;
        shell.NavigateCommand.Execute(NavigationDestination.WeeklyReview);
        await week.Vm.LoadTask;
        week.Vm.GoalText = "In progress";
        await week.Vm.OpenPreparationCommand.ExecuteAsync(revision);
        Assert.Equal(NavigationDestination.TradingPlan, shell.CurrentDestination);
        plan.Vm.ShowBriefCommand.Execute(null);
        await plan.Vm.StartDraftAsync();
        var editor = plan.Vm.Editor!;
        editor.MaximumTrades.Text = "malformed draft";
        plan.Interaction.Choice = PlanLeaveChoice.Cancel;
        shell.NavigateCommand.Execute(NavigationDestination.Dashboard);
        await shell.PlanNavigationTask;
        Assert.Null(week.Dialogs.ConfirmationRequest);
        plan.Interaction.Choice = PlanLeaveChoice.Discard;
        shell.NavigateCommand.Execute(NavigationDestination.Dashboard);
        await shell.PlanNavigationTask;
        Assert.NotNull(week.Dialogs.ConfirmationRequest);
        Assert.Equal(NavigationDestination.TradingPlan, shell.CurrentDestination);
        Assert.False(plan.Vm.HasLeaveConsent);
        plan.Vm.ReturnToReviewCommand.Execute(null);
        Assert.Same(week.Vm, shell.CurrentContentViewModel);
        Assert.Equal("In progress", week.Vm.GoalText);
        Assert.Same(editor, plan.Vm.Editor);
        Assert.Equal("malformed draft", editor.MaximumTrades.Text);
    }
}
