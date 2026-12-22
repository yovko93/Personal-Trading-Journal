using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.Setups;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Mistakes;

namespace PersonalTradingJournal.Desktop.Tests.Mistakes;

public sealed class MistakesWorkspaceViewTests
{
    [Fact]
    public async Task BoundColumnsMenusCancelAndDetailsAcrossThemesAndDpi()
    {
        const string host = "PTJ_MISTAKES_LAYOUT_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(MistakesWorkspaceViewTests), "mistakes-layout", host,
                TimeSpan.FromSeconds(60), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }
        await CalendarStaTest.RunAsync(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                foreach (string theme in new[] { "Light", "Dark" })
                foreach (var (width, dpi) in new[] { (1000, 96), (460, 240) })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    var now = DateTimeOffset.UnixEpoch;
                    TradingMistakeListItem[] catalog = [
                        new(Guid.NewGuid(), "Early entry", "First explanation line.\nSecond explanation line.\n" + string.Join(" ", Enumerable.Repeat("Full retained description", 70)), true, now, now) { TradeCount = 2 },
                        new(Guid.NewGuid(), "Late exit", null, false, now, now)];
                    var reader = new FakeTradingMistakeReader();
                    reader.EnqueueResult(catalog);
                    var store = new FakeTradingMistakeStore();
                    var vm = TradingMistakesViewModelTests.Create(reader, store);
                    vm.OpenTrades = _ => Task.CompletedTask;
                    vm.EnsureLoadedAsync().GetAwaiter().GetResult();
                    var view = new TradingMistakesView { DataContext = vm, Background = (Brush)app.Resources["PtjBackgroundBrush"] };
                    VisualTreeHelper.SetRootDpi(view, new DpiScale(dpi / 96d, dpi / 96d));
                    void Layout()
                    {
                        view.Measure(new Size(width, 740));
                        view.Arrange(new Rect(0, 0, width, 740));
                        view.UpdateLayout();
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
                        view.UpdateLayout();
                    }
                    Layout();
                    var refresh = SetupExampleViewTests.Children(view).OfType<Button>().Single(b => Equals(b.Content, "Refresh") && ReferenceEquals(b.Command, vm.RefreshCommand));
                    var primary = ((Grid)refresh.Parent).Children.OfType<Button>().Single(b => Equals(b.Content, "New Mistake"));
                    Assert.Equal(refresh.TranslatePoint(new Point(), view).Y, primary.TranslatePoint(new Point(), view).Y, 2);
                    Assert.InRange(refresh.TranslatePoint(new Point(), view).X - primary.TranslatePoint(new Point(primary.ActualWidth, 0), view).X, 7.5, 8.5);
                    Assert.Equal(((Grid)refresh.Parent).ActualWidth, refresh.TranslatePoint(new Point(refresh.ActualWidth, 0), (Grid)refresh.Parent).X, 2);
                    Assert.DoesNotContain(SetupExampleViewTests.Children(view).OfType<TextBlock>(), t => t.Text.StartsWith("Reusable process and execution mistakes", StringComparison.Ordinal));
                    var headers = (Grid)view.FindName("MistakeHeaders");
                    var scroll = (ScrollViewer)view.FindName("MistakeTableScroll");
                    Assert.Equal(new[] { "Name", "Description", "Actions" },
                        headers.Children.OfType<TextBlock>().Select(t => t.Text));
                    Assert.Equal(0, scroll.ScrollableWidth);
                    bool compact = width < 680;
                    Assert.Equal(compact, view.Compact);
                    Assert.Equal(compact ? Visibility.Collapsed : Visibility.Visible, headers.Visibility);
                    var descriptionHeader = headers.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 1);
                    if (!compact)
                    {
                        Assert.Equal(168, headers.ColumnDefinitions[0].ActualWidth);
                        Assert.InRange(descriptionHeader.TranslatePoint(new(), scroll).X, 200, 202);
                    }
                    Render("list");
                    scroll.ScrollToRightEnd(); Layout(); Render("actions");
                    var rows = SetupExampleViewTests.Children(view).OfType<Grid>().Where(g => g.Name == "MistakeRow").ToArray();
                    Assert.Equal(2, rows.Length);
                    foreach (var row in rows)
                    {
                        for (int column = 0; !compact && column < 3; column++)
                        {
                            Assert.Equal(headers.ColumnDefinitions[column].ActualWidth, row.ColumnDefinitions[column].ActualWidth, 1);
                            Assert.InRange(Math.Abs(headers.TranslatePoint(new(headers.ColumnDefinitions[column].Offset, 0), scroll).X -
                                row.TranslatePoint(new(row.ColumnDefinitions[column].Offset, 0), scroll).X), 0, 1);
                        }
                        var description = row.Children.OfType<TextBlock>().Single(t => t.Name == "MistakeDescription");
                        Assert.Equal(compact ? 1 : 0, Grid.GetRow(description));
                        Assert.Equal(compact ? 2 : 0, Grid.GetRow(row.Children.OfType<StackPanel>().Single(c => c.Name == "ActionsCell")));
                        Assert.Equal(60, description.ActualHeight); Assert.Equal(20, description.LineHeight);
                        Assert.Equal(TextWrapping.Wrap, description.TextWrapping); Assert.Equal(TextTrimming.CharacterEllipsis, description.TextTrimming);
                        var source = ((TradingMistakeListItem)row.DataContext).Description ?? "—";
                        Assert.Equal(source, description.Text); Assert.Equal(source, description.ToolTip);
                        Assert.Equal(source, new TextBlockAutomationPeer(description).GetName());
                        if (((TradingMistakeListItem)row.DataContext).Description is not null)
                        {
                            var runs = Glyphs(VisualTreeHelper.GetDrawing(description)!).ToArray();
                            Assert.Equal(3, runs.Select(g => Math.Round(g.BaselineOrigin.Y, 2)).Distinct().Count());
                            Assert.Contains(runs, g => g.GlyphTypeface.CharacterToGlyphMap.TryGetValue(0x2026, out var glyph) && g.GlyphIndices.Contains(glyph));
                        }
                        if (!compact)
                        {
                            var heading = headers.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 2);
                            double rowCenter = row.TranslatePoint(new(row.ColumnDefinitions[2].Offset + row.ColumnDefinitions[2].ActualWidth / 2, 0), scroll).X;
                            Assert.InRange(Math.Abs(heading.TranslatePoint(new(heading.ActualWidth / 2, 0), scroll).X - rowCenter), 0, 1);
                            foreach (int column in new[] { 0, 1 })
                            {
                                FrameworkElement cell = column == 1 ? description : row.Children.OfType<StackPanel>().Single(c => c.Name == "NameCell");
                                var label = headers.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == column);
                                Assert.InRange(Math.Abs(cell.TranslatePoint(new(), scroll).X - label.TranslatePoint(new(), scroll).X), 0, 1);
                            }
                        }
                        var buttons = SetupExampleViewTests.Children(row).OfType<Button>().ToArray();
                        Assert.Equal(2, buttons.Length);
                        Assert.Same(vm.ViewCommand, buttons[0].Command);
                        var item = (TradingMistakeListItem)row.DataContext;
                        Assert.Equal(item.Id, buttons[0].CommandParameter);
                        Assert.All(buttons, b => Assert.Contains(item.Name, AutomationProperties.GetName(b)));
                        var more = buttons[1];
                        Assert.True(more.Focusable);
                        Assert.True(PersonalTradingJournal.Desktop.Interactions.EntityActionMenu.GetOpensContextMenu(more));
                        Assert.InRange(more.TranslatePoint(new(more.ActualWidth, 0), scroll).X, 0, scroll.ViewportWidth + 1);
                        var menu = more.ContextMenu;
                        menu.PlacementTarget = more;
                        menu.Measure(new Size(260, 300)); menu.Arrange(new Rect(menu.DesiredSize)); menu.UpdateLayout();
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
                        Assert.Equal(new[] { "Edit", "Delete" }, menu.Items.OfType<MenuItem>().Select(m => m.Header));
                        var edit = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Edit"));
                        Assert.Same(vm.EditCommand, edit.Command);
                        Assert.Equal(item.Id, edit.CommandParameter);
                        Assert.True(edit.Focusable && edit.Command.CanExecute(edit.CommandParameter));
                        var delete = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Delete"));
                        Assert.Same(vm.DeleteCommand, delete.Command);
                        Assert.Equal(item.Id, delete.CommandParameter);
                        Assert.True(delete.IsEnabled);
                        reader.DetailsToReturn = item.ToDetails();
                        vm.EditCommand.ExecuteAsync(edit.CommandParameter).GetAwaiter().GetResult();
                        Assert.Equal(item.Id, reader.RequestedId);
                        vm.EditNameText = "Draft";
                        vm.CancelEditCommand.Execute(null); Layout();
                        Assert.Equal(Visibility.Collapsed, ((Border)view.FindName("MistakeDetails")).Visibility);
                        Assert.Equal(Visibility.Collapsed, ((Border)view.FindName("MistakeEditor")).Visibility);
                        Assert.Null(vm.SelectedTradingMistake);
                    }
                    reader.DetailsToReturn = catalog[0].ToDetails();
                    vm.ViewCommand.ExecuteAsync(catalog[0].Id).GetAwaiter().GetResult(); Layout();
                    var details = (Border)view.FindName("MistakeDetails");
                    Assert.Equal(Visibility.Visible, details.Visibility);
                    var trades = (Button)view.FindName("ViewTrades");
                    Assert.Equal("View trades (2)", trades.Content);
                    Assert.True(trades.IsEnabled);
                    var actions = ((WrapPanel)trades.Parent).Children.OfType<Button>().ToArray();
                    Assert.Equal(4, actions.Length);
                    Assert.True(trades.ActualHeight >= 36);
                    Assert.All(actions, button => Assert.Equal(trades.ActualHeight, button.ActualHeight, 2));
                    Assert.Equal(2, SetupExampleViewTests.Children(details).OfType<Separator>().Count());
                    Assert.Contains(SetupExampleViewTests.Children(details).OfType<TextBlock>(), t => t.Text == catalog[0].Description);
                    Assert.DoesNotContain(SetupExampleViewTests.Children(view).OfType<TextBlock>(), t => t.Text is "Status" or "Active" or "Inactive");
                    var moreButton = actions.Single(b => b.ContextMenu is not null);
                    var detailsMenu = moreButton.ContextMenu!;
                    detailsMenu.PlacementTarget = moreButton;
                    detailsMenu.Measure(new Size(260, 300));
                    detailsMenu.Arrange(new Rect(detailsMenu.DesiredSize));
                    Layout();
                    var detailsDelete = Assert.Single(detailsMenu.Items.OfType<MenuItem>());
                    Assert.Equal("Delete", detailsDelete.Header);
                    Assert.Equal(catalog[0].Id, detailsDelete.CommandParameter);
                    Assert.True(detailsDelete.IsEnabled);
                    Render("details");
                    vm.EditCommand.ExecuteAsync(catalog[0].Id).GetAwaiter().GetResult(); Layout();
                    vm.EditDescriptionText = "Discard";
                    vm.CancelEditCommand.Execute(null); Layout();
                    Assert.Equal(Visibility.Collapsed, details.Visibility);
                    Assert.Equal(Visibility.Collapsed, ((Border)view.FindName("MistakeEditor")).Visibility);
                    Assert.Equal(0, store.UpdateCalls);
                    Assert.Equal("Early entry", vm.TradingMistakes[0].Name);

                    // Drive the bound controls after layout so stale PropertyChanged names cannot pass.
                    void CheckText(string control, string? expected)
                    {
                        Layout();
                        var label = (TextBlock)view.FindName(control);
                        Assert.Equal(expected ?? "", label.Text);
                        Assert.Equal(expected is null ? Visibility.Collapsed : Visibility.Visible, label.Visibility);
                    }
                    vm.ShowCreateCommand.Execute(null);
                    vm.NameText = new string('a', 129);
                    vm.CreateCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    CheckText("ValidationError", vm.ValidationErrorMessage);
                    Assert.Contains("128", vm.ValidationErrorMessage);
                    Assert.Equal(vm.NameText, ((TextBox)view.FindName("MistakeNameInput")).Text);
                    vm.NameText = "Valid";
                    CheckText("ValidationError", null);
                    store.AddException = new IOException();
                    vm.CreateCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    CheckText("SaveError", "Trading mistake could not be created.");
                    vm.CancelCreateCommand.Execute(null);
                    CheckText("SaveError", null);
                    vm.EditCommand.ExecuteAsync(catalog[0].Id).GetAwaiter().GetResult();
                    vm.EditDescriptionText = new string('b', 2001);
                    vm.SaveChangesCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    CheckText("EditError", vm.EditErrorMessage);
                    Assert.Contains("2000", vm.EditErrorMessage);
                    vm.CancelEditCommand.Execute(null);
                    CheckText("EditError", null);
                    reader.DetailsException = new IOException();
                    vm.ViewCommand.ExecuteAsync(catalog[0].Id).GetAwaiter().GetResult();
                    CheckText("ActionError", "Trading mistake details could not be loaded.");
                    vm.ShowCreateCommand.Execute(null);
                    CheckText("ActionError", null);
                    store.AddException = null;
                    reader.EnqueueException(new IOException());
                    vm.NameText = "Valid";
                    vm.CreateCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    CheckText("Success", "Trading mistake created.");
                    CheckText("ListError", "Trading mistakes could not be loaded.");
                    reader.EnqueueResult(Enumerable.Range(1, 1000).Select(i =>
                        catalog[0] with { Id = Guid.NewGuid(), Name = $"Long entry {i} " + new string('x', 100) }).ToArray());
                    vm.RefreshCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    CheckText("ListError", null);
                    Assert.Equal(25, SetupExampleViewTests.Children(view).OfType<Grid>().Count(g => g.Name == "MistakeRow"));
                    var last = vm.VisibleRows[^1];
                    var page = (ScrollViewer)view.Content;
                    page.ScrollToEnd();
                    Layout();
                    Assert.True(page.VerticalOffset > 0);
                    reader.DetailsException = null;
                    reader.DetailsToReturn = last.ToDetails();
                    vm.EditCommand.ExecuteAsync(last.Id).GetAwaiter().GetResult();
                    CheckText("Success", null);
                    Assert.InRange(((Border)view.FindName("MistakeEditor")).TranslatePoint(new(), page).Y, 0, 200);
                    vm.CancelEditCommand.Execute(null);
                    Assert.Equal(last.Id, vm.ReturnRowId);

                    if (theme == "Light" && width == 1000)
                    {
                        var log = Path.Combine(Environment.GetEnvironmentVariable("PTJ_TEST_RESULTS_DIRECTORY")!, "mistakes-layout-times.log");
                        foreach (var count in new[] { 1, 10, 100, 1000 })
                        {
                            var sample = new FakeTradingMistakeReader();
                            sample.EnqueueResult(Enumerable.Range(1, count).Select(i =>
                                new TradingMistakeListItem(Guid.NewGuid(), $"Name {i}", "Sample entry", true, now, now)).ToArray());
                            var model = TradingMistakesViewModelTests.Create(sample);
                            model.EnsureLoadedAsync().GetAwaiter().GetResult();
                            var watch = System.Diagnostics.Stopwatch.StartNew();
                            var pageView = new TradingMistakesView { DataContext = model };
                            pageView.Measure(new Size(width, 740));
                            pageView.Arrange(new Rect(0, 0, width, 740));
                            pageView.UpdateLayout();
                            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
                            pageView.UpdateLayout();
                            watch.Stop();
                            var rendered = SetupExampleViewTests.Children(pageView).OfType<Grid>().Count(g => g.Name == "MistakeRow");
                            Assert.Equal(Math.Min(25, count), rendered);
                            File.AppendAllText(log, $"Records={count}, rows={rendered}, layout={watch.ElapsedMilliseconds} ms{Environment.NewLine}");
                        }
                    }

                    void Render(string state)
                    {
                        string directory = Path.Combine(Environment.GetEnvironmentVariable("PTJ_TEST_RESULTS_DIRECTORY")!, "renders");
                        Directory.CreateDirectory(directory);
                        var bitmap = new RenderTargetBitmap(width * dpi / 96, 740 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                        bitmap.Render(view);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(directory, $"{theme}-{width}-{dpi}-{state}.png"));
                        encoder.Save(file);
                    }
                }
            }
            finally { app.Shutdown(); }
        });
    }
    private static IEnumerable<GlyphRun> Glyphs(Drawing drawing)
    {
        if (drawing is GlyphRunDrawing glyph) yield return glyph.GlyphRun;
        if (drawing is DrawingGroup group)
            foreach (var child in group.Children)
                foreach (var run in Glyphs(child)) yield return run;
    }

}
