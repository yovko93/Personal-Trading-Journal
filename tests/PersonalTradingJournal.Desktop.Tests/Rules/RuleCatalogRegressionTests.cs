using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Desktop.ViewModels.Rules;
using PersonalTradingJournal.Domain.Rules;

namespace PersonalTradingJournal.Desktop.Tests.Rules;

public sealed class RuleCatalogRegressionTests
{
    [Fact]
    public async Task CheckSettingsRejectInvalidInputsAndRespectConcurrentRevision()
    {
        var f = new AssessmentFixture();
        var vm = new RuleAssessmentViewModel(f.Data, f.Data, f.Data.Rules, f.Data,
            new(f.Data.Rules, f.Data, TimeProvider.System), f.Dialogs, new AutomaticRuleViewModelTests.Checks(),
            new(f.Data.Rules, TimeProvider.System));
        await vm.OpenAsync(f.Data.Target);
        vm.EditCheckCommand.Execute(null);
        vm.CheckMetric = RuleCheckCapability.ClosedTradeLoss;
        vm.CheckLimit = "-1";
        vm.CheckCurrency = "USD";
        await vm.SaveCheckCommand.ExecuteAsync(null);
        Assert.True(vm.IsEditingCheck);
        Assert.Single(f.Data.Rules.Rows);
        vm.CheckLimit = "20";
        f.Dialogs.ConfirmationResult = false;
        Assert.False(vm.TryLeave());
        await vm.SaveCheckCommand.ExecuteAsync(null);
        Assert.Single(f.Data.Rules.Rows);
        f.Dialogs.ConfirmationResult = true;
        var original = Assert.Single(f.Data.Rules.Rows);
        f.Data.Rules.Rows.Add(original.Revise(1, new("Concurrent edit"), DateTimeOffset.UtcNow));
        await vm.SaveCheckCommand.ExecuteAsync(null);
        Assert.Contains("changed", vm.Message);
        Assert.False(vm.SaveCheckCommand.CanExecute(null));
        Assert.False(vm.RunChecksCommand.CanExecute(null));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.IsEditingCheck);
        Assert.Equal("Concurrent edit", vm.SelectedRule!.Name);
        Assert.Empty(f.Data.Saved);
    }

    [Fact]
    public async Task EditRevealsRenamedRuleThatNoLongerMatchesSearch()
    {
        var f = new RulesFixture();
        f.Data.Seed(1);
        await f.Vm.ActivateAsync();
        var row = Assert.Single(f.Vm.Rules);
        f.Vm.SearchText = row.Name;
        f.Data.Rows.Add(row.Details.Revision.Revise(1, new("Concurrent rename"), DateTimeOffset.UtcNow));

        await f.Vm.EditRowCommand.ExecuteAsync(row);

        Assert.Empty(f.Vm.SearchText);
        Assert.Equal(Assert.Single(f.Vm.VisibleRules).Id, f.Vm.EditingRuleId);
        Assert.Equal("Concurrent rename", f.Vm.Fields[0].Text);
    }

    [Fact]
    public async Task EditRetriesFailedReadAndRemovesDeletedCard()
    {
        var f = new RulesFixture();
        f.Data.Seed(1);
        await f.Vm.ActivateAsync();
        var row = Assert.Single(f.Vm.Rules);
        f.Data.Failure = "readback";
        await f.Vm.EditRowCommand.ExecuteAsync(row);
        Assert.False(f.Vm.IsEditing);
        f.Data.Failure = null;
        await f.Vm.EditRowCommand.ExecuteAsync(row);
        Assert.Equal(row.Id, f.Vm.EditingRuleId);
        f.Vm.CancelEditCommand.Execute(null);
        f.Data.Rows.Add(row.Details.Revision.Archive(1, DateTimeOffset.UtcNow));
        await f.Vm.EditRowCommand.ExecuteAsync(row);
        Assert.False(f.Vm.IsEditing);
        Assert.Empty(f.Vm.Rules);
        Assert.Equal(RuleFeedbackKind.Error, f.Vm.FeedbackKind);
    }

    [Fact]
    public async Task CancelledFirstLoadDoesNotClaimEmptyCatalog()
    {
        var f = new RulesFixture();
        f.Data.Seed(1);
        f.Data.ReadGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = f.Vm.ActivateAsync();
        f.Vm.CancelOperationCommand.Execute(null);
        f.Data.ReadGate.SetResult();
        await task;
        Assert.False(f.Vm.ShowEmpty);
        Assert.True(f.Vm.ShowRetry);
        await f.Vm.RefreshCommand.ExecuteAsync(null);
        Assert.Single(f.Vm.Rules);
        Assert.False(f.Vm.ShowRetry);
    }

    [Fact]
    public async Task ConflictReconcilesSelectedRevisionAndKeepsDeletedDraftVisible()
    {
        var f = new RulesFixture();
        f.Data.Seed(1); f.Data.Seed(1);
        await f.Vm.ActivateAsync();
        var first = f.Vm.Rules[0];
        await f.Vm.EditRowCommand.ExecuteAsync(first);
        f.Vm.CancelEditCommand.Execute(null);
        var updated = first.Details.Revision.Revise(1, new("Updated"), DateTimeOffset.UtcNow);
        f.Data.Rows.Add(updated);
        await f.Vm.MoveBeforeAsync(first.Id, null);
        Assert.Equal("Updated", f.Vm.SelectedRule!.Name);
        await f.Vm.EditRowCommand.ExecuteAsync(f.Vm.Rules[0]);
        Assert.Equal("Updated", f.Vm.Fields[0].Text);
        f.Vm.Fields[0].Text = "Local draft";
        f.Dialogs.ConfirmationResult = true;
        f.Data.Rows.Add(updated.Archive(2, DateTimeOffset.UtcNow));
        await f.Vm.MoveBeforeAsync(first.Id, null);
        Assert.Same(f.Vm, f.Vm.NewRuleEditor);
        Assert.Null(f.Vm.EditingRuleId);
        Assert.Equal("Local draft", f.Vm.Fields[0].Text);
        Assert.False(f.Vm.SaveCommand.CanExecute(null));
        await f.Vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(4, f.Data.Rows.Count);
    }

    [Fact]
    public async Task FilterMatchesCyrillicPreservesOrderAndBlocksHiddenMoves()
    {
        var f = new RulesFixture();
        f.Data.Seed(1);
        var id = Guid.NewGuid();
        f.Data.Rows.Add(TradingRuleRevision.Create(id, new("План", "Потвърждение"), DateTimeOffset.UtcNow));
        await f.Vm.ActivateAsync();
        var before = f.Vm.Rules.ToArray();
        f.Vm.SearchText = "  пЛАН ";
        var match = Assert.Single(f.Vm.VisibleRules);
        Assert.Equal(id, match.Id);
        f.Vm.SearchText = "потвърждение";
        Assert.Same(match, Assert.Single(f.Vm.VisibleRules));
        Assert.False(f.Vm.MoveDownCommand.CanExecute(before[0]));
        await f.Vm.MoveBeforeAsync(before[0].Id, null);
        Assert.Equal(0, f.Data.MoveCalls);
        await f.Vm.EditRowCommand.ExecuteAsync(match);
        f.Vm.SearchText = "other";
        Assert.Same(match, Assert.Single(f.Vm.VisibleRules));
        f.Vm.CancelEditCommand.Execute(null);
        f.Vm.ClearSearchCommand.Execute(null);
        Assert.Equal(before, f.Vm.VisibleRules);
        Assert.True(f.Vm.CanReorder);
    }

    [Fact]
    public async Task UnverifiedOrderBlocksFurtherMovesUntilVerified()
    {
        var f = new RulesFixture();
        f.Data.Seed(1); f.Data.Seed(1);
        await f.Vm.ActivateAsync();
        f.Data.BeforeCatalogPage = (_, _) => throw new IOException();
        await f.Vm.MoveBeforeAsync(f.Vm.Rules[0].Id, null);
        Assert.False(f.Vm.CanReorder);
        await f.Vm.MoveBeforeAsync(f.Vm.Rules[0].Id, null);
        Assert.Equal(1, f.Data.MoveCalls);
        f.Data.BeforeCatalogPage = null;
        await f.Vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(f.Vm.CanReorder);
    }

    [Fact]
    public async Task IndependentRuleDeletionKeepsTitleAndUsesActiveSaveCommand()
    {
        var f = new RulesFixture(titles: new TitleMemoryStore());
        f.Data.Seed(1);
        await f.Vm.ActivateAsync();
        f.Vm.ModifyTitleCommand.Execute(null);
        f.Vm.TitleName = "Unsaved";
        f.Dialogs.ConfirmationResult = true;
        await f.Vm.DeleteCommand.ExecuteAsync(f.Vm.Rules[0]);
        Assert.Empty(f.Vm.Rules);
        Assert.Equal("Unsaved", f.Vm.TitleName);
        Assert.Same(f.Vm.SaveTitleCommand, f.Vm.ActiveSaveCommand);
        await f.Vm.ActiveSaveCommand.ExecuteAsync(null);
        Assert.Equal("Unsaved", Assert.Single(f.Vm.Titles).Name);
        Assert.Same(f.Vm.SaveCommand, f.Vm.ActiveSaveCommand);
    }
}
