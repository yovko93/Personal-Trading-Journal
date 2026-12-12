using System.Windows;
using System.Windows.Media;

namespace PersonalTradingJournal.Desktop.Views.Calendar;

public sealed class CalendarClockFace : FrameworkElement
{
    public static readonly DependencyProperty LocalTimeProperty = DependencyProperty.Register(
        nameof(LocalTime), typeof(DateTime), typeof(CalendarClockFace),
        new FrameworkPropertyMetadata(default(DateTime), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(CalendarClockFace),
        new FrameworkPropertyMetadata(Brushes.Turquoise, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Bezel = Freeze(new LinearGradientBrush(
        Color.FromRgb(157, 177, 197), Color.FromRgb(36, 51, 72), 58));
    private static readonly Brush Dial = Freeze(new RadialGradientBrush(
        Color.FromRgb(43, 61, 82), Color.FromRgb(9, 17, 31))
    {
        GradientOrigin = new Point(0.28, 0.22), Center = new Point(0.43, 0.40), RadiusX = 0.7, RadiusY = 0.7
    });
    private static readonly Brush HandMetal = Freeze(new LinearGradientBrush(
        new GradientStopCollection
        {
            new(Colors.White, 0), new(Color.FromRgb(236, 245, 255), 0.48),
            new(Color.FromRgb(179, 201, 220), 0.52), new(Color.FromRgb(216, 233, 247), 1)
        }, 0));
    private static readonly Pen MinorMark = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(158, 177, 195)), 0.85));
    private static readonly Pen HourMark = Freeze(new Pen(Brushes.AliceBlue, 1.8));
    private static readonly Pen HandOutline = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(15, 23, 36)), 0.8));
    private static readonly Geometry Minutes = TickMarks(step: 1, skipEvery: 5, innerRadius: 43.1);
    private static readonly Geometry Hours = TickMarks(step: 5, skipEvery: 15, innerRadius: 40.4);
    private static readonly Geometry Quarters = TickMarks(step: 15, skipEvery: 0, innerRadius: 38.3);
    private static readonly Geometry HourHand = Freeze(Geometry.Parse("M 0,-25 L 2.65,-19 L 1.8,3.5 L 0,5 L -1.8,3.5 L -2.65,-19 Z"));
    private static readonly Geometry MinuteHand = Freeze(Geometry.Parse("M 0,-36 L 1.85,-29 L 1.25,4 L 0,5.5 L -1.25,4 L -1.85,-29 Z"));

    public DateTime LocalTime
    {
        get => (DateTime)GetValue(LocalTimeProperty);
        set => SetValue(LocalTimeProperty, value);
    }

    public Brush Accent
    {
        get => (Brush)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public CalendarClockFace() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double scale = Math.Min(RenderSize.Width, RenderSize.Height) / 100;
        if (scale <= 0) return;
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, RenderSize.Width / 2, RenderSize.Height / 2));

        var center = new Point();
        Brush accent = Accent;
        dc.DrawEllipse(Bezel, null, center, 49.5, 49.5);
        dc.DrawEllipse(Dial, null, center, 48, 48);
        dc.PushOpacity(0.20);
        dc.DrawEllipse(accent, null, center, 47.5, 47.5);
        dc.Pop();
        dc.PushOpacity(0.84);
        dc.DrawEllipse(null, new Pen(accent, 1.15), center, 47.7, 47.7);
        dc.Pop();

        dc.DrawGeometry(null, MinorMark, Minutes);
        dc.DrawGeometry(null, HourMark, Hours);
        dc.DrawGeometry(null, new Pen(accent, 3), Quarters);

        TimeSpan time = LocalTime.TimeOfDay;
        DrawHand(dc, HourHand, time.TotalHours * 30);
        DrawHand(dc, MinuteHand, time.TotalMinutes * 6);
        dc.PushTransform(new RotateTransform(time.Seconds * 6));
        dc.DrawLine(new Pen(accent, 1.3), new Point(0, 9.5), new Point(0, -39.5));
        dc.DrawEllipse(accent, null, new Point(0, 8), 1.7, 1.7);
        dc.Pop();
        dc.DrawEllipse(accent, HandOutline, center, 3.1, 3.1);
        dc.DrawEllipse(Brushes.White, null, center, 1.15, 1.15);
        dc.Pop();
    }

    private static void DrawHand(DrawingContext dc, Geometry hand, double angle)
    {
        dc.PushTransform(new RotateTransform(angle));
        dc.DrawGeometry(HandMetal, HandOutline, hand);
        dc.Pop();
    }

    // The graduation paths are shared by all clocks and stay fixed when their hands advance.
    private static Geometry TickMarks(int step, int skipEvery, double innerRadius)
    {
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            for (int minute = 0; minute < 60; minute += step)
            {
                if (skipEvery > 0 && minute % skipEvery == 0) continue;
                var (sin, cos) = Math.SinCos(minute * Math.Tau / 60);
                var direction = new Vector(sin, -cos);
                ctx.BeginFigure((Point)(direction * innerRadius), false, false);
                ctx.LineTo((Point)(direction * 45.7), true, false);
            }
        }
        return Freeze(path);
    }

    private static T Freeze<T>(T resource) where T : Freezable
    {
        resource.Freeze();
        return resource;
    }
}
