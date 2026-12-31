using PersonalTradingJournal.Application.PeriodReviews;

namespace PersonalTradingJournal.Desktop.Tests.PeriodReviews;

public sealed class HistoricalGoalTests
{
    [Theory]
    [InlineData(ReviewPeriodKind.Week)]
    [InlineData(ReviewPeriodKind.Month)]
    public async Task HistoricalFocusIsReadOnlyAndClearingRequiresConfirmation(ReviewPeriodKind kind)
    {
        var (fixture, goals, period) = await OpenHistoricalGoal(kind);
        var vm = fixture.Vm;
        var original = goals.Values[period];
        Assert.True(vm.SelectedAccount.IsHistorical);
        Assert.True(vm.IsGoalReadOnly);
        Assert.Equal("Clear focus…", vm.GoalActionLabel);
        vm.GoalText = "Attempted edit";
        Assert.Equal(original.Text, vm.GoalText);
        Assert.False(vm.GoalDirty);
        Assert.True(vm.SaveGoalCommand.CanExecute(null));
        await vm.SaveGoalCommand.ExecuteAsync(null);
        var prompt = Assert.IsType<PersonalTradingJournal.Desktop.Dialogs.ConfirmationDialogRequest>(fixture.Dialogs.ConfirmationRequest);
        Assert.True(prompt.IsDestructive);
        Assert.Contains(vm.PeriodLabel, prompt.Message);
        Assert.DoesNotContain(original.Text, prompt.Message);
        Assert.Equal(original, goals.Values[period]);
        Assert.Equal(original.Text, vm.GoalText);

        fixture.Dialogs.ConfirmationResult = true;
        await vm.SaveGoalCommand.ExecuteAsync(null);
        Assert.Equal(new PeriodGoal("", original.Revision + 1), goals.Values[period]);
        Assert.Empty(vm.GoalText);
        Assert.True(vm.IsGoalReadOnly);
        Assert.False(vm.SaveGoalCommand.CanExecute(null));
        Assert.Single(vm.History);
        Assert.Equal(0, fixture.Store.Deletes);
        vm.SelectedAccount = vm.Accounts.First(a => a.Id is null);
        await vm.LoadTask;
        Assert.False(vm.IsGoalReadOnly);
        Assert.Equal("Save focus", vm.GoalActionLabel);
        vm.Deactivate();
    }

    [Fact]
    public async Task StaleHistoricalClearRequiresReloadAndFreshConfirmation()
    {
        var (fixture, goals, period) = await OpenHistoricalGoal(ReviewPeriodKind.Week);
        var vm = fixture.Vm;
        var previous = goals.Values[period];
        var updated = goals.Values[period] = new("Changed in another window", previous.Revision + 1);
        fixture.Dialogs.ConfirmationResult = true;
        await vm.SaveGoalCommand.ExecuteAsync(null);
        Assert.Equal(previous.Text, vm.GoalText);
        Assert.Equal(updated, goals.Values[period]);
        Assert.False(vm.SaveGoalCommand.CanExecute(null));
        Assert.True(vm.ShowUndo);
        Assert.Equal("Reload", vm.UndoLabel);
        await vm.UndoGoalCommand.ExecuteAsync(null);
        Assert.Equal(updated.Text, vm.GoalText);
        Assert.True(vm.SaveGoalCommand.CanExecute(null));
        fixture.Dialogs.ConfirmationResult = false;
        await vm.SaveGoalCommand.ExecuteAsync(null);
        Assert.Equal(updated, goals.Values[period]);
        vm.Deactivate();
    }

    private static async Task<(PeriodFixture, PeriodOverviewTests.Goals, PeriodReviewQuery)> OpenHistoricalGoal(ReviewPeriodKind kind)
    {
        var goals = new PeriodOverviewTests.Goals();
        var fixture = new PeriodFixture(kind, goals: goals);
        var vm = fixture.Vm;
        var period = new PeriodReviewQuery(kind, vm.Query!.FirstDate, Guid.NewGuid());
        fixture.Store.Items.Add(PeriodFixture.Saved(period));
        goals.Values[period] = new("Private historical goal", 2);
        await vm.ActivateAsync();
        vm.SelectedAccount = vm.Accounts.Single(a => a.Id == period.Scope.AccountId);
        await vm.LoadTask;
        return (fixture, goals, period);
    }
}
