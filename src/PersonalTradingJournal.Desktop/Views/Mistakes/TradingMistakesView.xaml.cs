using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using PersonalTradingJournal.Desktop.ViewModels.Mistakes;

namespace PersonalTradingJournal.Desktop.Views.Mistakes;

public partial class TradingMistakesView : UserControl
{
    public static readonly DependencyProperty CompactProperty =
        DependencyProperty.Register(nameof(Compact), typeof(bool), typeof(TradingMistakesView));
    public bool Compact => (bool)GetValue(CompactProperty);

    public TradingMistakesView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => SetValue(CompactProperty, e.NewSize.Width < 680);
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is TradingMistakesViewModel previous)
                WeakEventManager<TradingMistakesViewModel, EventArgs>.RemoveHandler(previous, nameof(previous.FocusRequested), MoveFocusToTarget);
            if (e.NewValue is TradingMistakesViewModel current)
                WeakEventManager<TradingMistakesViewModel, EventArgs>.AddHandler(current, nameof(current.FocusRequested), MoveFocusToTarget);
        };
        Loaded += (_, _) =>
        {
            if (DataContext is TradingMistakesViewModel { FocusTarget.Length: > 0 } vm)
                MoveFocusToTarget(vm, EventArgs.Empty);
        };
    }

    private void AnnounceStatus(object sender, DataTransferEventArgs e)
    {
        if (sender is TextBlock label)
            Dispatcher.InvokeAsync(() => Interactions.LiveAnnouncement.SetText(label, label.Text), DispatcherPriority.Loaded);
    }

    private void MoveFocusToTarget(object? sender, EventArgs e)
    {
        if (sender is not TradingMistakesViewModel vm) return;
        var target = vm.FocusTarget;
        if (target is "Name" or "Details") PageScroll.ScrollToTop();
        Dispatcher.InvokeAsync(() =>
        {
            if (!ReferenceEquals(DataContext, vm) || !IsVisible || vm.FocusTarget != target) return;
            FrameworkElement element = target switch
            {
                "Name" => MistakeNameInput,
                "Description" => DescriptionInput,
                "Details" => CloseMistake,
                "Error" => EditError,
                "SaveError" => SaveError,
                "ActionError" => ActionError,
                "Row" when vm.VisibleRows.FirstOrDefault(row => row.Id == vm.ReturnRowId) is { } row &&
                    MistakeRows.ItemContainerGenerator.ContainerFromItem(row) is ContentPresenter item &&
                    MistakeRows.ItemTemplate.FindName("RowView", item) is Button button => button,
                _ => SearchBox
            };
            element.Focus();
            if (target is "Name" or "Details") PageScroll.ScrollToTop();
            else element.BringIntoView();
        }, DispatcherPriority.Input);
    }
}
