using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.Journals;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Tests.Trades;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.Rules;
using PersonalTradingJournal.Desktop.Views.DailyReview;
using PersonalTradingJournal.Desktop.Views.Rules;
using PersonalTradingJournal.Desktop.Views.Trades;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Rules;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Rules;

public sealed partial class RulesViewTests
{
    [Fact]
    public async Task BoundCatalogWidthsAndAssessmentsReachPeriodReview()
    {
        const string host = "PTJ_RULES_WORKFLOW_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(RulesViewTests), "rules-workflow", host,
                TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(30),
                testCaseFilter: $"FullyQualifiedName={typeof(RulesViewTests).FullName}.{nameof(BoundCatalogWidthsAndAssessmentsReachPeriodReview)}");
            return;
        }

        await using var database = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var services = database.Provider;
        var close = new DateTimeOffset(2026, 10, 4, 16, 0, 0, TimeSpan.Zero);
        var day = DateOnly.FromDateTime(close.UtcDateTime);
        var account = new TradingAccount("Rules test", TradingAccountType.Personal, null, null, "USD", 0m, close.AddDays(-1));
        await services.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        var instrument = new Instrument("RUL", "Rules test", AssetClass.Futures, "CME", "USD", 1m, 1m, close.AddDays(-1));
        await services.GetRequiredService<IInstrumentStore>().AddAsync(instrument);
        var id = Guid.NewGuid();
        var trade = Trade.Rehydrate(id, account.Id, instrument.Id, new(1m, "USD"), null,
            [new TradeExecution(id, 1, close.AddHours(-1), ExecutionSide.Buy, 1m, 100m, null, null, "entry", "one", "RUL"),
             new TradeExecution(id, 2, close, ExecutionSide.Sell, 1m, 90m, null, null, "exit", "two", "RUL")], close, close);
        await services.GetRequiredService<ITradeStore>().AddAsync(trade);
        var item = Assert.Single((await services.GetRequiredService<ITradeListReader>().GetPageAsync(
            new(1, 10, TradeListSortColumn.OpenedAtUtc, TradeListSortDirection.Descending))).Items);
        var reader = new FakeTradeDetailReader();
        reader.EnqueueResult((await services.GetRequiredService<ITradeDetailReader>().GetByIdAsync(id))!);
        var store = services.GetRequiredService<ITradingRuleStore>();
        var writer = new WriteTradingRuleUseCase(store, TimeProvider.System);
        var ruleId = Guid.NewGuid();
        await writer.ExecuteAsync(new(ruleId, 0, TradingRuleAuthoringAction.Create, new("Review entry")));
        var dialogs = new FakeDialogService { ConfirmationResult = true };
        var assessments = services.GetRequiredService<ITradingRuleAssessmentStore>();
        var route = new AssessmentRoute();
        RuleAssessmentViewModel Create() => new(services.GetRequiredService<IManualRuleAssessmentReader>(),
            services.GetRequiredService<ITradingRuleReader>(), store, assessments,
            new(store, assessments, TimeProvider.System), dialogs, services.GetRequiredService<IAutomaticRuleChecks>(), writer);

        await CalendarStaTest.RunAsync(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var theme in new[] { "Dark", "Light" })
            {
                app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                foreach (int width in new[] { 360, 480, 1000 })
                foreach (int dpi in new[] { 96, 240 })
                    CheckCatalogLayout(theme, width, dpi);
            }

            app.Resources["UtcToTradingTimeConverter"] = new PersonalTradingJournal.Desktop.Converters.UtcToTradingTimeConverter();
            var trades = TradesViewModelTests.CreateViewModel(tradeDetailReader: reader, ruleAssessments: route);
            Await(trades.ShowTradeDetailCommand.ExecuteAsync(item));
            var tradesView = new TradesView { DataContext = trades };
            InvokeButton(tradesView, "AssessTrade");
            Assert.Equal(TradingRuleAssessmentTarget.ForTrade(id, account.Id), route.Target);
            var vm = Create();
            Await(vm.OpenAsync(route.Target));
            var view = new RuleAssessmentView { DataContext = vm };
            InvokeButton(view, "EditCheck");
            Assert.True(vm.IsEditingCheck);
            ((ComboBox)view.FindName("Metric")).SetCurrentValue(ComboBox.SelectedIndexProperty, 1);
            ((ComboBox)view.FindName("Basis")).SetCurrentValue(ComboBox.SelectedIndexProperty, 1);
            ((TextBox)view.FindName("Currency")).SetCurrentValue(TextBox.TextProperty, "usd");
            ((TextBox)view.FindName("Limit")).SetCurrentValue(TextBox.TextProperty, "1,000");
            Flush();
            var preview = (TextBlock)view.FindName("LimitPreview");
            Assert.Contains("Ambiguous", preview.Text);
            Assert.Contains("Maximum loss 1 USD", preview.Text);
            ((TextBox)view.FindName("Limit")).SetCurrentValue(TextBox.TextProperty, "5,5");
            Flush();
            Assert.Equal("Maximum loss 5.5 USD", preview.Text);
            Await(vm.SaveCheckCommand.ExecuteAsync(null));
            Assert.Equal(new AutomaticRuleCriterion(RuleProfitBasis.Gross, 5.5m, "USD"),
                vm.SelectedRule!.Details.Revision.Definition.AutomaticCriterion);
            Assert.Empty(vm.History);
            InvokeButton(view, "RunChecks");
            Await(vm.RunChecksCommand.ExecutionTask!);
            Assert.Equal(TradingRuleAssessmentOutcome.ConfirmedViolation, Assert.Single(vm.History).Details.Assessment.Outcome);
            InvokeButton(view, "RunChecks");
            Await(vm.RunChecksCommand.ExecutionTask!);
            Assert.Single(vm.History);
            vm.Explanation = "Cannot establish context";
            InvokeButton(view, "SaveAssessment");
            Await(vm.SaveCommand.ExecutionTask!);
            Assert.Equal(2, vm.History.Count);
            Assert.Equal(TradingRuleAssessmentSource.Manual, vm.Latest!.Details.Assessment.Source);
            vm.Deactivate();

            var daily = new DailyReviewViewModel(services.GetRequiredService<IDailyReviewEvidenceReader>(),
                services.GetRequiredService<ICoachingAnalysisRepository>(), services.GetRequiredService<ITradingAccountReader>(),
                dialogs, TimeProvider.System, ruleAssessments: route) { SelectedDate = day.ToDateTime(TimeOnly.MinValue) };
            Await(daily.ActivateAsync());
            var dailyView = new DailyReviewView { DataContext = daily };
            InvokeButton(dailyView, "AssessDay");
            Assert.Equal(TradingRuleAssessmentTarget.ForNewYorkDay(day, TradingRuleAccountScope.AllAccounts), route.Target);
            daily.SelectedAccount = daily.Accounts.Single(a => a.Id == account.Id);
            Await(daily.LoadTask);
            InvokeButton(dailyView, "AssessDay");
            Assert.Equal(TradingRuleAssessmentTarget.ForNewYorkDay(day, TradingRuleAccountScope.ForAccount(account.Id)), route.Target);
            var dayVm = Create();
            Await(dayVm.OpenAsync(route.Target));
            dayVm.EditCheckCommand.Execute(null);
            dayVm.CheckMetric = RuleCheckCapability.ClosedDayLoss;
            dayVm.CheckBasis = RuleProfitBasis.StrictNet;
            Await(dayVm.SaveCheckCommand.ExecuteAsync(null));
            Await(dayVm.RunChecksCommand.ExecuteAsync(null));
            Assert.Equal(TradingRuleAssessmentOutcome.CannotEvaluate, Assert.Single(dayVm.History).Details.Assessment.Outcome);
            dayVm.Deactivate();
            daily.Deactivate(false);
        }, shutdownDispatcher: false);

        var snapshot = await services.GetRequiredService<IPeriodReviewEvidenceReader>().ReadAsync(new(ReviewPeriodKind.Week, day, account.Id));
        var summaries = PeriodReviewPatternsCalculator.Calculate(snapshot.Evidence!).Patterns!.Rules;
        Assert.Contains(summaries, s => s.Rule.RuleId == ruleId && s.TargetKind == TradingRuleTargetKind.Trade &&
            s.LatestManual == 1 && s.CannotEvaluate == 1 && s.Scope.AccountId == account.Id);
        Assert.Contains(summaries, s => s.Rule.RuleId == ruleId && s.TargetKind == TradingRuleTargetKind.NewYorkDay &&
            s.LatestAutomatic == 1 && s.CannotEvaluate == 1 && s.Scope.AccountId == account.Id);
    }

    private static void InvokeButton(FrameworkElement view, string name)
    {
        view.Measure(new Size(1000, 800));
        view.Arrange(new Rect(0, 0, 1000, 800));
        view.UpdateLayout();
        Flush();
        var button = Assert.IsType<Button>(view.FindName(name));
        Assert.True(button.IsEnabled, name);
        Assert.Equal(Visibility.Visible, button.Visibility);
        button.Command.Execute(button.CommandParameter);
    }

    private static void CheckCatalogLayout(string theme, int width, int dpi)
    {
        var f = new RulesFixture(titles: new TitleMemoryStore());
        f.Data.Rows.Add(TradingRuleRevision.Create(Guid.NewGuid(), new("Запиши причината за вход",
            "Опиши кои условия от плана са изпълнени и какво би променил."), DateTimeOffset.UtcNow));
        Await(f.Vm.ActivateAsync());
        var view = new RulesView { DataContext = f.Vm };
        VisualTreeHelper.SetRootDpi(view, new DpiScale(dpi / 96d, dpi / 96d));
        view.Measure(new Size(width, 600));
        view.Arrange(new Rect(0, 0, width, 600));
        view.UpdateLayout();
        var text = Find<ScrollViewer>(view, "RuleTextScroller");
        Assert.True(text.ActualWidth >= 200, $"Text width {text.ActualWidth} at {width}/{dpi}");
        Assert.Same(f.Vm.SaveCommand, ((KeyBinding)view.InputBindings[0]).Command);
        Render(view, theme, width, dpi, "responsive");
        f.Vm.ModifyTitleCommand.Execute(null);
        view.UpdateLayout();
        Assert.Same(f.Vm.SaveTitleCommand, ((KeyBinding)view.InputBindings[0]).Command);
        f.Vm.Deactivate();
    }

    private sealed class AssessmentRoute : IRuleAssessmentDialog
    {
        public TradingRuleAssessmentTarget? Target { get; private set; }
        public void ShowTarget(TradingRuleAssessmentTarget target) => Target = target;
        public void ShowRuleHistory(Guid ruleId) => throw new NotSupportedException();
    }
}
