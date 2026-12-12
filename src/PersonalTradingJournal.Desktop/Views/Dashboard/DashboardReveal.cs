using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PersonalTradingJournal.Desktop.Views.Dashboard;

/// <summary>Shares a single animation clock among the visuals for one published Dashboard result.</summary>
public static class DashboardReveal
{
    internal static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(1200);

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.RegisterAttached(
        "Progress", typeof(double), typeof(DashboardReveal),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.Inherits, OnRevealFrameChanged),
        value => value is double progress && progress is >= 0 and <= 1);

    // Only the card containers opt into opacity and translation. Their contents inherit
    // the same clock for count-ups, chart geometry and the outcome rings.
    public static readonly DependencyProperty OrderProperty = DependencyProperty.RegisterAttached(
        "Order", typeof(int), typeof(DashboardReveal), new PropertyMetadata(-1, OnOrderChanged));

    public static readonly DependencyProperty SlideDistanceProperty = DependencyProperty.RegisterAttached(
        "SlideDistance", typeof(double), typeof(DashboardReveal), new PropertyMetadata(8d, OnRevealFrameChanged));

    public static readonly DependencyProperty SourceProperty = DependencyProperty.RegisterAttached(
        "Source", typeof(object), typeof(DashboardReveal), new PropertyMetadata(null, OnSourceChanged));

    public static readonly DependencyProperty MotionEnabledProperty = DependencyProperty.RegisterAttached(
        "MotionEnabled", typeof(bool), typeof(DashboardReveal),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits, OnMotionChanged));

    private static readonly DependencyProperty ClockProperty = DependencyProperty.RegisterAttached(
        "Clock", typeof(AnimationClock), typeof(DashboardReveal));

    public static double GetProgress(DependencyObject target) => (double)target.GetValue(ProgressProperty);
    public static void SetProgress(DependencyObject target, double value) => target.SetValue(ProgressProperty, value);
    public static int GetOrder(DependencyObject target) => (int)target.GetValue(OrderProperty);
    public static void SetOrder(DependencyObject target, int value) => target.SetValue(OrderProperty, value);
    public static double GetSlideDistance(DependencyObject target) => (double)target.GetValue(SlideDistanceProperty);
    public static void SetSlideDistance(DependencyObject target, double value) => target.SetValue(SlideDistanceProperty, value);
    public static object? GetSource(DependencyObject target) => target.GetValue(SourceProperty);
    public static void SetSource(DependencyObject target, object? value) => target.SetValue(SourceProperty, value);
    public static bool GetMotionEnabled(DependencyObject target) => (bool)target.GetValue(MotionEnabledProperty);
    public static void SetMotionEnabled(DependencyObject target, bool value) => target.SetValue(MotionEnabledProperty, value);
    internal static AnimationClock? GetClock(DependencyObject target) => (AnimationClock?)target.GetValue(ClockProperty);

    private static void OnOrderChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement card) return;
        if ((int)e.NewValue < 0)
        {
            card.ClearValue(UIElement.OpacityProperty);
            card.ClearValue(UIElement.RenderTransformProperty);
            return;
        }

        if ((int)e.OldValue < 0) card.RenderTransform = new TranslateTransform();
        RevealCard(card, (int)e.NewValue, GetProgress(card));
    }

    private static void OnRevealFrameChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement card) return;
        int order = GetOrder(card);
        if (order >= 0) RevealCard(card, order, GetProgress(card));
    }

    private static void RevealCard(FrameworkElement card, int order, double progress)
    {
        const double stagger = 0.02;
        const double fadeSpan = 0.55;
        double start = Math.Min(order * stagger, 1 - fadeSpan);
        double phase = Math.Clamp((progress - start) / fadeSpan, 0, 1);
        double remaining = (1 - phase) * (1 - phase);
        card.Opacity = 1 - remaining;
        if (card.RenderTransform is TranslateTransform slide) slide.Y = GetSlideDistance(card) * remaining;
    }

    private static void OnSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement host) return;
        Stop(host);
        if (e.NewValue is null)
        {
            host.Loaded -= OnLoaded;
            host.Unloaded -= OnUnloaded;
            return;
        }
        if (e.OldValue is null)
        {
            host.Loaded += OnLoaded;
            host.Unloaded += OnUnloaded;
        }
        if (host.IsLoaded) Start(host);
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => Start((FrameworkElement)sender);
    private static void OnUnloaded(object sender, RoutedEventArgs e) => Stop((FrameworkElement)sender);

    private static void OnMotionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && sender is FrameworkElement host && GetClock(host) is not null) Stop(host);
    }

    private static void Start(FrameworkElement host)
    {
        if (!GetMotionEnabled(host) || GetClock(host) is not null) return;
        if (GetSource(host) is null) return;
        var animation = new DoubleAnimation(0, 1, Duration)
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        var clock = animation.CreateClock();
        host.SetValue(ClockProperty, clock);
        clock.Completed += (_, _) =>
        {
            if (ReferenceEquals(GetClock(host), clock)) Stop(host);
        };
        host.ApplyAnimationClock(ProgressProperty, clock);
        // Publish the zero frame before WPF paints the new values.
        clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
    }

    private static void Stop(FrameworkElement host)
    {
        if (GetClock(host) is not { } clock) return;
        host.ClearValue(ClockProperty);
        host.ApplyAnimationClock(ProgressProperty, null);
        clock.Controller!.Remove();
    }
}
