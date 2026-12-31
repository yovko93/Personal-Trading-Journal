using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Domain.Journals;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Desktop.Views.Journals;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalHistoryViewTests
{
    [Fact]
    public async Task CompiledHistoryPagesAndPreviewsWrapInBothThemesAndRemainReadOnlyAtHighDpi()
    {
        var reader = new JournalHistoryTestReader();
        reader.Add(new(2026, 10, 5), revision: 23);
        reader.Add(new(2026, 10, 4), Guid.NewGuid());
        reader.Items[1] = reader.Items[1] with { AccountName = "P 21" };
        reader.Add(new(2026, 10, 3), Guid.NewGuid());
        reader.Items[2] = reader.Items[2] with { AccountName = null, AccountState = DailyJournalAccountState.Unavailable };
        reader.Items[0] = reader.Items[0] with { Excerpt = new(JournalHistoryField.Text, "text 23") };
        var vm = new JournalHistoryViewModel(reader, _ => true, new HistoryRepositoryProbe(reader));
        await vm.ActivateAsync(null);
        vm.Search = "text";
        await vm.ApplyCommand.ExecuteAsync(null);
        await vm.OpenCommand.ExecuteAsync(vm.Entries[0]);
        var pagedReviews = new List<JournalHistoryViewModel>();
        Guid archivedAccount = Guid.NewGuid();
        var pagedReader = new JournalHistoryTestReader();
        for (int i = 0; i < 21; i++)
        {
            pagedReader.Add(new DateOnly(2026, 10, 5).AddDays(-i), archivedAccount, draft: i % 2 == 0);
            pagedReader.Items[i] = pagedReader.Items[i] with { AccountName = "Archived Account with a long readable historical name" };
        }
        for (int pageNumber = 1; pageNumber <= 3; pageNumber++)
        {
            var paged = new JournalHistoryViewModel(pagedReader, _ => true);
            await paged.ActivateAsync(archivedAccount);
            for (int i = 1; i < pageNumber; i++) await paged.NextCommand.ExecuteAsync(null);
            pagedReviews.Add(paged);
        }
        var journalPages = new List<JournalViewModel>();
        foreach (var _ in Enumerable.Range(0, 4))
        {
            var longReader = new JournalHistoryTestReader();
            var item = longReader.Add(new(2026, 10, 5));
            string text = string.Join("\n", Enumerable.Range(1, 45).Select(i => $"Line {i}: exact historical content, wrapping at narrow widths."));
            longReader.Entries[item.Id] = Domain.Journals.DailyJournalEntry.Rehydrate(item.Id, item.TradingDate, null, text, true, 1, JournalHistoryTestReader.Now, JournalHistoryTestReader.Now, new(text, text, text));
            var page = new JournalViewModel(new HistoryRepositoryProbe(longReader), new FakeTradingAccountReader(), new FakeDialogService(),
                new(new FakeTradingCalendarDayReader(), new FakeTradingAccountReader()), new JournalHistoryViewModelTests.Clock(), longReader);
            await page.ActivateAsync();
            await page.History!.LoadTask; // Editor activation and the independent History read have separate completion.
            await page.History!.OpenCommand.ExecuteAsync(page.History.Entries[0]);
            await page.LoadTask;
            page.OpenEditorCommand.Execute(null);
            page.Text = "unsaved local draft";
            journalPages.Add(page);
        }
        await OnSta(() =>
        {
            _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            int pageIndex = 0;
            foreach (var (theme, width, dpi) in new[] { ("Light", 960, 96), ("Dark", 960, 96), ("Light", 480, 240), ("Dark", 480, 240) })
            {
                using var phase = CalendarStaTest.Phase($"History {theme} {width} DIP / {dpi} DPI");
                var resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                System.Windows.Application.Current.Resources = resources;
                var view = new JournalHistoryView { DataContext = vm };
                ((Expander)view.FindName("HistoryExpander")).IsExpanded = true;
                var root = new Border { Resources = resources, Child = new ScrollViewer { Content = view, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
                root.SetResourceReference(Border.BackgroundProperty, "PtjBackgroundBrush");
                root.Measure(new Size(width, 720));
                root.Arrange(new Rect(0, 0, width, 720));
                root.UpdateLayout();
                CheckHistoryTable(view, root, vm, width);
                foreach (string name in new[] { "HistoryFrom", "HistoryThrough" })
                {
                    var picker = (DatePicker)view.FindName(name);
                    Assert.Same(view.FindResource("JournalDatePicker"), picker.Style);
                    Assert.InRange(picker.TranslatePoint(new Point(picker.ActualWidth, 0), root).X, 0, width);
                }
                Assert.Null(Review(view).FindName("HistoryRevisions"));
                Assert.Equal(3, ((ItemsControl)view.FindName("HistoryEntries")).Items.Count);
                var labels = Descendants(view).OfType<TextBlock>().Where(t => t.Name == "EntryAccount").ToArray();
                Assert.Equal(vm.Entries.Select(e => e.ScopeText), labels.Select(t => t.Text));
                Assert.Contains(labels, t => t.Text == "General journal");
                Assert.Contains(labels, t => t.Text.Contains("P 21") && t.Text.Contains("inactive"));
                Assert.Contains(labels, t => t.Text.Contains("unavailable"));
                Assert.All(labels, t => Assert.Equal(t.Text, t.ToolTip));
                Assert.Null(Review(view).FindName("RevisionText"));
                Assert.Same(vm.DraftsCommand, ((Button)view.FindName("ShowDrafts")).Command);
                Assert.Equal(2, ((ComboBox)view.FindName("HistorySort")).Items.Count);
                Assert.Same(vm.ApplyCommand, ((Button)view.FindName("ApplyHistoryFilters")).Command);
                var buttons = Descendants(view).OfType<Button>().Where(b => b.Name == "OpenReview").ToArray();
                Assert.Equal(3, buttons.Length);
                Assert.All(buttons, b => { Assert.True(b.Focusable); Assert.True(b.IsEnabled); Assert.InRange(b.TranslatePoint(new Point(b.ActualWidth, 0), root).X, 0, width); Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(b))); });
                var open = buttons.First(b => b.Content.ToString() == "Open entry");
                var editor = (Button)Review(view).FindName("OpenInEditor");
                Assert.Same(vm.OpenInEditorCommand, editor.Command);
                Assert.Equal("Continue draft", editor.Content);
                var previews = (ItemsControl)Review(view).FindName("CurrentPreviews");
                Assert.Equal(4, previews.Items.Count);
                Assert.True(previews.TranslatePoint(new Point(), root).Y >= editor.TranslatePoint(new Point(0, editor.ActualHeight), root).Y);
                Assert.All(Descendants(previews).OfType<TextBlock>().Where(t => t.Name == "PreviewText"), t =>
                {
                    Assert.True(t.ActualHeight <= 72);
                    Assert.Equal(TextTrimming.CharacterEllipsis, t.TextTrimming);
                    Assert.InRange(t.TranslatePoint(new Point(t.ActualWidth, 0), root).X, 0, width);
                });
                Assert.Same(vm.OpenCommand, open.Command);
                Assert.Same(vm.Entries[1], open.CommandParameter);
                var bitmap = new RenderTargetBitmap(width * dpi / 96, 720 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                bitmap.Render(root);
                Assert.Equal(width * dpi / 96, bitmap.PixelWidth);
                if (Environment.GetEnvironmentVariable("PTJ_JOURNAL_RENDER_DIRECTORY") is { Length: > 0 } path)
                {
                    Directory.CreateDirectory(path);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var output = File.Create(Path.Combine(path, $"journal-history-{theme}-{width}-{dpi}.png"));
                    encoder.Save(output);
                }
                ((ScrollViewer)root.Child).Content = null;
                CheckFullPage(journalPages[pageIndex++], resources, theme, width, dpi);
                foreach (var paged in pagedReviews) CheckPagedTable(paged, resources, theme, width, dpi);
            }
        });
        vm.Deactivate();
        foreach (var page in journalPages) page.Deactivate();
        foreach (var paged in pagedReviews) paged.Deactivate();
    }

    private static void CheckFullPage(JournalViewModel vm, ResourceDictionary resources, string theme, int width, int dpi)
    {
        var page = new JournalView { DataContext = vm };
        FocusManager.SetIsFocusScope(page, true);
        Assert.NotNull(vm.History!.RefreshRequested);
        var root = new Border { Resources = resources, Child = page };
        root.SetResourceReference(Border.BackgroundProperty, "PtjBackgroundBrush");
        root.Measure(new Size(width, 720));
        root.Arrange(new Rect(0, 0, width, 720));
        root.UpdateLayout();
        Flush();
        var scroller = (ScrollViewer)page.FindName("JournalScroller");
        var editor = (Border)page.FindName("FreeformEditor");
        var answers = (Border)page.FindName("ReviewEditor");
        var history = (Border)page.FindName("HistorySection");
        var historyView = (JournalHistoryView)page.FindName("ReviewHistory");
        Assert.True(Grid.GetRow((JournalTradeContextView)page.FindName("DayTrades")) < Grid.GetRow(history));
        var refresh = (Button)page.FindName("RefreshJournal");
        Assert.Equal(Visibility.Visible, refresh.Visibility);
        Assert.Same(vm.RefreshCommand, refresh.Command);
        var expander = (Expander)historyView.FindName("HistoryExpander");
        var toggle = (System.Windows.Controls.Primitives.ToggleButton)historyView.FindName("HistoryToggle");
        var surface = (Border)toggle.Template.FindName("HeaderSurface", toggle);
        Assert.NotNull(toggle.FocusVisualStyle);
        Assert.False(toggle.IsChecked);
        Assert.Equal(new Thickness(0), surface.BorderThickness);
        Assert.True(surface.ActualWidth < toggle.ActualWidth);
        Assert.False(expander.IsExpanded);
        historyView.FocusSearch();
        Flush(); root.UpdateLayout();
        Assert.True(expander.IsExpanded);
        Assert.True(toggle.IsChecked);
        Assert.Same(toggle.FindResource("PtjJournalReviewSurfaceBrush"), surface.Background);
        Assert.Equal(Visibility.Collapsed, ((Button)historyView.FindName("RefreshHistory")).Visibility);
        Assert.Equal("Refresh Journal and history", AutomationProperties.GetName(refresh));
        Assert.DoesNotContain(Descendants(page).OfType<Button>(), b => b.Content?.ToString()?.Contains("Reload") == true);
        Assert.True(editor.TranslatePoint(new Point(0, editor.ActualHeight), page).Y <= history.TranslatePoint(new Point(), page).Y);
        Assert.True(answers.TranslatePoint(new Point(0, answers.ActualHeight), page).Y <= history.TranslatePoint(new Point(), page).Y);
        var reviewView = Review(historyView);
        Assert.Null(reviewView.FindName("CloseRevisionView"));
        Assert.Null(reviewView.FindName("CloseOpenedReview"));
        var closeReview = Assert.Single(Descendants(historyView).OfType<Button>(), b => Equals(b.Content, "Close entry"));
        JournalExpansionAssertions.State(closeReview, true);
        var openedReview = (StackPanel)reviewView.FindName("OpenedReview");
        Assert.Equal(Visibility.Visible, openedReview.Visibility);
        Assert.Null(reviewView.FindName("RevisionText"));
        Assert.True(closeReview.IsEnabled);
        Assert.True(vm.IsEditorOpen);
        Assert.Equal("unsaved local draft", vm.Text);
        var date = vm.SelectedDate;
        var account = vm.SelectedAccount;
        string pageText = vm.History.PageText;
        double openExtent = scroller.ExtentHeight;
        closeReview.BringIntoView(); Flush(); root.UpdateLayout();
        // This detached render has no native PresentationSource (Focus() returns false).
        // Model the pointer/keyboard focus transfer before invoking OnClick, then verify
        // collapse retains that row rather than a detached element.
        FocusManager.SetFocusedElement(page, closeReview);
        JournalExpansionAssertions.Click(closeReview);
        Flush(); root.UpdateLayout();
        JournalExpansionAssertions.State(closeReview, false);
        Assert.Equal("Open entry", closeReview.Content);
        Assert.Same(closeReview, FocusManager.GetFocusedElement(page));
        Assert.Empty(Descendants(historyView).OfType<JournalReviewView>()); // The inline view is removed, not left as a footer.
        Assert.True(scroller.ExtentHeight < openExtent);
        Assert.Equal(pageText, vm.History.PageText);
        Assert.Equal(date, vm.SelectedDate);
        Assert.Same(account, vm.SelectedAccount);
        Assert.Equal("unsaved local draft", vm.Text);
        Assert.True(vm.IsEditorOpen);
        root.Child = null;
    }

    private static JournalReviewView Review(JournalHistoryView view) => Assert.Single(Descendants(view).OfType<JournalReviewView>());

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    private static void CheckHistoryTable(JournalHistoryView view, Border root, JournalHistoryViewModel vm, int width)
    {
        Assert.Equal(width < 720, view.IsCompact);
        Assert.Equal("Journal history · 3 entries", vm.Heading);
        var refresh = (Button)view.FindName("RefreshHistory");
        Assert.Same(vm.RefreshCommand, refresh.Command);
        Assert.True(refresh.IsEnabled && refresh.Focusable);
        Assert.Equal(16, refresh.FontSize);
        Assert.Equal(view.TranslatePoint(new Point(view.ActualWidth, 0), root).X,
            refresh.TranslatePoint(new Point(refresh.ActualWidth, 0), root).X, 1); // Excludes the page scrollbar.
        var heading = Assert.Single(Descendants(view).OfType<TextBlock>(), t => t.Text == vm.Heading);
        Assert.Equal(22, heading.FontSize);
        Assert.True(heading.TranslatePoint(new Point(), root).X < refresh.TranslatePoint(new Point(), root).X);
        var entries = (ItemsControl)view.FindName("HistoryEntries");
        var expanded = Review(view);
        var firstRow = (ContentPresenter)entries.ItemContainerGenerator.ContainerFromIndex(0);
        var firstHeader = (Border)firstRow.ContentTemplate.FindName("HistoryRow", firstRow);
        var nextRow = (ContentPresenter)entries.ItemContainerGenerator.ContainerFromIndex(1);
        Assert.True(expanded.TranslatePoint(new Point(), entries).Y >= firstHeader.TranslatePoint(new Point(0, firstHeader.ActualHeight), entries).Y);
        double nextTop = nextRow.TranslatePoint(new Point(), entries).Y;
        double detailBottom = expanded.TranslatePoint(new Point(0, expanded.ActualHeight), entries).Y;
        // TransformToAncestor sums fractional DIPs: measured equal boundaries can differ by ~4.5e-13.
        Assert.True(nextTop + 0.000001 >= detailBottom, $"width={width}; next row top={nextTop:R}; detail bottom={detailBottom:R}; arranged={expanded.IsArrangeValid}");
        Assert.Same(vm, expanded.DataContext);
        var presenter = Assert.IsType<ContentPresenter>(entries.ItemContainerGenerator.ContainerFromIndex(0));
        T Part<T>(string name) where T : FrameworkElement => (T)presenter.ContentTemplate.FindName(name, presenter);
        var row = Part<Border>("HistoryRow");
        var columns = Part<Grid>("EntryColumns");
        var date = Part<TextBlock>("EntryDate");
        var account = Part<TextBlock>("EntryAccount");
        var state = Part<TextBlock>("EntryStatus");
        var excerpt = Part<TextBlock>("EntryExcerpt");
        Assert.Equal(Visibility.Visible, excerpt.Visibility);
        var runs = excerpt.Inlines.OfType<System.Windows.Documents.Run>().ToArray();
        Assert.Contains("text 23", string.Concat(runs.Select(r => r.Text)));
        Assert.Equal(vm.Entries[0].UpdatedText, Part<TextBlock>("EntryUpdated").Text);
        Assert.EndsWith(vm.Entries[0].Item.UpdatedAtUtc.ToLocalTime().ToString("zzz"), vm.Entries[0].UpdatedText);
        var match = Assert.Single(runs, r => r.Text == "text");
        Assert.NotNull(match.Background);
        Assert.Equal(FontWeights.SemiBold, match.FontWeight);
        var open = Part<Button>("OpenReview");
        var header = (Grid)view.FindName("HistoryColumns");
        Assert.Equal(width < 720 ? Visibility.Collapsed : Visibility.Visible, header.Visibility);
        Assert.Equal(vm.Entries[0].DisplayDate, date.Text);
        Assert.Equal(FontWeights.SemiBold, date.FontWeight);
        Assert.Equal(16, date.FontSize);
        Assert.Equal(vm.Entries[0].ScopeText, account.Text);
        Assert.Equal(vm.Entries[0].ScopeText, account.ToolTip);
        Assert.Equal("Draft", state.Text);
        Assert.Same(vm.Entries[0], open.CommandParameter);
        Assert.InRange(open.TranslatePoint(new Point(), root).X, 0, width);
        Assert.InRange(open.TranslatePoint(new Point(open.ActualWidth, 0), root).X, 0, width);
        Assert.True(open.Focusable && KeyboardNavigation.GetIsTabStop(open));
        JournalExpansionAssertions.State(open, true);
        var collapsed = Assert.Single(Descendants(view).OfType<Button>(), b => b.Name == "OpenReview" && ReferenceEquals(b.CommandParameter, vm.Entries[1]));
        JournalExpansionAssertions.State(collapsed, false);
        JournalButtonAssertions.SemanticStates(collapsed, "View");
        Assert.Equal(new Thickness(0, 0, 0, 1), row.BorderThickness);
        // Exercise the actual theme trigger, not a live pointer claim.
        var hoverKey = (DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        row.SetValue(hoverKey, true); Flush();
        Assert.Equal(((SolidColorBrush)root.Resources["PtjSurfaceElevatedBrush"]).Color, ((SolidColorBrush)row.Background).Color);
        row.SetValue(hoverKey, false); Flush();
        Assert.Equal(Colors.Transparent, ((SolidColorBrush)row.Background).Color);
        if (width >= 720)
        {
            Assert.Equal(new[] { "Trading date", "Account", "Status", "Action" }, header.Children.OfType<TextBlock>().Select(t => t.Text));
            FrameworkElement[] values = [date, account, state, open];
            var labels = header.Children.OfType<TextBlock>().ToArray();
            for (int i = 0; i < values.Length; i++)
                Assert.Equal(labels[i].TranslatePoint(new Point(), root).X, values[i].TranslatePoint(new Point(), root).X, 1);
            Assert.True(columns.ColumnDefinitions[1].Width.IsStar);
            Assert.True(account.ActualWidth > 100);
        }
        else
        {
            Assert.True(account.TranslatePoint(new Point(), row).Y > date.TranslatePoint(new Point(), row).Y);
        }
        var footer = (WrapPanel)view.FindName("HistoryPaging");
        Assert.Equal(HorizontalAlignment.Right, footer.HorizontalAlignment);
        Assert.Equal(Visibility.Collapsed, footer.Visibility);
        Assert.Equal(vm.PageText, ((TextBlock)view.FindName("HistoryPageNumber")).Text);
        Assert.Same(vm.PreviousCommand, ((Button)view.FindName("PreviousReviews")).Command);
        Assert.Same(vm.NextCommand, ((Button)view.FindName("NextReviews")).Command);
        Assert.False(((Button)view.FindName("PreviousReviews")).IsEnabled);
        Assert.False(((Button)view.FindName("NextReviews")).IsEnabled);
        Assert.Equal(10, JournalHistoryViewModel.PageSize);
    }

    private static void CheckPagedTable(JournalHistoryViewModel vm, ResourceDictionary resources, string theme, int width, int dpi)
    {
        var view = new JournalHistoryView { DataContext = vm };
        ((Expander)view.FindName("HistoryExpander")).IsExpanded = true;
        var scroller = new ScrollViewer { Content = view, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var root = new Border { Resources = resources, Child = scroller };
        root.SetResourceReference(Border.BackgroundProperty, "PtjBackgroundBrush");
        root.Measure(new Size(width, 720)); root.Arrange(new Rect(0, 0, width, 720)); root.UpdateLayout(); Flush();
        int page = int.Parse(vm.PageText.Split(' ')[1]);
        var entries = (ItemsControl)view.FindName("HistoryEntries");
        Assert.Equal(page < 3 ? 10 : 1, entries.Items.Count);
        Assert.Equal("Journal history · 21 entries", vm.Heading);
        Assert.Equal(page > 1, ((Button)view.FindName("PreviousReviews")).IsEnabled);
        Assert.Equal(page < 3, ((Button)view.FindName("NextReviews")).IsEnabled);
        var buttons = Descendants(entries).OfType<Button>().ToArray();
        Assert.Equal(entries.Items.Count, buttons.Length);
        for (int i = 0; i < buttons.Length; i++)
        {
            Assert.Same(vm.Entries[i], buttons[i].CommandParameter);
            Assert.InRange(buttons[i].TranslatePoint(new Point(buttons[i].ActualWidth, 0), root).X, 0, width);
        }
        Assert.All(Descendants(entries).OfType<TextBlock>().Where(t => t.Name == "EntryAccount"), t =>
        {
            Assert.Contains("inactive", t.Text);
            Assert.True(t.ActualWidth > 0);
            Assert.True(t.ActualHeight >= 24);
            Assert.Equal(TextWrapping.Wrap, t.TextWrapping);
        });
        var footer = (WrapPanel)view.FindName("HistoryPaging");
        Assert.Equal(Visibility.Visible, footer.Visibility);
        footer.BringIntoView(); Flush(); root.UpdateLayout();
        Assert.InRange(footer.TranslatePoint(new Point(0, footer.ActualHeight), scroller).Y, -0.1, scroller.ViewportHeight + 0.1);
        Capture(root, theme, width, dpi, $"history-page-{page}");
        scroller.Content = null;
    }
    private static void Capture(Border root, string theme, int width, int dpi, string name)
    {
        var bitmap = new RenderTargetBitmap(width * dpi / 96, 720 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);
        if (Environment.GetEnvironmentVariable("PTJ_JOURNAL_RENDER_DIRECTORY") is not { Length: > 0 } path) return;
        Directory.CreateDirectory(path);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(path, $"journal-{name}-{theme}-{width}-{dpi}.png"));
        encoder.Save(output);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
    private static readonly Lazy<Task> Host = new(() => IsolatedTestProcess.RunSuiteAsync(
        typeof(JournalHistoryViewTests), "journal-history", "PTJ_JOURNAL_HISTORY_TEST_HOST", TimeSpan.FromMinutes(2), caseHangTimeout: TimeSpan.FromSeconds(30)));
    private static Task OnSta(Action action) => Environment.GetEnvironmentVariable("PTJ_JOURNAL_HISTORY_TEST_HOST") == "1"
        ? CalendarStaTest.RunAsync(action, "Journal history render") : Host.Value;
}
