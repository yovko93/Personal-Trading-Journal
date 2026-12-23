using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PersonalTradingJournal.Desktop.ViewModels.Breakdown;

namespace PersonalTradingJournal.Desktop.Views.Breakdown;

/// <summary>One decorative drawing for the pending report, independent of the number of trades.</summary>
public sealed class BreakdownSkeleton : FrameworkElement
{
    public static readonly DependencyProperty IsPendingProperty = DependencyProperty.Register(
        nameof(IsPending), typeof(bool), typeof(BreakdownSkeleton),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure,
            (sender, _) => ((BreakdownSkeleton)sender).UpdatePending()));
    public static readonly DependencyProperty MotionEnabledProperty = DependencyProperty.Register(
        nameof(MotionEnabled), typeof(bool), typeof(BreakdownSkeleton),
        new PropertyMetadata(true, (sender, _) => ((BreakdownSkeleton)sender).UpdateMotion()));

    public bool IsPending { get => (bool)GetValue(IsPendingProperty); set => SetValue(IsPendingProperty, value); }
    public bool MotionEnabled { get => (bool)GetValue(MotionEnabledProperty); set => SetValue(MotionEnabledProperty, value); }

    private static DependencyProperty ThemeBrush(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(BreakdownSkeleton),
            new FrameworkPropertyMetadata(SystemColors.ControlBrush, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty BackgroundProperty = ThemeBrush("Background");
    private static readonly DependencyProperty SurfaceProperty = ThemeBrush("Surface");
    private static readonly DependencyProperty HeaderProperty = ThemeBrush("Header");
    private static readonly DependencyProperty OutlineProperty = ThemeBrush("Outline");
    private static readonly DependencyProperty MarkProperty = ThemeBrush("Mark");
    private readonly TranslateTransform _sweep = new();
    private readonly LinearGradientBrush _mask;
    private bool _drawn;
    private BreakdownPresentation? _previous;
    internal AnimationClock? FadeClock { get; private set; }

    public BreakdownSkeleton()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        Visibility = Visibility.Collapsed;
        SetResourceReference(BackgroundProperty, "PtjBackgroundBrush");
        SetResourceReference(SurfaceProperty, "PtjSurfaceBrush");
        SetResourceReference(HeaderProperty, "PtjPageHeaderSurfaceBrush");
        SetResourceReference(OutlineProperty, "PtjBorderBrush");
        SetResourceReference(MarkProperty, "PtjTextSecondaryBrush");
        var dim = Color.FromArgb(44, 0, 0, 0);
        var peak = Color.FromArgb(82, 0, 0, 0);
        _mask = new LinearGradientBrush
        {
            StartPoint = new(0, 0), EndPoint = new(1, .12), RelativeTransform = _sweep,
            GradientStops = { new(dim, 0), new(peak, .2), new(dim, .4) }
        };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }

    private void UpdatePending()
    {
        StopFade();
        var report = DataContext as BreakdownViewModel;
        if (IsPending)
        {
            _previous = report?.Presentation;
            _drawn = false;
            if (IsVisible) UpdateMotion();
            else Visibility = Visibility.Visible;
            return;
        }

        _sweep.BeginAnimation(TranslateTransform.XProperty, null);
        // Failed, cancelled and superseded refreshes retain the same presentation.
        bool published = report is { HasData: true } && !ReferenceEquals(_previous, report.Presentation);
        _previous = null;
        if (!published || !_drawn || !IsVisible || !MotionEnabled)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200)) { FillBehavior = FillBehavior.Stop };
        var clock = fade.CreateClock();
        FadeClock = clock;
        clock.Completed += (_, _) =>
        {
            if (ReferenceEquals(FadeClock, clock)) Visibility = Visibility.Collapsed;
        };
        ApplyAnimationClock(OpacityProperty, clock);
    }

    private void StopFade()
    {
        if (FadeClock is not { } clock) return;
        FadeClock = null;
        ApplyAnimationClock(OpacityProperty, null);
        clock.Controller!.Remove();
    }

    private void UpdateMotion()
    {
        _sweep.BeginAnimation(TranslateTransform.XProperty, null);
        if (!IsPending)
        {
            StopFade();
            Visibility = Visibility.Collapsed;
        }
        else if (IsVisible && MotionEnabled)
        {
            _sweep.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-.45, 1.05,
                TimeSpan.FromMilliseconds(1650)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        InvalidateVisual();
    }

    // During the fade the real report alone determines the scroll extent.
    protected override Size MeasureOverride(Size availableSize)
    {
        if (!IsPending) return default;
        double width = availableSize.Width;
        return new Size(0, 96 * (4 / BreakdownView.CardColumns(width + 10)) + 4 +
            (BreakdownView.StackComparison(width) ? 528 : 300) + 230);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = RenderSize.Width;
        if (width < 100) return;
        _drawn = true;
        var surface = (Brush)GetValue(SurfaceProperty);
        var header = (Brush)GetValue(HeaderProperty);
        var mark = (Brush)GetValue(MarkProperty);
        var outline = new Pen((Brush)GetValue(OutlineProperty), 1);
        void Card(double x, double y, double w, double h, Brush fill) =>
            dc.DrawRoundedRectangle(fill, outline, new Rect(x + .5, y + .5, w - 1, h - 1), 5, 5);
        void Line(double x, double y, double w, double h = 10) =>
            dc.DrawRoundedRectangle(mark, null, new Rect(x, y, w, h), 4, 4);

        dc.DrawRectangle((Brush)GetValue(BackgroundProperty), null, new Rect(RenderSize));
        int columns = BreakdownView.CardColumns(width + 10);
        double step = (width + 10) / columns;
        double top = 96 * (4 / columns) + 4;
        bool stacked = BreakdownView.StackComparison(width);
        double chart = stacked ? width : width * 2 / 3;
        double left = stacked ? 0 : chart + 12;
        double details = stacked ? top + 312 : top;
        double table = top + (stacked ? 528 : 300) + 16;
        for (int i = 0; i < 4; i++) Card(i % columns * step, i / columns * 96, step - 10, 88, header);
        Card(0, top, chart, 300, surface);
        Card(left, details, width - left, stacked ? 216 : 300, surface);
        Card(0, table, width, 204, surface);

        // Only the marks catch the moving highlight. Card edges and surfaces stay still.
        if (MotionEnabled) dc.PushOpacityMask(_mask);
        else dc.PushOpacity(.2);
        for (int i = 0; i < 4; i++)
        {
            double x = i % columns * step + 16, y = i / columns * 96;
            Line(x, y + 18, Math.Min(96, step * .36));
            Line(x, y + 42, Math.Min(142, step * .51), 24);
        }
        Line(16, top + 19, chart * .28, 16);
        Line(16, top + 53, chart * .4);
        ReadOnlySpan<double> bars = [.82, .54, .69, .36, .46];
        for (int i = 0; i < bars.Length; i++)
        {
            double y = top + 90 + i * 42;
            Line(16, y, chart * .15);
            Line(chart * .32, y - 4, chart * .46 * bars[i], 18);
            Line(chart * .78, y, chart * .12);
        }
        double inner = width - left - 32;
        Line(left + 16, details + 19, inner * .54, 16);
        for (int i = 0; i < 5; i++)
        {
            double y = details + 58 + i * (stacked ? 31 : 38);
            Line(left + 16, y, inner * (i % 2 == 0 ? .43 : .31));
            Line(left + 16 + inner * .74, y, inner * .26);
        }
        int fields = width < 480 ? 3 : 6;
        double cell = (width - 32) / fields;
        for (int row = 0; row < 5; row++)
            for (int col = 0; col < fields; col++)
                Line(16 + col * cell, table + 18 + row * 39, cell * (row == 0 ? .64 : .45));
        dc.Pop();
    }
}
