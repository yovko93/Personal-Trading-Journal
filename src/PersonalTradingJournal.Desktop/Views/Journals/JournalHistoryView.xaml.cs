using System.Windows;
using System.Windows.Controls;

namespace PersonalTradingJournal.Desktop.Views.Journals;

public partial class JournalHistoryView : UserControl
{
    public JournalHistoryView()
    {
        InitializeComponent();
        HistoryFrom.Language = HistoryThrough.Language = System.Windows.Markup.XmlLanguage.GetLanguage(
            System.Globalization.CultureInfo.CurrentCulture.IetfLanguageTag);
        SizeChanged += (_, e) => SetValue(IsCompactProperty, e.NewSize.Width < 720);
    }

    internal void FocusSearch()
    {
        HistoryExpander.IsExpanded = true;
        HistorySearch.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (!HistorySearch.IsVisible) return;
            HistorySearch.BringIntoView();
            HistorySearch.Focus();
            HistorySearch.SelectAll();
        }));
    }

    // Pure layout state; never changes history filters, pages or editor state.
    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(
        nameof(IsCompact), typeof(bool), typeof(JournalHistoryView), new PropertyMetadata(false));
    public bool IsCompact => (bool)GetValue(IsCompactProperty);
}
