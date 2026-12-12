using System.Windows;
using System.Windows.Media;

namespace PersonalTradingJournal.Desktop.Views.Calendar;

public sealed class CalendarClockFace : FrameworkElement
{
    public static readonly DependencyProperty LocalTimeProperty = DependencyProperty.Register(
        nameof(LocalTime), typeof(DateTime), typeof(CalendarClockFace),
        new FrameworkPropertyMetadata(default(DateTime), FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty HandsBrushProperty = RegisterBrush("HandsBrush", SystemColors.ControlTextBrush);
    private static readonly DependencyProperty MarksBrushProperty = RegisterBrush("MarksBrush", SystemColors.GrayTextBrush);
    private static readonly DependencyProperty SecondsBrushProperty = RegisterBrush("SecondsBrush", SystemColors.HighlightBrush);

    public DateTime LocalTime
    {
        get => (DateTime)GetValue(LocalTimeProperty);
        set => SetValue(LocalTimeProperty, value);
    }

    public CalendarClockFace()
    {
        IsHitTestVisible = false;
        SetResourceReference(HandsBrushProperty, "PtjTextPrimaryBrush");
        SetResourceReference(MarksBrushProperty, "PtjTextMutedBrush");
        SetResourceReference(SecondsBrushProperty, "PtjAccentBrush");
    }

    private static DependencyProperty RegisterBrush(string name, Brush fallback) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(CalendarClockFace),
            new FrameworkPropertyMetadata(fallback, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double scale = Math.Min(RenderSize.Width, RenderSize.Height) / 100;
        if (scale <= 0) return;
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, RenderSize.Width / 2, RenderSize.Height / 2));

        var handsBrush = (Brush)GetValue(HandsBrushProperty);
        var marksBrush = (Brush)GetValue(MarksBrushProperty);
        var secondsBrush = (Brush)GetValue(SecondsBrushProperty);
        var minorMark = new Pen(marksBrush, 0.8);
        var hourMark = new Pen(marksBrush, 1.6);
        var quarterMark = new Pen(handsBrush, 2.4);
        for (int minute = 0; minute < 60; minute++)
        {
            Vector direction = Direction(minute / 60d);
            bool hour = minute % 5 == 0;
            bool quarter = minute % 15 == 0;
            double innerRadius = quarter ? 39 : hour ? 41 : 45;
            dc.DrawLine(quarter ? quarterMark : hour ? hourMark : minorMark,
                (Point)(direction * innerRadius), (Point)(direction * 48));
        }

        TimeSpan time = LocalTime.TimeOfDay;
        Vector hourDirection = Direction(time.TotalHours / 12);
        Vector minuteDirection = Direction(time.TotalMinutes / 60);
        Vector secondDirection = Direction(time.Seconds / 60d);
        DrawHand(dc, handsBrush, hourDirection, 25, 4.2);
        DrawHand(dc, handsBrush, minuteDirection, 35, 2.8);
        dc.DrawLine(new Pen(secondsBrush, 1.15), (Point)(secondDirection * -8), (Point)(secondDirection * 39));
        dc.DrawEllipse(handsBrush, null, new Point(), 3.1, 3.1);
        dc.DrawEllipse(secondsBrush, null, new Point(), 1.45, 1.45);
        dc.Pop();
    }

    private static Vector Direction(double turns)
    {
        var (sin, cos) = Math.SinCos(turns * Math.Tau);
        return new Vector(sin, -cos);
    }

    private static void DrawHand(DrawingContext dc, Brush brush, Vector direction, double length, double width)
    {
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, new Point(), (Point)(direction * length));
    }
}
