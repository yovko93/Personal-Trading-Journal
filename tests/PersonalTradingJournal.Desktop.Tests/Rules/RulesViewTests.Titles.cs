using System.Windows.Threading;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using PersonalTradingJournal.Desktop.ViewModels.Rules;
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
            var previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                foreach (string theme in new[] { "Light", "Dark" })
                foreach (var size in new[] { (Width: 1000, Dpi: 96), (Width: 360, Dpi: 240) })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    var clock = new FeedbackClock();
                    var f = new RulesFixture(clock, new TitleMemoryStore()); Await(f.Vm.ActivateAsync());
                    f.Vm.ModifyTitleCommand.Execute(null); f.Vm.TitleName = "A centered title that wraps naturally at narrow widths";
                    Await(f.Vm.SaveTitleCommand.ExecuteAsync(null));
                    f.Vm.ModifyTitleCommand.Execute(null); f.Vm.TitleName = "Second title"; Await(f.Vm.SaveTitleCommand.ExecuteAsync(null));
                    f.Vm.CloseTitlesCommand.Execute(null);
                    f.Vm.Deactivate(); Await(f.Vm.ActivateAsync());
                    var view = new RulesView { DataContext = f.Vm, Width = size.Width, Height = 800 };
                    view.Measure(new(size.Width, 800)); view.Arrange(new(0,0,size.Width,800)); view.UpdateLayout();
                    VisualTreeHelper.SetRootDpi(view, new DpiScale(size.Dpi/96d, size.Dpi/96d)); view.UpdateLayout();
                    Assert.Null(view.FindName("RulesMotto"));
                    var titles = Descendants((ItemsControl)view.FindName("RuleTitles")).OfType<TextBlock>().ToArray();
                    var feedback = (Border)view.FindName("FeedbackBox");
                    var grid = (Grid)feedback.Parent;
                    var titleList = (ItemsControl)view.FindName("RuleTitles");
                    var toolbar = (WrapPanel)view.FindName("RulePageActions");
                    var content = (StackPanel)toolbar.Parent;
                    var toolbarBounds = toolbar.TransformToAncestor(content).TransformBounds(new Rect(toolbar.RenderSize));
                    Assert.Equal(content.ActualWidth, toolbarBounds.Right, 2);
                    Assert.False(f.Vm.HasMessage); Assert.Equal(Visibility.Collapsed, feedback.Visibility);
                    Assert.Equal(0, grid.RowDefinitions[0].ActualHeight);
                    Assert.InRange(toolbar.TranslatePoint(new Point(), view).Y, 0, 1);
                    Render(view, theme, size.Width, size.Dpi, "feedback-hidden");
                    Await(f.Vm.RefreshCommand.ExecuteAsync(null)); view.UpdateLayout();
                    Assert.Equal(Visibility.Visible, feedback.Visibility);
                    Assert.True(grid.RowDefinitions[0].ActualHeight >= 86);
                    Assert.Equal(grid.RowDefinitions[0].ActualHeight, toolbar.TranslatePoint(new Point(), view).Y, 3);
                    Render(view, theme, size.Width, size.Dpi, "feedback-visible");
                    clock.Advance(5); Await(f.Vm.FeedbackExpiryTask); view.UpdateLayout();
                    Assert.Equal(0, grid.RowDefinitions[0].ActualHeight);
                    Assert.InRange(toolbar.TranslatePoint(new Point(), view).Y, 0, 1);
                    // Refresh replaces the immutable title snapshot and its item containers.
                    titles = Descendants(titleList).OfType<TextBlock>().ToArray();
                    Assert.Equal(f.Vm.Titles.Select(t => t.Name), titles.Select(t => t.Text));
                    Assert.Equal(2, titles.Length); Assert.All(titles, t => { Assert.Equal(TextAlignment.Center, t.TextAlignment); Assert.Equal(24, t.FontSize); Assert.True(t.ActualWidth <= size.Width); });
                    Assert.True(titles[0].TranslatePoint(new Point(), view).Y < titles[1].TranslatePoint(new Point(), view).Y);
                    double titleGap = titles[1].TranslatePoint(new Point(), titleList).Y - titles[0].TranslatePoint(new Point(0, titles[0].ActualHeight), titleList).Y;
                    Assert.Equal(8, titleGap, 3);
                    Assert.Equal(0, titles[0].TranslatePoint(new Point(), titleList).Y, 3);
                    Assert.Equal(titleList.ActualHeight, titles[1].TranslatePoint(new Point(0, titles[1].ActualHeight), titleList).Y, 3);
                    var create = (Button)view.FindName("CreateRule");
                    Assert.Equal(6 + toolbar.TranslatePoint(new Point(0, toolbar.ActualHeight), view).Y, titleList.TranslatePoint(new Point(), view).Y, 3);
                    var empty = new RulesView { DataContext = new RulesFixture(clock, new TitleMemoryStore()).Vm };
                    empty.Measure(new(size.Width, 800)); empty.Arrange(new(0, 0, size.Width, 800)); empty.UpdateLayout();
                    Assert.Equal(new Thickness(0), ((ItemsControl)empty.FindName("RuleTitles")).Margin);
                    var modify = (Button)view.FindName("ModifyTitle");
                    Assert.True(modify.TranslatePoint(new Point(), view).Y < create.TranslatePoint(new Point(), view).Y ||
                        modify.TranslatePoint(new Point(), view).X >= create.TranslatePoint(new Point(create.ActualWidth, 0), view).X);
                    Assert.All(toolbar.Children.OfType<Button>(), b =>
                        Assert.InRange(b.TranslatePoint(new Point(b.ActualWidth, 0), view).X, 0, size.Width));
                    f.Vm.ModifyTitleCommand.Execute(null); view.UpdateLayout();
                    var editor = (Border)view.FindName("TitleEditor");
                    var field = (TextBox)view.FindName("TitleNameField");
                    Assert.Equal(100, field.MaxLength);
                    var saveTitle = Descendants(editor).OfType<Button>().Single(b => Equals(b.Content, "Save title"));
                    var cancelTitle = Descendants(editor).OfType<Button>().Single(b => Equals(b.Content, "Cancel"));
                    // Rule form isn't instantiated until opened; compare its established eight-DIP action gap below.
                    Assert.Equal(new Thickness(0, 0, 8, 8), saveTitle.Margin);
                    Assert.Equal(saveTitle.Margin, cancelTitle.Margin);
                    Assert.Same(app.Resources["PtjJournalSaveButtonStyle"], saveTitle.Style);
                    Assert.Same(app.Resources["PtjCancelButtonStyle"], cancelTitle.Style);
                    Assert.InRange(cancelTitle.TranslatePoint(new Point(), editor).X - saveTitle.TranslatePoint(new Point(saveTitle.ActualWidth, 0), editor).X, 8, 8.01);
                    var titleRows = Descendants(editor).OfType<Grid>().Where(g => g.DataContext is PersonalTradingJournal.Application.Rules.RuleTitle && g.Children.OfType<Button>().Count() == 2).ToArray();
                    Assert.Equal(2, titleRows.Length);
                    foreach (var row in titleRows)
                    {
                        var edit = row.Children.OfType<Button>().Single(b => Equals(b.Content, "Edit"));
                        var delete = row.Children.OfType<Button>().Single(b => Equals(b.Content, "Delete"));
                        Assert.InRange(delete.TranslatePoint(new Point(), row).X - edit.TranslatePoint(new Point(edit.ActualWidth, 0), row).X, 6, 6.01);
                        Assert.Equal(edit.TranslatePoint(new Point(), row).Y, delete.TranslatePoint(new Point(), row).Y, 3);
                        Assert.InRange(delete.TranslatePoint(new Point(delete.ActualWidth, 0), view).X, 0, size.Width);
                    }
                    Assert.Single(Descendants((Border)view.FindName("TitleEditor")).OfType<TextBox>());
                    Render(view, theme, size.Width, size.Dpi, "title-editor");
                    f.Vm.CloseTitlesCommand.Execute(null);
                    f.Vm.CreateCommand.Execute(null); view.UpdateLayout();
                    var cancel = Find<Button>(view, "CancelRule");
                    Assert.Equal(Visibility.Visible, cancel.Visibility); Assert.True(cancel.IsEnabled);
                    Assert.Same(app.Resources["PtjCancelButtonStyle"], cancel.Style);
                    Assert.Equal(Find<Button>(view, "SaveRule").Margin, saveTitle.Margin);
                    Render(view, theme, size.Width, size.Dpi, "create-cancel");
                    f.Dialogs.ConfirmationResult = true; f.Vm.Fields[0].Text = "Discard";
                    cancel.Command.Execute(null); view.UpdateLayout(); Assert.False(f.Vm.IsEditing); Assert.Empty(f.Data.Rows);
                    Render(view, theme, size.Width, size.Dpi, "titles");
                    // A loaded WPF surface verifies logical focus without foreground activation or native input.
                    FocusManager.SetIsFocusScope(view, true);
                    var window = new Window { Content = view, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000, SizeToContent = SizeToContent.WidthAndHeight };
                    try
                    {
                        window.Show(); Flush();
                        f.Vm.ModifyTitleCommand.Execute(null); Flush();
                        FocusManager.SetFocusedElement(view, field);
                        f.Vm.TitleName = new string('x', 101);
                        Await(f.Vm.SaveTitleCommand.ExecuteAsync(null)); Flush();
                        Assert.True(f.Vm.IsTitleEditorOpen); Assert.Equal(Visibility.Visible, editor.Visibility);
                        Assert.Equal(new string('x', 101), field.Text); // MaxLength must not truncate bound legacy/programmatic text.
                        Assert.Same(field, FocusManager.GetFocusedElement(view));
                        f.Vm.TitleName = "New title"; Await(f.Vm.SaveTitleCommand.ExecuteAsync(null)); Flush();
                        Assert.False(f.Vm.IsTitleEditorOpen); Assert.Equal(Visibility.Collapsed, editor.Visibility);
                        Assert.Same(modify, FocusManager.GetFocusedElement(view));
                        Assert.Equal("Title saved.", f.Vm.Message);
                        f.Vm.EditTitleCommand.Execute(f.Vm.Titles[0]); Flush();
                        Assert.True(f.Vm.IsTitleEditorOpen); FocusManager.SetFocusedElement(view, field);
                        f.Vm.TitleName = "Edited title"; Await(f.Vm.SaveTitleCommand.ExecuteAsync(null)); Flush();
                        Assert.False(f.Vm.IsTitleEditorOpen); Assert.Same(modify, FocusManager.GetFocusedElement(view));
                    }
                    finally { window.Close(); f.Vm.Deactivate(); }
                }
            }
            finally { app.Shutdown(); SynchronizationContext.SetSynchronizationContext(previousContext); }
        });
    }
}
