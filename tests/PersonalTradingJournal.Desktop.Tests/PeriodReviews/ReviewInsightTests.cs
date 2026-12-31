using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Desktop.Tests.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

namespace PersonalTradingJournal.Desktop.Tests.PeriodReviews;

public sealed class ReviewInsightTests
{
    [Theory]
    [InlineData(ReviewPeriodKind.Week, "Weekly observation")]
    [InlineData(ReviewPeriodKind.Month, "Monthly progress")]
    public void ExcerptsStayWithTheirOriginalReportAndJournal(ReviewPeriodKind kind, string observation)
    {
        var saved = PeriodFixture.Saved(new(kind, ReviewFixture.Day));
        var response = JsonNode.Parse(saved.ResponseJson)!;
        response["mistakesObserved"]!["findings"]![0]!["text"] = "Weekly observation";
        response["progressVersusPreviousPeriod"]!["findings"]![0]!["text"] = "Monthly progress";
        var report = PeriodReport.Read(saved with { ResponseJson = response.ToJsonString() });
        var journal = new ReviewJournalRow(ReviewFixture.Journal(null, "All accounts", ReviewFixture.Day));
        ReviewJournalRow? opened = null;
        bool full = false;
        var vm = new ReviewInsightViewModel(report, kind, "Prepared earlier", journal,
            new RelayCommand(() => full = true), new RelayCommand<ReviewJournalRow>(row => opened = row));
        Assert.True(vm.HasContent && vm.CanSwitch && vm.ShowAnalysis);
        Assert.Equal([observation, "Review one entry"], vm.Lines.Select(line => line.Text));
        vm.FullReportCommand.Execute(null);
        Assert.True(full);
        vm.JournalCommand.Execute(null);
        Assert.False(vm.ShowAnalysis);
        Assert.True(vm.ShowJournal);
        Assert.Equal(["Followed the plan", "Wait for confirmation"], vm.Lines.Select(line => line.Text));
        vm.OpenJournalCommand.Execute(vm.Journal);
        Assert.Same(journal, opened);
        vm.AnalysisCommand.Execute(null);
        Assert.Equal(observation, vm.Lines[0].Text);
    }

    [Fact]
    public void NoDraftOrInventedObservationAppearsWithoutSupportingContent()
    {
        var draft = new ReviewJournalRow(ReviewFixture.Journal(ReviewFixture.AccountId, "Draft", ReviewFixture.Day));
        var noOp = new RelayCommand(() => { });
        ReviewInsightViewModel Insight(PeriodReport? report, ReviewJournalRow journal) =>
            new(report, ReviewPeriodKind.Week, "", journal, noOp, noOp);
        var empty = Insight(null, draft);
        Assert.False(empty.HasContent || empty.CanSwitch || empty.ShowAnalysis || empty.ShowJournal);
        var onlyJournal = Insight(null, new(ReviewFixture.Journal(null, "Complete", ReviewFixture.Day)));
        Assert.True(onlyJournal.ShowJournal);
        Assert.False(onlyJournal.CanSwitch);
        var saved = PeriodFixture.Saved(new(ReviewPeriodKind.Week, ReviewFixture.Day));
        var response = JsonNode.Parse(saved.ResponseJson)!;
        response["mistakesObserved"]!["insufficientEvidence"] = true;
        response["actionPlan"]!["insufficientEvidence"] = true;
        response["actionPlan"]!["steps"] = new JsonArray();
        var vm = Insight(PeriodReport.Read(saved with { ResponseJson = response.ToJsonString() }), draft);
        Assert.True(vm.ShowAnalysis);
        Assert.False(vm.CanSwitch);
        Assert.Equal(2, vm.Lines.Count);
        Assert.All(vm.Lines, line => Assert.Contains("Insufficient evidence", line.Text));
    }
}
