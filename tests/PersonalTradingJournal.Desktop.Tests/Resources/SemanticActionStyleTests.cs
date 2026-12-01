using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;

namespace PersonalTradingJournal.Desktop.Tests.Resources;

public sealed class SemanticActionStyleTests
{
    [Fact]
    public async Task CompiledSemanticStatesKeepContrastGeometryAndMenuFocusAcrossThemes()
    {
        const string host = "PTJ_SEMANTIC_ACTION_HOST";
        if (Environment.GetEnvironmentVariable(host) != "1")
        {
            await IsolatedTestProcess.RunSuiteAsync(typeof(SemanticActionStyleTests), "semantic-actions", host,
                TimeSpan.FromSeconds(60), caseHangTimeout: TimeSpan.FromSeconds(30));
            return;
        }
        await CalendarStaTest.RunAsync(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                foreach (string theme in new[] { "Light", "Dark" })
                foreach (var (width, dpi) in new[] { (1000, 96), (360, 240) })
                {
                    app.Resources = CalendarViewLayoutTests.SharedThemeResources(theme);
                    var panel = new WrapPanel { Width = width, Background = (Brush)app.Resources["PtjBackgroundBrush"] };
                    foreach (string action in new[] { "Close", "View", "Edit", "Remove", "Cancel" })
                    {
                        foreach (string state in new[] { "Normal", "Hover", "Pressed", "Focus", "Disabled" })
                        {
                            var button = new Button
                            {
                                Content = action, Style = (Style)app.Resources[$"Ptj{action}ButtonStyle"],
                                Width = 110, Height = 40, Margin = new Thickness(4)
                            };
                            button.ApplyTemplate();
                            var normal = Color(button.Background);
                            var size = new Size(110, 40);
                            if (state is "Hover" or "Pressed") SetReadOnly(button, typeof(UIElement), "IsMouseOverPropertyKey", true);
                            if (state == "Pressed") SetReadOnly(button, typeof(ButtonBase), "IsPressedPropertyKey", true);
                            if (state == "Focus") SetReadOnly(button, typeof(UIElement), "IsKeyboardFocusedPropertyKey", true);
                            if (state == "Disabled") button.IsEnabled = false;
                            string expected = state switch
                            {
                                "Hover" => $"Ptj{action}ActionHoverBrush",
                                "Pressed" => $"Ptj{action}ActionPressedBrush",
                                "Disabled" => "PtjDisabledActionBrush",
                                _ => $"Ptj{action}ActionBrush"
                            };
                            Assert.Equal(Color((Brush)app.Resources[expected]), Color(button.Background));
                            Assert.True(Contrast(Color(button.Foreground), Color(button.Background)) >= 4.5, $"{theme}/{action}/{state}");
                            if (state is "Hover" or "Pressed" or "Disabled") Assert.NotEqual(normal, Color(button.Background));
                            if (state == "Focus")
                            {
                                var focus = Assert.IsType<Border>(button.Template.FindName("FocusIndicator", button));
                                Assert.Equal(Color(button.Foreground), Color(focus.BorderBrush));
                            }
                            button.Measure(size); button.Arrange(new Rect(size));
                            Assert.Equal(size, button.RenderSize);
                            panel.Children.Add(button);
                        }
                        var item = new MenuItem { Header = action, Style = (Style)app.Resources[$"Ptj{action}MenuItemStyle"] };
                        item.ApplyTemplate();
                        Assert.True(item.Focusable);
                        Assert.Equal(new Thickness(10, 8, 10, 8), item.Padding);
                        Assert.True(Contrast(Color(item.Foreground), Color(item.Background)) >= 4.5);
                        SetReadOnly(item, typeof(MenuItem), "IsHighlightedPropertyKey", true);
                        Assert.Equal(Color((Brush)app.Resources[$"Ptj{action}ActionHoverBrush"]), Color(item.Background));
                        SetReadOnly(item, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", true);
                        var menuChrome = Assert.IsType<Border>(item.Template.FindName("MenuItemChrome", item));
                        Assert.Equal(Color(item.Foreground), Color(menuChrome.BorderBrush));
                        item.IsEnabled = false;
                        Assert.Equal(Color((Brush)app.Resources["PtjDisabledActionBrush"]), Color(item.Background));
                        Assert.True(Contrast(Color(item.Foreground), Color(item.Background)) >= 4.5);
                    }
                    VisualTreeHelper.SetRootDpi(panel, new DpiScale(dpi / 96d, dpi / 96d));
                    panel.Measure(new Size(width, double.PositiveInfinity));
                    panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height)); panel.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(width * dpi / 96, (int)Math.Ceiling(panel.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
                    bitmap.Render(panel);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    string path = Path.Combine(Environment.GetEnvironmentVariable("PTJ_TEST_RESULTS_DIRECTORY")!, $"{theme}-{width}-{dpi}.png");
                    using var file = File.Create(path); encoder.Save(file);
                }
            }
            finally { app.Shutdown(); }
        });
    }

    private static void SetReadOnly(DependencyObject target, Type type, string field, bool value) =>
        target.SetValue((DependencyPropertyKey)type.GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!, value);

    private static Color Color(Brush brush) => Assert.IsType<SolidColorBrush>(brush).Color;

    private static double Contrast(Color first, Color second)
    {
        static double Channel(byte value)
        {
            double c = value / 255d;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
}

