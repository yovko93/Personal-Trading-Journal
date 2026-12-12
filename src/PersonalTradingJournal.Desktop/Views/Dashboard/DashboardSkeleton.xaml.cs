using System.Windows;
using System.Windows.Controls;

namespace PersonalTradingJournal.Desktop.Views.Dashboard;

public partial class DashboardSkeleton : StackPanel
{
    // Fade as the first cards appear, using the same progress as the graphs and numbers.
    private const double FadeEnd = 0.32;

    public static readonly DependencyProperty IsPendingProperty = DependencyProperty.Register(
        nameof(IsPending), typeof(bool), typeof(DashboardSkeleton),
        new PropertyMetadata(false, (sender, _) => ((DashboardSkeleton)sender).UpdatePending()));

    static DashboardSkeleton()
    {
        DashboardReveal.ProgressProperty.OverrideMetadata(typeof(DashboardSkeleton),
            new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.Inherits,
                (sender, e) => ((DashboardSkeleton)sender).UpdateFade((double)e.NewValue)));
    }

    public DashboardSkeleton()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
    }

    public bool IsPending
    {
        get => (bool)GetValue(IsPendingProperty);
        set => SetValue(IsPendingProperty, value);
    }

    private void UpdatePending()
    {
        if (IsPending)
        {
            Opacity = 1;
            Visibility = Visibility.Visible;
        }
        else UpdateFade(DashboardReveal.GetProgress(this));
    }

    private void UpdateFade(double progress)
    {
        if (IsPending || Visibility != Visibility.Visible) return;
        if (progress >= FadeEnd) Visibility = Visibility.Collapsed;
        else Opacity = 1 - progress / FadeEnd;
    }
}
