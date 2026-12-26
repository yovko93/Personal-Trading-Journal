using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Desktop.Tests.PeriodReviews;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;

namespace PersonalTradingJournal.Desktop.Tests.DailyReview;

public sealed class ManualReportDeletionTests
{
    [Fact]
    public async Task ClearLocalCopyRequiresConfirmationAndKeepsTheReportWithoutPreparingAnotherPrompt()
    {
        var store = new ManualReviewWorkspaceTests.Store();
        var fixture = new PeriodFixture(manual: store);
        var vm = fixture.Vm;
        await vm.ActivateAsync();
        var manual = vm.Manual!;
        var report = (await PrepareAndValidate(manual, store)).Period!;
        fixture.Store.Items.Add(report);
        await manual.SaveCommand.ExecuteAsync(null);
        Assert.False(manual.IsOpen);
        Assert.True(manual.HasSavedCopy);
        Assert.True(manual.DiscardCommand.CanExecute(null));
        var copy = store.Draft;
        var preview = manual.Preview;

        fixture.Dialogs.ConfirmationResult = false;
        await manual.DiscardCommand.ExecuteAsync(null);
        Assert.NotNull(fixture.Dialogs.ConfirmationRequest);
        Assert.True(manual.HasSavedCopy);
        Assert.Equal(report.Summary.Id, manual.SavedId);
        Assert.Same(copy, store.Draft);
        Assert.Same(preview, manual.Preview);

        fixture.Dialogs.ConfirmationResult = true;
        await manual.DiscardCommand.ExecuteAsync(null);
        AssertCleared(manual);
        Assert.False(manual.IsOpen);
        Assert.False(manual.DiscardCommand.CanExecute(null));
        Assert.Null(store.Draft);
        Assert.Equal(1, store.Prepares);
        Assert.Equal(0, fixture.Store.Deletes);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(report.Summary.Id, Assert.Single(vm.History).Source.Id);
        vm.Insight!.FullReportCommand.Execute(null);
        Assert.Equal(report.PacketId, vm.Report!.Response!.PacketId);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DailyHistoryClearsTheCachedReportOnlyAfterRemoval(bool alreadyRemoved)
    {
        var store = new ManualReviewWorkspaceTests.Store();
        var fixture = new ReviewFixture(manual: store);
        var vm = fixture.Vm;
        await vm.ActivateAsync();
        var manual = vm.Manual!;
        var validated = await PrepareAndValidate(manual, store);
        fixture.History.Items.Add(validated.Daily!);
        await manual.SaveCommand.ExecuteAsync(null);
        var row = Assert.Single(vm.Analyses);
        Assert.Equal(row.Source.Id, manual.SavedId);
        Assert.NotNull(vm.Snapshot);
        Assert.NotNull(manual.Preview);

        await vm.DeleteAnalysisCommand.ExecuteAsync(row);
        Assert.Equal(row.Source.Id, manual.SavedId);
        fixture.Dialogs.ConfirmationResult = true;
        fixture.History.FailDelete = true;
        await vm.DeleteAnalysisCommand.ExecuteAsync(row);
        Assert.Equal(row.Source.Id, manual.SavedId);
        Assert.NotEmpty(manual.ResponseText);
        Assert.NotNull(manual.Preview);

        fixture.History.FailDelete = false;
        if (alreadyRemoved) fixture.History.Items.Clear();
        await vm.DeleteAnalysisCommand.ExecuteAsync(row);
        Assert.Empty(vm.Analyses);
        Assert.Null(vm.Snapshot);
        AssertCleared(manual);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(ReviewPeriodKind.Week, false)]
    [InlineData(ReviewPeriodKind.Month, true)]
    public async Task PeriodHistoryClearsOnlyTheMatchingCachedReport(ReviewPeriodKind kind, bool alreadyRemoved)
    {
        var store = new ManualReviewWorkspaceTests.Store();
        var fixture = new PeriodFixture(kind, manual: store);
        var vm = fixture.Vm;
        await vm.ActivateAsync();
        var manual = vm.Manual!;
        var validated = await PrepareAndValidate(manual, store);
        var report = validated.Period!;
        fixture.Store.Items.Add(report);
        var other = PeriodFixture.Saved(vm.Query!);
        fixture.Store.Items.Add(other);
        await manual.SaveCommand.ExecuteAsync(null);
        Assert.Equal(report.Summary.Id, manual.SavedId);
        Assert.True(vm.Insight?.ShowAnalysis);
        fixture.Dialogs.ConfirmationResult = true;
        vm.HistoryCommand.Execute(null);
        await vm.DeleteCommand.ExecuteAsync(vm.History.Single(r => r.Source.Id == other.Summary.Id));
        Assert.Equal(report.Summary.Id, manual.SavedId);
        Assert.NotEmpty(manual.Prompt);
        Assert.NotNull(manual.Preview);

        var row = Assert.Single(vm.History);
        if (alreadyRemoved) fixture.Store.Items.Clear();
        await vm.DeleteCommand.ExecuteAsync(row);
        Assert.Empty(vm.History);
        Assert.Null(vm.Report);
        Assert.False(vm.Insight?.ShowAnalysis == true);
        AssertCleared(manual);
        vm.Deactivate();
    }

    [Fact]
    public async Task RemovingAnotherAnalysisPreservesAnUnfinishedResponseAndPreview()
    {
        var store = new ManualReviewWorkspaceTests.Store();
        var fixture = new ReviewFixture(manual: store);
        fixture.History.Items.Add(ReviewFixture.Saved());
        var vm = fixture.Vm;
        await vm.ActivateAsync();
        var manual = vm.Manual!;
        await PrepareAndValidate(manual, store);
        var draft = store.Draft!;
        var preview = manual.Preview;
        manual.CloseCommand.Execute(null);
        fixture.Dialogs.ConfirmationResult = true;
        await vm.DeleteAnalysisCommand.ExecuteAsync(Assert.Single(vm.Analyses));
        Assert.Empty(vm.Analyses);
        await manual.OpenCommand.ExecuteAsync(null);
        Assert.Equal(1, store.Prepares);
        Assert.Null(manual.SavedId);
        Assert.Equal(draft.Prompt, manual.Prompt);
        Assert.Equal(draft.ResponseText, manual.ResponseText);
        Assert.Same(preview, manual.Preview);
        Assert.True(manual.SaveCommand.CanExecute(null));
        vm.Deactivate();
    }

    private static async Task<ManualReviewValidation> PrepareAndValidate(
        ManualReviewViewModel manual, ManualReviewWorkspaceTests.Store store)
    {
        await manual.OpenCommand.ExecuteAsync(null);
        manual.ResponseCommand.Execute(null);
        manual.ResponseText = ManualReviewWorkspaceTests.Response(store.Draft!);
        await manual.ValidateCommand.ExecuteAsync(null);
        Assert.NotNull(manual.Preview);
        return store.Validate(store.Draft!);
    }

    private static void AssertCleared(ManualReviewViewModel manual)
    {
        Assert.False(manual.HasPending);
        Assert.False(manual.HasSavedCopy);
        Assert.Null(manual.SavedId);
        Assert.Null(manual.PendingRequest);
        Assert.Empty(manual.PendingScope);
        Assert.Empty(manual.Prompt);
        Assert.Empty(manual.ResponseText);
        Assert.Null(manual.Preview);
        Assert.Empty(manual.PreviewCards);
        Assert.False(manual.CopyCommand.CanExecute(null));
        Assert.False(manual.SaveCommand.CanExecute(null));
    }
}
