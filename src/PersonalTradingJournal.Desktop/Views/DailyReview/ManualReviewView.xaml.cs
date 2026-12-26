using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PersonalTradingJournal.Desktop.Views.DailyReview;

public partial class ManualReviewView : UserControl
{
    public ManualReviewView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ResetPreview();
        IsVisibleChanged += (_, _) => { if (!IsVisible) ResetPreview(); };
    }

    private void ResetPreview()
    {
        PromptPreview.IsExpanded = false;
        Privacy.IsExpanded = false;
    }

    private void OnStepVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        Dispatcher.InvokeAsync(() =>
        {
            Control target = sender == ResponseStep ? Response : BackToResponse;
            if (!target.IsVisible || !target.IsEnabled) return;
            target.BringIntoView();
            target.Focus();
        }, DispatcherPriority.Loaded);
    }
}
