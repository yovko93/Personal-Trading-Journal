using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;

namespace PersonalTradingJournal.Desktop.Tests.Rules;

public sealed class ManualAssessmentEntryTests
{
    [Fact]
    public void DayAssessmentCommandsAreRetiredWhileCatalogHistoryRemains()
    {
        Assert.Null(typeof(CalendarViewModel).GetProperty("AssessDayRulesCommand"));
        Assert.Null(typeof(DailyReviewViewModel).GetProperty("AssessDayCommand"));
        Assert.Null(typeof(PersonalTradingJournal.Desktop.ViewModels.Trades.TradesViewModel).GetProperty("AssessRulesCommand"));
        Assert.NotNull(typeof(IRuleAssessmentDialog).GetMethod("ShowRuleHistory"));
    }
}
