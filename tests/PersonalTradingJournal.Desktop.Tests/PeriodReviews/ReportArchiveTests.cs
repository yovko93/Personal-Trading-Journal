using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Desktop.Tests.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

namespace PersonalTradingJournal.Desktop.Tests.PeriodReviews;

public sealed class ReportArchiveTests
{
    [Fact]
    public async Task EmptySelectionOpensArchiveWithoutReplacingPersonalFocusOrInsights()
    {
        var f = new PeriodFixture(goals: new PeriodOverviewTests.Goals());
        var vm = f.Vm;
        vm.SelectedDate = new(2026, 12, 14);
        var selected = vm.Query!;
        var week = PeriodFixture.Saved(new(ReviewPeriodKind.Week, new(2026, 12, 21)));
        var month = PeriodFixture.Saved(new(ReviewPeriodKind.Month, new(2026, 11, 1), Guid.NewGuid()));
        f.Store.Items.AddRange([week, month]);
        await vm.ActivateAsync();
        vm.GoalText = "Keep this focus";
        var insight = vm.Insight;
        Assert.Empty(vm.History);
        Assert.DoesNotContain("(0)", vm.HistoryLabel);

        await vm.HistoryCommand.ExecuteAsync(null);
        Assert.True(vm.AllReports);
        Assert.Equal(2, vm.DisplayedHistory.Count);
        foreach (var saved in new[] { week, month })
        {
            var row = vm.DisplayedHistory.Single(r => r.Source.Id == saved.Summary.Id);
            Assert.Contains(saved.Summary.Kind.ToString(), row.Period);
            Assert.Contains(row.Scope, row.OpenLabel);
            await vm.OpenCommand.ExecuteAsync(row);
            Assert.Equal(saved.PacketId, vm.Report!.Response!.PacketId);
            Assert.Contains(row.Period, vm.Report.Heading);
            vm.BackCommand.Execute(null);
            Assert.True(vm.ShowHistory);
        }
        var previousRow = vm.DisplayedHistory[0];
        vm.SelectionCommand.Execute(null);
        Assert.Empty(vm.DisplayedHistory);
        await vm.OpenCommand.ExecuteAsync(previousRow);
        Assert.Null(vm.Report);
        vm.BackCommand.Execute(null);
        Assert.True(vm.ShowOverview);
        Assert.Equal(selected, vm.Query);
        Assert.Equal("Keep this focus", vm.GoalText);
        Assert.True(vm.GoalDirty);
        Assert.Same(insight, vm.Insight);
        Assert.Equal(0, f.Provider.Calls);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(ReviewPeriodKind.Week, true)]
    [InlineData(ReviewPeriodKind.Month, false)]
    public async Task SaveOpensOriginalReportIncludingResumedPrompts(ReviewPeriodKind kind, bool changePeriod)
    {
        var store = new ManualReviewWorkspaceTests.Store();
        var f = new PeriodFixture(kind, manual: store);
        var vm = f.Vm;
        vm.SelectedDate = new(2026, 12, 21);
        await vm.ActivateAsync();
        var manual = vm.Manual!;
        await manual.OpenCommand.ExecuteAsync(null);
        if (changePeriod)
        {
            manual.CloseCommand.Execute(null);
            vm.PreviousPeriodCommand.Execute(null);
            await vm.LoadTask;
            await manual.OpenCommand.ExecuteAsync(null);
        }
        var selected = vm.Query;
        manual.ResponseText = ManualReviewWorkspaceTests.Response(store.Draft!);
        await manual.ValidateCommand.ExecuteAsync(null);
        var saved = PeriodReviewSnapshot.FromManual(store.Draft!, CancellationToken.None).Review;
        f.Store.Items.Add(saved);
        var preview = Assert.IsType<PeriodReport>(manual.Preview);
        Assert.Same(preview.Cards, manual.PreviewCards);

        await manual.SaveCommand.ExecuteAsync(null);
        Assert.True(vm.HasReport);
        Assert.Equal(saved.PacketId, vm.Report!.Response!.PacketId);
        Assert.Equal(preview.Heading, vm.Report.Heading);
        vm.BackCommand.Execute(null);
        Assert.True(vm.ShowOverview);
        Assert.Equal(selected, vm.Query);
        Assert.Equal(!changePeriod, vm.Insight?.ShowAnalysis);
        await vm.HistoryCommand.ExecuteAsync(null);
        Assert.Equal(saved.Summary.Id, Assert.Single(vm.DisplayedHistory).Source.Id);
        vm.Deactivate();
    }

    [Fact]
    public async Task ArchivePaginatesAndDeletionKeepsTheSelectionSeparate()
    {
        var f = new PeriodFixture();
        var vm = f.Vm;
        var selected = PeriodFixture.Saved(vm.Query!);
        f.Store.Items.Add(selected);
        for (int i = 1; i <= 10; i++)
        {
            var other = PeriodFixture.Saved(new(ReviewPeriodKind.Month, vm.Query!.FirstDate.AddMonths(-i)));
            f.Store.Items.Add(other with { Summary = other.Summary with { GeneratedAtUtc = other.Summary.GeneratedAtUtc.AddDays(-i) } });
        }
        await vm.ActivateAsync();
        await vm.HistoryCommand.ExecuteAsync(null);
        Assert.True(vm.SelectionOnly);
        Assert.Single(vm.DisplayedHistory);
        await vm.AllReportsCommand.ExecuteAsync(null);
        Assert.Equal(10, vm.DisplayedHistory.Count);
        await vm.NextHistoryCommand.ExecuteAsync(null);
        var row = Assert.Single(vm.DisplayedHistory);
        Assert.Equal("Page 2 of 2", vm.HistoryPageLabel);
        f.Dialogs.ConfirmationResult = true;
        await vm.DeleteCommand.ExecuteAsync(row);
        Assert.Contains(row.Period, f.Dialogs.ConfirmationRequest!.Message);
        Assert.True(vm.AllReports);
        Assert.Equal(10, vm.DisplayedHistory.Count);
        Assert.DoesNotContain(vm.DisplayedHistory, r => r.Source.Id == row.Source.Id);
        Assert.False(vm.ShowHistoryPaging);
        Assert.Equal(selected.Summary.Id, Assert.Single(vm.History).Source.Id);
        vm.Deactivate();
    }

    [Fact]
    public void HighlightsKeepAmountsIntactAndRetainTheFullFindingsAndSources()
    {
        var source = new PeriodCitation("Statistics", "Saved totals");
        var first = new PeriodFinding("Fact", "Net rose to USD 252.04. Earlier results were lower.", [source]);
        var second = new PeriodFinding("Observation", "Second finding.", [source]);
        var third = new PeriodFinding("Observation", "Additional finding.", [source]);
        var section = new PeriodCard("Progress", false, [first, second, third]);
        Assert.Equal(new[] { "Net rose to USD 252.04.", "Second finding." }, section.Highlights.Select(f => f.Highlight));
        Assert.Contains("Earlier results", section.Findings[0].Text);
        Assert.Equal("Earlier results were lower.", first.Context);
        Assert.Empty(second.Context);
        Assert.Equal("Only this detail.", (first with { Text = "Net rose. Only this detail. Other notes." }).Context);
        Assert.Empty((first with { Text = "Net rose. " + new string('x', 150) + "." }).Context);
        Assert.Equal(third, section.Findings[2]);
        Assert.Same(source, Assert.Single(section.Findings[0].Citations));
        var step = new PeriodFinding("Step 1", "Record entries.", [source], 1, "One log · Friday");
        var plan = new PeriodCard("Action Plan", false, [first, step]);
        Assert.Equal("Record entries.", Assert.Single(plan.Highlights).Highlight);
        Assert.Equal("One log · Friday", plan.Findings[1].Context);
        Assert.True(new PeriodCard("Progress", true, [first]).ShowEvidenceWarning);
    }
}
