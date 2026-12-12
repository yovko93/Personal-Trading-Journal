using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Views.Calendar;

/// <summary>Paints placeholders in the arranged Calendar slots without changing the page's scroll extent.</summary>
public sealed class CalendarSkeleton : FrameworkElement
{
    // The placeholders crossfade with the first cards, as they do on Dashboard.
    private const double FadeEnd = 0.32;
    public static readonly DependencyProperty PresentationProperty = DependencyProperty.Register(
        nameof(Presentation), typeof(CalendarPagePresentation), typeof(CalendarSkeleton),
        new PropertyMetadata(CalendarPagePresentation.Idle, OnPresentationChanged));

    private static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(
        "SurfaceBrush", typeof(Brush), typeof(CalendarSkeleton),
        new FrameworkPropertyMetadata(SystemColors.ControlBrush, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(
        "MarkBrush", typeof(Brush), typeof(CalendarSkeleton),
        new FrameworkPropertyMetadata(SystemColors.ControlDarkBrush, FrameworkPropertyMetadataOptions.AffectsRender));

    private CalendarView? _calendar;

    static CalendarSkeleton()
    {
        DashboardReveal.ProgressProperty.OverrideMetadata(typeof(CalendarSkeleton),
            new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.Inherits, OnPresentationChanged));
        DashboardReveal.MotionEnabledProperty.OverrideMetadata(typeof(CalendarSkeleton),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits, OnPresentationChanged));
    }

    public CalendarPagePresentation Presentation
    {
        get => (CalendarPagePresentation)GetValue(PresentationProperty);
        set => SetValue(PresentationProperty, value);
    }

    public CalendarSkeleton()
    {
        Visibility = Visibility.Collapsed;
        Focusable = false;
        IsHitTestVisible = false;
        ClipToBounds = true;
        SetResourceReference(SurfaceBrushProperty, "PtjSurfaceBrush");
        SetResourceReference(MarkBrushProperty, "PtjBorderBrush");
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) => { if (IsVisible) InvalidateVisual(); };
    }

    private static void OnPresentationChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var skeleton = (CalendarSkeleton)sender;
        double opacity = skeleton.Presentation switch
        {
            CalendarPagePresentation.Loading => 1,
            CalendarPagePresentation.Ready when DashboardReveal.GetMotionEnabled(skeleton) =>
                Math.Max(0, 1 - DashboardReveal.GetProgress(skeleton) / FadeEnd),
            _ => 0
        };
        skeleton.Opacity = opacity;
        skeleton.Visibility = opacity > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (FindCalendar() is not { } calendar) return;
        _calendar = calendar;
        calendar.CalendarScroller.ScrollChanged += OnGridScrolled;
        calendar.MonthlyPnlHeader.SizeChanged += OnHeaderSizeChanged;
        if (IsVisible) InvalidateVisual();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_calendar is null) return;
        _calendar.CalendarScroller.ScrollChanged -= OnGridScrolled;
        _calendar.MonthlyPnlHeader.SizeChanged -= OnHeaderSizeChanged;
        _calendar = null;
    }

    private CalendarView? FindCalendar()
    {
        for (var parent = VisualTreeHelper.GetParent(this); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is CalendarView calendar) return calendar;
        return null;
    }

    private void OnGridScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (IsVisible) InvalidateVisual();
    }

    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsVisible) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var calendar = _calendar ?? FindCalendar();
        if (calendar is null) return;

        var origin = LayoutOrigin(this, calendar);
        Rect Bounds(FrameworkElement element) => new((Point)(LayoutOrigin(element, calendar) - origin), element.RenderSize);

        var surface = (Brush)GetValue(SurfaceBrushProperty);
        var border = (Brush)GetValue(MarkBrushProperty);
        var mark = border.CloneCurrentValue();
        mark.Opacity *= 0.6;
        var outline = new Pen(border, 1);
        var dial = new Pen(mark, 5);

        var clocks = calendar.WorldClocks.ClockCards;
        for (int i = 0; i < clocks.Items.Count; i++)
        {
            if (clocks.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container) continue;
            var card = Bounds(container);
            if (card.Width <= 0 || card.Height <= 0) continue;
            dc.DrawRoundedRectangle(surface, outline, card, 8, 8);
            DrawLine(dc, mark, card.Left + 13, card.Top + 12, 46, 7);
            double radius = Math.Min(38, Math.Min(card.Width, card.Height) * 0.3);
            dc.DrawEllipse(null, dial, new Point(card.Left + card.Width / 2, card.Top + card.Height * 0.56), radius, radius);
        }

        var summary = Bounds(calendar.MonthlyPnlHeader);
        if (summary.Width > 0 && summary.Height > 0)
        {
            DrawLine(dc, mark, summary.Left + (summary.Width - 64) / 2, summary.Top + 3, 64, 8);
            DrawLine(dc, mark, summary.Left + (summary.Width - 88) / 2, summary.Top + 22, 88, 14);
        }

        // These slots already include the inner horizontal scroll offset. Clip them at its
        // viewport so a narrow Calendar matches the visible slice of the real week.
        var scroller = calendar.CalendarScroller;
        if (scroller.ViewportWidth <= 0 || scroller.ViewportHeight <= 0) return;
        var viewport = new Rect(Bounds(scroller).TopLeft, new Size(scroller.ViewportWidth, scroller.ViewportHeight));
        dc.PushClip(new RectangleGeometry(viewport));
        var headings = calendar.WeekdayHeadings;
        foreach (FrameworkElement heading in headings.Children)
        {
            var slot = Bounds(heading);
            DrawLine(dc, mark, slot.Left, slot.Top + 3, slot.Width, 7);
        }

        var weeks = calendar.WeekRows;
        for (int week = 0; week < weeks.Items.Count; week++)
        {
            if (weeks.ItemContainerGenerator.ContainerFromIndex(week) is not FrameworkElement container) continue;
            var row = Bounds(container);
            if (row.Width <= 0 || row.Height <= 0) continue;
            double width = row.Width / 7;
            for (int day = 0; day < 7; day++)
            {
                double x = row.Left + day * width;
                double center = x + width / 2;
                dc.DrawRectangle(surface, outline, new Rect(x, row.Top, width, row.Height));
                DrawLine(dc, mark, center - 7, row.Top + 18, 14, 8);
                DrawLine(dc, mark, center - 25, row.Top + row.Height * 0.56, 50, 11);
                DrawLine(dc, mark, center - 15, row.Top + row.Height * 0.56 + 18, 30, 7);
            }
        }
        dc.Pop();
    }

    // Layout offsets include physical scrolling, but exclude the content's animated RenderTransform.
    // The drawing thus stays still as the actual cards rise into place.
    private static Vector LayoutOrigin(Visual element, Visual ancestor)
    {
        Vector offset = default;
        for (Visual? current = element; current is not null && current != ancestor; current = VisualTreeHelper.GetParent(current) as Visual)
            offset += VisualTreeHelper.GetOffset(current);
        return offset;
    }

    private static void DrawLine(DrawingContext dc, Brush brush, double x, double y, double width, double height) =>
        dc.DrawRoundedRectangle(brush, null, new Rect(x, y, width, height), 3, 3);
}
