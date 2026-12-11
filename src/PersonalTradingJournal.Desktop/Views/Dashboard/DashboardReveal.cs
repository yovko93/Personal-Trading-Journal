using System.Collections;
using System.Windows;
using System.Windows.Media.Animation;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.Views.Dashboard;

/// <summary>Shares a single animation clock among the visuals for one published Dashboard result.</summary>
public static class DashboardReveal
{
    internal static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(1200);

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.RegisterAttached(
        "Progress", typeof(double), typeof(DashboardReveal),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.Inherits),
        value => value is double progress && progress is >= 0 and <= 1);

    public static readonly DependencyProperty SourceProperty = DependencyProperty.RegisterAttached(
        "Source", typeof(object), typeof(DashboardReveal), new PropertyMetadata(null, OnSourceChanged));

    public static readonly DependencyProperty MotionEnabledProperty = DependencyProperty.RegisterAttached(
        "MotionEnabled", typeof(bool), typeof(DashboardReveal),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits, OnMotionChanged));

    private static readonly DependencyProperty ClockProperty = DependencyProperty.RegisterAttached(
        "Clock", typeof(AnimationClock), typeof(DashboardReveal));

    public static double GetProgress(DependencyObject target) => (double)target.GetValue(ProgressProperty);
    public static void SetProgress(DependencyObject target, double value) => target.SetValue(ProgressProperty, value);
    public static object? GetSource(DependencyObject target) => target.GetValue(SourceProperty);
    public static void SetSource(DependencyObject target, object? value) => target.SetValue(SourceProperty, value);
    public static bool GetMotionEnabled(DependencyObject target) => (bool)target.GetValue(MotionEnabledProperty);
    public static void SetMotionEnabled(DependencyObject target, bool value) => target.SetValue(MotionEnabledProperty, value);
    internal static AnimationClock? GetClock(DependencyObject target) => (AnimationClock?)target.GetValue(ClockProperty);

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
        if (GetSource(host) is null or ICollection { Count: 0 } or DashboardCurrencyPresentation { IsEmpty: true }) return;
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
