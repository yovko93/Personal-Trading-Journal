using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;
using System.Windows.Threading;
using PersonalTradingJournal.Desktop.ViewModels.Setups;

namespace PersonalTradingJournal.Desktop.Views.Setups;

public partial class TradingSetupsView : UserControl
{
    public static readonly DependencyProperty CompactProperty =
        DependencyProperty.Register(nameof(Compact), typeof(bool), typeof(TradingSetupsView));
    public bool Compact => (bool)GetValue(CompactProperty);

    public TradingSetupsView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => SetValue(CompactProperty, e.NewSize.Width < 680);
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is TradingSetupsViewModel previous)
            {
                WeakEventManager<TradingSetupsViewModel, EventArgs>.RemoveHandler(previous, nameof(previous.FocusRequested), MoveFocusToTarget);
                WeakEventManager<TradingSetupsViewModel, EventArgs>.RemoveHandler(previous, nameof(previous.DetailsOpened), ScrollToDetails);
            }
            if (e.NewValue is TradingSetupsViewModel current)
            {
                WeakEventManager<TradingSetupsViewModel, EventArgs>.AddHandler(current, nameof(current.FocusRequested), MoveFocusToTarget);
                WeakEventManager<TradingSetupsViewModel, EventArgs>.AddHandler(current, nameof(current.DetailsOpened), ScrollToDetails);
            }
        };
    }

    private void AnnounceStatus(object sender, DataTransferEventArgs e)
    {
        if (sender is not TextBlock label) return;
        // Visibility is bound separately and can update after Text.
        Dispatcher.InvokeAsync(() => Interactions.LiveAnnouncement.SetText(label, label.Text), DispatcherPriority.Loaded);
    }

    private void ScrollToDetails(object? sender, EventArgs e)
    {
        PageScroll.ScrollToTop();
        Dispatcher.InvokeAsync(() => { if (CloseSetup.IsVisible) CloseSetup.Focus(); }, DispatcherPriority.Input);
    }

    private void MoveFocusToTarget(object? sender, EventArgs e)
    {
        if (sender is not TradingSetupsViewModel vm) return;
        var target = vm.FocusTarget;
        if (target is "Name" or "Details" or "Top") PageScroll.ScrollToTop();
        if (target == "Top") return;
        Dispatcher.InvokeAsync(() =>
        {
            if (!ReferenceEquals(DataContext, vm) || !IsVisible || vm.FocusTarget != target) return;
            FrameworkElement element = target switch
            {
                "Name" => SetupNameInput,
                "Description" => DescriptionInput,
                "Details" => CloseSetup,
                "Error" => EditError,
                "Row" when vm.VisibleRows.FirstOrDefault(row => row.Id == vm.ReturnRowId) is { } row &&
                    SetupRows.ItemContainerGenerator.ContainerFromItem(row) is ContentPresenter item &&
                    SetupRows.ItemTemplate.FindName("RowView", item) is Button button => button,
                _ => SearchBox
            };
            element.Focus();
            // The previously focused row can request scrolling while the editor is being laid out.
            if (target is "Name" or "Details") PageScroll.ScrollToTop();
            else element.BringIntoView();
        }, DispatcherPriority.Input);
    }

    private void ScrollDetailsWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || e.Delta == 0) return;
        // Preserve fractional wheel deltas from precision devices and the Windows wheel preference.
        int lines = SystemParameters.WheelScrollLines;
        double distance = lines < 0 ? PageScroll.ViewportHeight : lines * 16d;
        double offset = Math.Clamp(PageScroll.VerticalOffset - distance * e.Delta / 120d, 0, PageScroll.ScrollableHeight);
        if (offset == PageScroll.VerticalOffset) return;
        PageScroll.ScrollToVerticalOffset(offset);
        e.Handled = true;
    }

    private void PreviewImageUpdated(object sender, DataTransferEventArgs e)
    {
        if (OriginalExample?.Source is null || Window.GetWindow(this)?.IsActive != true) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (BackToCards.IsVisible && Window.GetWindow(this)?.IsActive == true)
            {
                BackToCards.Focus();
                BackToCards.BringIntoView();
            }
        }, DispatcherPriority.Input);
    }

    private void ReturnToGallery(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TradingSetupsViewModel { Preview.Card: { } card }) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (SetupExampleCards.IsVisible &&
                SetupExampleCards.ItemContainerGenerator.ContainerFromItem(card) is ContentPresenter item &&
                SetupExampleCards.ItemTemplate.FindName("OpenExampleCard", item) is Button opener)
                opener.Focus();
        }, DispatcherPriority.Input);
    }
}
