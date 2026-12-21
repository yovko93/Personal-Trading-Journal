using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.ViewModels.Performance;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Views.Performance;

/// <summary>Lightweight report placeholders. The filter bar and loading controls stay live.</summary>
public sealed class PerformanceSkeleton : FrameworkElement
{
    internal PerformanceView? ReportView { get; set; }

    public static readonly DependencyProperty PresentationProperty = DependencyProperty.Register(
        nameof(Presentation), typeof(PerformancePagePresentation), typeof(PerformanceSkeleton),
        new FrameworkPropertyMetadata(PerformancePagePresentation.Idle,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, UpdateFade));

    private static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(
        "Surface", typeof(Brush), typeof(PerformanceSkeleton),
        new FrameworkPropertyMetadata(SystemColors.ControlBrush, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty BorderProperty = DependencyProperty.Register(
        "Border", typeof(Brush), typeof(PerformanceSkeleton),
        new FrameworkPropertyMetadata(SystemColors.ControlDarkBrush, FrameworkPropertyMetadataOptions.AffectsRender));

    static PerformanceSkeleton()
    {
        DashboardReveal.ProgressProperty.OverrideMetadata(typeof(PerformanceSkeleton),
            new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.Inherits, UpdateFade));
        DashboardReveal.MotionEnabledProperty.OverrideMetadata(typeof(PerformanceSkeleton),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits, UpdateFade));
    }

    public PerformancePagePresentation Presentation
    {
        get => (PerformancePagePresentation)GetValue(PresentationProperty);
        set => SetValue(PresentationProperty, value);
    }

    public PerformanceSkeleton()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        Visibility = Visibility.Collapsed;
        SetResourceReference(SurfaceProperty, "PtjSurfaceBrush");
        SetResourceReference(BorderProperty, "PtjBorderBrush");
    }

    private static void UpdateFade(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var skeleton = (PerformanceSkeleton)sender;
        skeleton.Opacity = skeleton.Presentation switch
        {
            PerformancePagePresentation.Loading => 1,
            PerformancePagePresentation.Ready when DashboardReveal.GetMotionEnabled(skeleton) =>
                Math.Max(0, 1 - DashboardReveal.GetProgress(skeleton) / 0.32),
            _ => 0
        };
        skeleton.Visibility = skeleton.Opacity > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // A hidden report still measures during Refresh. Reserve space only before we have one.
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Presentation != PerformancePagePresentation.Loading || DataContext is PerformanceViewModel { HasReport: true })
            return default;
        var rows = 4 / PerformanceView.CardColumns(availableSize.Width + 10);
        return new Size(0, HeaderHeight(availableSize.Width) + rows * 116 + 38 +
            2 * (PerformanceView.StackCharts(availableSize.Width) ? 560 : 320) + 460);
    }

    private static double HeaderHeight(double width) => width < 480 ? 100 : 62;

    protected override void OnRender(DrawingContext dc)
    {
        double width = RenderSize.Width;
        if (width < 60) return;
        var surface = (Brush)GetValue(SurfaceProperty);
        var border = (Brush)GetValue(BorderProperty);
        var outline = new Pen(border, 1);
        var mark = border.CloneCurrentValue();
        mark.Opacity *= .6;
        void Line(double x, double y, double length, double height = 10) =>
            dc.DrawRoundedRectangle(mark, null, new Rect(x, y, length, height), 4, 4);
        void Card(double x, double y, double w, double h)
        {
            if (w >= 1 && h >= 1)
                dc.DrawRoundedRectangle(surface, outline, new Rect(x + .5, y + .5, w - 1, h - 1), 6, 6);
        }

        // On refresh and during the fade, match the measured report including wrapped labels.
        // Before the first result there are no slots yet, so use the same breakpoints as the view.
        var report = ReportView is { ReportDetails.Visibility: Visibility.Visible, ComparisonCard.ActualHeight: > 0 } ready
            ? ready : null;
        double Top(FrameworkElement element) => element.TranslatePoint(default, this).Y;
        Line(0, 10, width * .67, 13);
        Line(0, 34, width * .42);
        if (DataContext is PerformanceViewModel { Applied.HasData: false })
        {
            Line(0, 56, width * .75);
            return;
        }
        const double gap = 10;
        int columns = PerformanceView.CardColumns(width + gap);
        double step = (width + gap) / columns;
        double top = HeaderHeight(width);
        if (report is null || report.Cards.Visibility == Visibility.Visible)
        {
            int rows = 4 / columns;
            double rowHeight = 116;
            if (report is not null)
            {
                top = Top(report.Cards);
                rowHeight = report.Cards.ActualHeight / rows;
            }
            for (int i = 0; i < 4; i++)
            {
                double x = i % columns * step, y = top + i / columns * rowHeight;
                Card(x, y, step - gap, rowHeight - gap);
                Line(x + 14, y + 16, Math.Min(112, step * .4));
                Line(x + 14, y + 39, Math.Min(148, step * .55), 22);
                Line(x + 14, y + 78, Math.Min(188, step * .6));
            }
            top += rows * rowHeight;
            Line(0, top + 6, width * .56);
            top += 38;
        }

        bool stacked = PerformanceView.StackCharts(width);
        void ChartRow(Grid? row, double y)
        {
            if (row?.Visibility == Visibility.Collapsed) return;
            var plot = row?.Children[0] as FrameworkElement;
            var details = row?.Children[1] as FrameworkElement;
            if (plot is not null) y = Top(plot);
            double chart = plot?.ActualWidth ?? (stacked ? width : width * 1.7 / 2.7);
            if (chart < 60) return;
            Card(0, y, chart, plot?.ActualHeight ?? 308);
            Line(14, y + 18, chart * .39, 14);
            Line(14, y + 46, chart * .28);
            for (int i = 0; i < 5; i++)
                Line(16, y + 90 + i * 44, chart - 32, 1);
            if (details?.Visibility == Visibility.Collapsed) return;
            double x = stacked ? 0 : chart + 12;
            if (width - x < 60) return;
            double side = details is not null ? Top(details) : stacked ? y + 320 : y;
            Card(x, side, width - x, details?.ActualHeight ?? (stacked ? 228 : 308));
            Line(x + 14, side + 18, (width - x) * .34, 14);
            for (int i = 0; i < 4; i++)
            {
                double lineY = side + 58 + i * (stacked ? 42 : 58);
                Line(x + 14, lineY, (width - x) * .35);
                Line(x + (width - x) * .68, lineY, (width - x) * .22);
            }
        }

        ChartRow(report?.CurveRow, top);
        top = report is not null ? Top(report.ComparisonCard) : top + (stacked ? 560 : 320);
        double tableHeight = report?.ComparisonCard.ActualHeight ?? 448;
        Card(0, top, width, tableHeight);
        Line(14, top + 18, Math.Min(180, width * .45), 14);
        for (int i = 0; i < 8; i++)
        {
            double y = top + 60 + i * (tableHeight - 80) / 8;
            Line(14, y, width * .28);
            for (int j = 0; j < 3; j++) Line(width * (.46 + .18 * j), y, width * .12);
        }
        ChartRow(report?.DrawdownRow, top + tableHeight + 12);
    }
}
