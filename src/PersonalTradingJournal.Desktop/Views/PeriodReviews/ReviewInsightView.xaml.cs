using System.Windows;
using System.Windows.Controls;

namespace PersonalTradingJournal.Desktop.Views.PeriodReviews;

public partial class ReviewInsightView : UserControl
{
    public ReviewInsightView() => InitializeComponent();

    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || FindName("SourceLinks") is not FrameworkElement links) return;
        bool stack = e.NewSize.Width < 660;
        Grid.SetRow(links, stack ? 1 : 0);
        Grid.SetColumn(links, stack ? 0 : 1);
        Grid.SetColumnSpan(links, stack ? 2 : 1);
        links.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }
}
