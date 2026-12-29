using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Desktop.ViewModels.Rules;
using PersonalTradingJournal.Domain.Rules;

namespace PersonalTradingJournal.Desktop.Tests.Rules;

public sealed class RuleCatalogRegressionTests
{
    private static RuleAssessmentViewModel AssessmentWithChecks(AssessmentFixture f) =>
        new(f.Data, f.Data, f.Data.Rules, f.Data, new(f.Data.Rules, f.Data, TimeProvider.System),
            f.Dialogs, new AutomaticRuleViewModelTests.Checks(), new(f.Data.Rules, TimeProvider.System));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingCheckSettingsKeepsSourcesAndDiscardsOnlyConfirmedSelections(bool cancel)
    {
        var f = new AssessmentFixture();
        var vm = AssessmentWithChecks(f);
        await vm.OpenAsync(f.Data.Target);
        var source = Assert.Single(vm.Evidence);
        source.Selected = true;
        vm.Explanation = "Discard this draft";
        f.Dialogs.ConfirmationResult = false;
        vm.EditCheckCommand.Execute(null);
        Assert.False(vm.IsEditingCheck);
        Assert.True(source.Selected);
        f.Dialogs.ConfirmationResult = true;
        vm.EditCheckCommand.Execute(null);
        Assert.True(vm.IsEditingCheck);
        if (cancel) vm.CancelCheckCommand.Execute(null);
        else await vm.SaveCheckCommand.ExecuteAsync(null);

        Assert.False(vm.IsEditingCheck);
        Assert.Same(source, Assert.Single(vm.Evidence));
        Assert.False(source.Selected);
        Assert.Empty(vm.Explanation);
        Assert.False(vm.HasUnsavedChanges);
        source.Selected = true;
        vm.Sufficient = true;
        vm.Outcome = TradingRuleAssessmentOutcome.NoViolation;
        vm.Explanation = "Checked the retained trade";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(TradingRuleAssessmentOutcome.NoViolation, Assert.Single(f.Data.Saved).Outcome);
    }

    [Theory]
    [InlineData("1,000", "1", true)]
    [InlineData("1.000", "1", true)]
    [InlineData("5,5", "5.5", false)]
    [InlineData("5.5", "5.5", false)]
    [InlineData("1000", "1000", false)]
    [InlineData("0.005", "0.005", false)]
    public async Task LimitPreviewAndConfirmationMatchTheStoredAmount(string input, string parsed, bool ambiguous)
    {
        var f = new AssessmentFixture();
        var vm = AssessmentWithChecks(f);
        await vm.OpenAsync(f.Data.Target);
        vm.EditCheckCommand.Execute(null);
        Assert.DoesNotContain(vm.Metrics, choice => choice.Value == RuleCheckCapability.ClosedDayLoss);
        vm.CheckMetric = RuleCheckCapability.ClosedTradeLoss;
        vm.CheckLimit = input;
        vm.CheckCurrency = "usd";
        Assert.Equal($"Maximum loss {parsed} USD", vm.CheckLimitPreview.Split('\n')[0]);
        Assert.Equal(ambiguous, vm.CheckLimitPreview.Contains("Ambiguous", StringComparison.Ordinal));
        if (ambiguous) Assert.Contains("1000", vm.CheckLimitPreview);
        f.Dialogs.ConfirmationResult = false;
        await vm.SaveCheckCommand.ExecuteAsync(null);
        var confirmation = f.Dialogs.ConfirmationRequest!.Message;
        Assert.Contains(vm.CheckLimitPreview, confirmation);
        Assert.Contains("Loss per closed trade", confirmation);
        Assert.Contains("Net (all costs required)", confirmation);
        Assert.Single(f.Data.Rules.Rows);
        Assert.True(vm.IsEditingCheck);
        f.Dialogs.ConfirmationResult = true;
        await vm.SaveCheckCommand.ExecuteAsync(null);
        Assert.Equal(decimal.Parse(parsed, System.Globalization.CultureInfo.InvariantCulture),
            f.Data.Rules.Rows.Last().Definition.AutomaticCriterion!.MaximumLoss);
    }

    [Theory]
    [InlineData("1,000.00")]
    [InlineData("1.000,00")]
    [InlineData("0.00000000000000000000000000001")]
    public async Task InvalidOrRoundedLimitCannotReachConfirmation(string input)
    {
        var f = new AssessmentFixture();
        var vm = AssessmentWithChecks(f);
        await vm.OpenAsync(f.Data.Target);
        vm.EditCheckCommand.Execute(null);
        vm.CheckMetric = RuleCheckCapability.ClosedTradeLoss;
        vm.CheckLimit = input;
        vm.CheckCurrency = "USD";
        await vm.SaveCheckCommand.ExecuteAsync(null);
        Assert.Null(f.Dialogs.ConfirmationRequest);
        Assert.True(vm.IsEditingCheck);
        Assert.Single(f.Data.Rules.Rows);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(21)]
    public async Task IdenticallyNamedRulesShowStableIdsAndUpdateOnlyTheChosenRule(int count)
    {
        var f = new AssessmentFixture();
        for (int i = 1; i < count; i++) f.Data.Rules.Seed(1);
        var vm = AssessmentWithChecks(f);
        await vm.OpenAsync(f.Data.Target);
        var first = vm.SelectedRule!;
        if (count > 20) await vm.NextRulesCommand.ExecuteAsync(null);
        else
        {
            Assert.True(vm.TrySelect(vm.Rules[1]));
            await vm.LoadTask;
        }
        var second = vm.SelectedRule!;
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(first.Name, second.Name);
        Assert.NotEqual(first.Label, second.Label);
        Assert.Contains(second.Id.ToString("N")[..8], second.Label);
        vm.EditCheckCommand.Execute(null);
        vm.CheckMetric = RuleCheckCapability.ClosedTradeLoss;
        vm.CheckLimit = "25";
        vm.CheckCurrency = "USD";
        await vm.SaveCheckCommand.ExecuteAsync(null);
        Assert.Contains(second.Label, f.Dialogs.ConfirmationRequest!.Message);
        Assert.Equal(second.Id, Assert.Single(f.Data.Rules.Rows, r => r.Revision == 2).RuleId);
        Assert.Equal(second.Label, vm.SelectedRule!.Label);
    }

    [Fact]
    public async Task CheckSettingsRejectInvalidInputsAndRespectConcurrentRevision()
    {
        var f = new AssessmentFixture();
        var vm = AssessmentWithChecks(f);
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
