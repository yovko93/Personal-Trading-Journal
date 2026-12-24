using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.Tests.DailyReview;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Domain.Rules;
using static PersonalTradingJournal.Desktop.Tests.DailyReview.ReviewFixture;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalDayReviewTests
{
    [Fact]
    public async Task EmptyJournalLazilyOpensAllAccountsAndSessionDoesNotRetargetDayActions()
    {
        var fixture = new Fixture();
        var journal = await fixture.OpenAsync();
        Assert.False(journal.IsExisting);
        Assert.False(journal.IsDayReviewExpanded);
        Assert.Equal(0, fixture.Source.Reader.Calls);
        journal.TradeContext.Period = JournalTradePeriod.TradingSession;
        await journal.TradeContext.LoadTask;
        Assert.True(journal.TradeContext.IsEmpty);
        await journal.ExpandDayReviewAsync();
        Assert.True(journal.IsDayReviewExpanded);
        Assert.Contains("General journal", journal.DayScopeNotice);
        Assert.Equal(0, fixture.Store.Prepares);
        var day = fixture.DayReview;
        Assert.False(day.ShowDetails);
        Assert.False(day.ShowReports);
        Assert.Equal("Saved reports (0)", day.ReportsLabel);
        Assert.True(day.AssessDayCommand.CanExecute(null));
        day.AssessDayCommand.Execute(null);
        Assert.Equal(TradingRuleAssessmentTarget.ForNewYorkDay(Day, TradingRuleAccountScope.AllAccounts), fixture.Rules.Target);
        day.ToggleDayDetailsCommand.Execute(null);
        Assert.True(day.ShowDetails);
        day.ToggleReportsCommand.Execute(null);
        Assert.True(day.ShowReports);
        Assert.False(day.ShowDetails);
        journal.TradeContext.Period = JournalTradePeriod.CalendarDay;
        await journal.TradeContext.LoadTask;
        Assert.Equal(1, fixture.Source.Reader.Calls);
        journal.ToggleDayReviewCommand.Execute(null);
        Assert.False(journal.IsDayReviewExpanded);
        Assert.False(day.AssessDayCommand.CanExecute(null));
        journal.Deactivate();
    }

    [Fact]
    public async Task FormAccountWinsOverFilterAndOnlySavedEvidenceIsPreparedWithDirtyResponseGuards()
    {
        var fixture = new Fixture();
        var journal = await fixture.OpenAsync();
        await journal.ExpandDayReviewAsync();
        journal.OpenEditorCommand.Execute(null);
        journal.EditorAccount = journal.Accounts.Single(a => a.Id == AccountId);
        journal.Text = "Unsaved editor text";
        await journal.DayReviewTask;
        Assert.Null(journal.SelectedAccount.Id);
        Assert.Contains("P 21", journal.DayScopeLabel);
        Assert.Contains("Unsaved", journal.DayScopeNotice);
        var day = fixture.DayReview;
        day.AssessDayCommand.Execute(null);
        Assert.Equal(TradingRuleAssessmentTarget.ForNewYorkDay(Day, TradingRuleAccountScope.ForAccount(AccountId)), fixture.Rules.Target);
        var manual = day.Manual!;
        await manual.OpenCommand.ExecuteAsync(null);
        Assert.Equal(AccountId, fixture.Store.Draft!.Request.AccountId);
        Assert.Equal(Day, fixture.Store.Draft.Request.Date);
        Assert.DoesNotContain(journal.Text, fixture.Store.Draft.EvidenceJson);
        manual.ResponseText = "Unretained text";
        journal.ToggleDayReviewCommand.Execute(null);
        Assert.True(journal.IsDayReviewExpanded);
        Assert.False(journal.TryLeave());
        journal.SelectedDate = Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
        Assert.Equal(Day.ToDateTime(TimeOnly.MinValue), journal.SelectedDate);
        Assert.Equal("Unretained text", manual.ResponseText);
        await manual.KeepCommand.ExecuteAsync(null);
        Assert.False(journal.TryLeave()); // The independent Journal discard prompt is still guarded.
        fixture.Source.Dialogs.ConfirmationResult = true;
        journal.SelectedDate = Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
        await journal.LoadTask;
        await journal.DayReviewTask;
        Assert.Null(day.SelectedAccount.Id);
        Assert.Equal(journal.SelectedDate, day.SelectedDate);
        Assert.Contains("Resume", manual.EntryLabel);
        Assert.Equal(AccountId, manual.PendingRequest!.AccountId);
        Assert.Equal(Day, manual.PendingRequest.Date);
        Assert.Equal("Unretained text", manual.ResponseText);
        journal.Deactivate();
    }

    [Fact]
    public async Task SavedDayReportReopensByIdAndSurvivesExactPlanReturnOnly()
    {
        var fixture = new Fixture();
        var journal = await fixture.OpenAsync();
        await journal.ExpandDayReviewAsync();
        var day = fixture.DayReview;
        var manual = day.Manual!;
        await manual.OpenCommand.ExecuteAsync(null);
        manual.ResponseText = ManualReviewWorkspaceTests.Response(fixture.Store.Draft!);
        await manual.ValidateCommand.ExecuteAsync(null);
        var saved = fixture.Store.Validate(fixture.Store.Draft!).Daily!;
        fixture.Source.History.Items.Add(saved);
        await manual.SaveCommand.ExecuteAsync(null);
        Assert.Equal(saved.Summary.Id, manual.SavedId);
        var snapshot = Assert.IsType<ReviewSnapshot>(day.Snapshot);
        Assert.False(manual.IsOpen);
        Assert.False(day.ShowReports);
        Assert.Equal("Saved reports (1)", day.ReportsLabel);
        journal.Deactivate(retainDayReview: true);
        await journal.ActivateAsync(loadTradeContext: true, resumeDayReview: true);
        Assert.True(journal.IsDayReviewExpanded);
        Assert.Same(snapshot, day.Snapshot);
        day.CloseAnalysisCommand.Execute(null);
        Assert.True(day.ShowReports);
        journal.Deactivate(retainDayReview: true);
        await journal.ActivateAsync();
        Assert.False(journal.IsDayReviewExpanded);
        journal.Deactivate();
    }

    [Fact]
    public async Task HistoricalReportsUseOriginalIdWhileCurrentEvidenceFailsAndNeverRetargetJournal()
    {
        var fixture = new Fixture();
        fixture.Source.Reader.Handler = (_, _) => throw new InvalidOperationException();
        fixture.Source.History.ScopeHandler = (query, _) => Task.FromResult(
            new PersonalTradingJournal.Application.DailyReview.Coaching.HistoricalCoachingAccountPage(
                [new(OtherId, "Old account")], 1, query.Page, query.PageSize));
        fixture.Source.History.Items.Add(Saved(new DailyReviewEvidence(new(Day, OtherId), [], [Journal(OtherId, "Old account", Day)])));
        var journal = await fixture.OpenAsync();
        await journal.ExpandDayReviewAsync();
        var day = fixture.DayReview;
        Assert.NotNull(day.CurrentError);
        day.ToggleReportsCommand.Execute(null);
        Assert.True(day.CanChooseHistoricalReports);
        day.ReportAccount = day.ReportAccounts.Single(a => a.Id == OtherId);
        await day.LoadTask;
        Assert.Null(day.SelectedAccount.Id);
        Assert.Null(journal.SelectedAccount.Id);
        Assert.Equal(OtherId, day.ReportAccount.Id);
        await day.OpenAnalysisCommand.ExecuteAsync(Assert.Single(day.Analyses));
        Assert.NotNull(day.Snapshot);
        journal.SelectedDate = Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
        Assert.Null(day.Snapshot);
        await journal.DayReviewTask;
        await journal.LoadTask;
        Assert.Null(day.ReportAccount.Id);
        Assert.Empty(day.Analyses);
        journal.Deactivate();
    }

    private sealed class RuleDialog : IRuleAssessmentDialog
    {
        public TradingRuleAssessmentTarget? Target { get; private set; }
        public void ShowTarget(TradingRuleAssessmentTarget target) => Target = target;
        public void ShowRuleHistory(Guid ruleId) => throw new NotSupportedException();
    }

    private sealed class Fixture
    {
        public ReviewFixture Source { get; } = new();
        public RuleDialog Rules { get; } = new();
        public ManualReviewWorkspaceTests.Store Store { get; } = new();
        public DailyReviewViewModel DayReview { get; private set; } = null!;

        public async Task<JournalViewModel> OpenAsync()
        {
            DayReview = new(Source.Reader, Source.History, Source.Accounts, Source.Dialogs, TimeProvider.System,
                manualReviews: Store, clipboard: new ManualReviewWorkspaceTests.Clip(), ruleAssessments: Rules);
            var history = new JournalHistoryTestReader();
            var journal = new JournalViewModel(new HistoryRepositoryProbe(history), Source.Accounts, Source.Dialogs,
                new(new FakeTradingCalendarDayReader(), Source.Accounts), historyReader: history);
            journal.AttachDayReview(DayReview);
            Assert.True(journal.TryOpenScope(Day, null, "All accounts"));
            await journal.ActivateAsync();
            return journal;
        }
    }
}
