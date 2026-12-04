using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Views.Rules;
namespace PersonalTradingJournal.Desktop.Tests.Rules;
public sealed partial class RulesViewTests
{
    [Fact]
    public async Task CompiledTitlesAndVisibleCreateCancelInBothThemesAndNarrowDpi()
    {
        const string host = "PTJ_RULE_TITLES_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(RulesViewTests), "rules-titles", host,
                TimeSpan.FromSeconds(90), caseHangTimeout: TimeSpan.FromSeconds(30),
                testCaseFilter: $"FullyQualifiedName={typeof(RulesViewTests).FullName}.{nameof(CompiledTitlesAndVisibleCreateCancelInBothThemesAndNarrowDpi)}"); return;
        }
        await CalendarStaTest.RunAsync(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                foreach (string theme in new[] { "Light", "Dark" })
                foreach (var size in new[] { (Width: 1000, Dpi: 96), (Width: 360, Dpi: 240) })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    var f = new RulesFixture(titles: new TitleMemoryStore()); Await(f.Vm.ActivateAsync());
                    f.Vm.ModifyTitleCommand.Execute(null); f.Vm.TitleName = "A centered title that wraps naturally at narrow widths";
                    Await(f.Vm.SaveTitleCommand.ExecuteAsync(null));
                    f.Vm.TitleName = "Second title"; Await(f.Vm.SaveTitleCommand.ExecuteAsync(null));
                    f.Vm.CloseTitlesCommand.Execute(null);
                    var view = new RulesView { DataContext = f.Vm, Width = size.Width, Height = 800 };
                    view.Measure(new(size.Width, 800)); view.Arrange(new(0,0,size.Width,800)); view.UpdateLayout();
                    VisualTreeHelper.SetRootDpi(view, new DpiScale(size.Dpi/96d, size.Dpi/96d)); view.UpdateLayout();
                    Assert.Null(view.FindName("RulesMotto"));
                    var titles = Descendants((ItemsControl)view.FindName("RuleTitles")).OfType<TextBlock>().ToArray();
                    Assert.Equal(2, titles.Length); Assert.All(titles, t => { Assert.Equal(TextAlignment.Center, t.TextAlignment); Assert.Equal(24, t.FontSize); Assert.True(t.ActualWidth <= size.Width); });
                    Assert.True(titles[0].TranslatePoint(new Point(), view).Y < titles[1].TranslatePoint(new Point(), view).Y);
                    var create = (Button)view.FindName("CreateRule"); var modify = (Button)view.FindName("ModifyTitle");
                    Assert.True(modify.TranslatePoint(new Point(), view).X >= create.TranslatePoint(new Point(), view).X);
                    f.Vm.ModifyTitleCommand.Execute(null); view.UpdateLayout();
                    Assert.Single(Descendants((Border)view.FindName("TitleEditor")).OfType<TextBox>());
                    Render(view, theme, size.Width, size.Dpi, "title-editor");
                    f.Vm.CloseTitlesCommand.Execute(null);
                    f.Vm.CreateCommand.Execute(null); view.UpdateLayout();
                    var cancel = Find<Button>(view, "CancelRule");
                    Assert.Equal(Visibility.Visible, cancel.Visibility); Assert.True(cancel.IsEnabled);
                    Assert.Same(app.Resources["PtjCancelButtonStyle"], cancel.Style);
                    Render(view, theme, size.Width, size.Dpi, "create-cancel");
                    f.Dialogs.ConfirmationResult = true; f.Vm.Fields[0].Text = "Discard";
                    cancel.Command.Execute(null); view.UpdateLayout(); Assert.False(f.Vm.IsEditing); Assert.Empty(f.Data.Rows);
                    Render(view, theme, size.Width, size.Dpi, "titles"); f.Vm.Deactivate();
                }
            }
            finally { app.Shutdown(); }
        });
    }
}
