using System.Windows;
using System.Windows.Controls;

namespace PersonalTradingJournal.Desktop.Views.Dashboard;

/// <summary>Shares the available width between cards and sizes every row for its tallest content.</summary>
public sealed class DashboardCardPanel : Panel
{
    public static readonly DependencyProperty MinimumCardWidthProperty = DependencyProperty.Register(
        nameof(MinimumCardWidth), typeof(double), typeof(DashboardCardPanel),
        new FrameworkPropertyMetadata(240d, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is double width && double.IsFinite(width) && width > 0);

    public static readonly DependencyProperty MinimumCardHeightProperty = DependencyProperty.Register(
        nameof(MinimumCardHeight), typeof(double), typeof(DashboardCardPanel),
        new FrameworkPropertyMetadata(104d, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is double height && double.IsFinite(height) && height >= 0);

    public static readonly DependencyProperty MaximumColumnsProperty = DependencyProperty.Register(
        nameof(MaximumColumns), typeof(int), typeof(DashboardCardPanel),
        new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is int columns && columns > 0);

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(DashboardCardPanel),
        new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is double spacing && double.IsFinite(spacing) && spacing >= 0);

    public double MinimumCardWidth
    {
        get => (double)GetValue(MinimumCardWidthProperty);
        set => SetValue(MinimumCardWidthProperty, value);
    }

    public double MinimumCardHeight
    {
        get => (double)GetValue(MinimumCardHeightProperty);
        set => SetValue(MinimumCardHeightProperty, value);
    }

    public int MaximumColumns
    {
        get => (int)GetValue(MaximumColumnsProperty);
        set => SetValue(MaximumColumnsProperty, value);
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int count = VisibleCardCount();
        if (count == 0) return default;

        int columns = Columns(availableSize.Width, count);
        double width = double.IsPositiveInfinity(availableSize.Width)
            ? columns * MinimumCardWidth + (columns - 1) * Spacing
            : availableSize.Width;
        var cardConstraint = new Size(CardWidth(width, columns), double.PositiveInfinity);
        double height = MinimumCardHeight;
        foreach (UIElement card in InternalChildren)
        {
            if (card.Visibility == Visibility.Collapsed) continue;
            card.Measure(cardConstraint);
            height = Math.Max(height, card.DesiredSize.Height);
        }
        int rows = (count - 1) / columns + 1;
        return new Size(width, rows * height + (rows - 1) * Spacing);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int count = VisibleCardCount();
        if (count == 0) return finalSize;

        int columns = Columns(finalSize.Width, count);
        int rows = (count - 1) / columns + 1;
        double width = CardWidth(finalSize.Width, columns);
        double height = Math.Max(0, (finalSize.Height - (rows - 1) * Spacing) / rows);
        int index = 0;
        foreach (UIElement card in InternalChildren)
        {
            if (card.Visibility == Visibility.Collapsed) continue;
            double x = index % columns * (width + Spacing);
            double y = index / columns * (height + Spacing);
            card.Arrange(new Rect(x, y, width, height));
            index++;
        }
        return finalSize;
    }

    private int Columns(double width, int count) =>
        (int)Math.Clamp(Math.Floor((width + Spacing) / (MinimumCardWidth + Spacing)), 1, Math.Min(count, MaximumColumns));

    private double CardWidth(double width, int columns) => Math.Max(0, (width - (columns - 1) * Spacing) / columns);

    private int VisibleCardCount() => InternalChildren.Cast<UIElement>().Count(card => card.Visibility != Visibility.Collapsed);
}
