using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Views.Instruments;

namespace PersonalTradingJournal.Desktop.Tests.Instruments;

public sealed partial class InstrumentsViewTests
{
    [Fact]
    public async Task CompiledActionsHeadingMatchesActualRowColumnMidpoint()
    {
        const string host = "PTJ_INSTRUMENT_GEOMETRY_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(InstrumentsViewTests), "instrument-geometry", host,
                TimeSpan.FromSeconds(60), caseHangTimeout: TimeSpan.FromSeconds(30),
                testCaseFilter: $"FullyQualifiedName={typeof(InstrumentsViewTests).FullName}.{nameof(CompiledActionsHeadingMatchesActualRowColumnMidpoint)}");
            return;
        }
        await CalendarStaTest.RunAsync(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                foreach (string theme in new[] { "Light", "Dark" })
                foreach (var (width, dpi) in new[] { (2000, 96), (1280, 96), (480, 240) })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    var (vm, _) = CreateSyntheticModel(); Pump(vm.EnsureLoadedAsync());
                    var view = new InstrumentsView { DataContext = vm, Background = (Brush)app.Resources["PtjBackgroundBrush"] };
                    VisualTreeHelper.SetRootDpi(view, new DpiScale(dpi / 96d, dpi / 96d));
                    void Layout() { view.Measure(new(width, 740)); view.Arrange(new(0, 0, width, 740)); view.UpdateLayout(); }
                    Layout();
                    var header = (Grid)view.FindName("InstrumentHeaders");
                    var text = header.Children.OfType<TextBlock>().Single(t => t.Text == "Actions");
                    Assert.Equal(HorizontalAlignment.Stretch, text.HorizontalAlignment);
                    Assert.Equal(TextAlignment.Center, text.TextAlignment);
                    Assert.Equal(header.ColumnDefinitions[8].ActualWidth, text.ActualWidth, 3);
                    var scroll = (ScrollViewer)view.FindName("InstrumentTableScroll");
                    scroll.ScrollToRightEnd(); Layout();
                    double headingMidpoint = text.TranslatePoint(new(text.ActualWidth / 2, 0), scroll).X;
                    var rows = Descendants(view).OfType<Grid>().Where(g => g.Name == "InstrumentRow").ToArray();
                    Assert.Equal(2, rows.Length);
                    double pixel = 96d / dpi + .000001;
                    var evidence = rows.Select(row =>
                    {
                        var column = row.ColumnDefinitions[8];
                        double rowMidpoint = row.TranslatePoint(new(column.Offset + column.ActualWidth / 2, 0), scroll).X;
                        var actions = row.Children.OfType<StackPanel>().Single(c => Grid.GetColumn(c) == 8);
                        Assert.InRange(Math.Abs(headingMidpoint - rowMidpoint), 0, pixel);
                        Assert.InRange(Math.Abs(actions.TranslatePoint(new(actions.ActualWidth, 0), row).X - column.Offset - column.ActualWidth), 0, pixel);
                        return new { headingMidpoint, rowMidpoint, columnWidth = column.ActualWidth };
                    }).ToArray();
                    string directory = Path.Combine(Environment.GetEnvironmentVariable("PTJ_TEST_RESULTS_DIRECTORY")!, "geometry-renders");
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory, $"{theme}-{width}-{dpi}.json"), JsonSerializer.Serialize(evidence));
                    var bitmap = new RenderTargetBitmap(width * dpi / 96, 740 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                    bitmap.Render(view); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(Path.Combine(directory, $"{theme}-{width}-{dpi}.png")); png.Save(file);
                }
            }
            finally { app.Shutdown(); }
        });
    }
}
