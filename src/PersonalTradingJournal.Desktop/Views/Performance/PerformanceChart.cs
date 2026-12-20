using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PersonalTradingJournal.Desktop.ViewModels.Performance;
using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Views.Performance;

/// <summary>Dashboard's monetary scale and pointer follower, with two independently sized
/// indexed paths. One WPF geometry per series keeps full close detail without a control per Trade.</summary>
public sealed class PerformanceChart : Control
{
    private readonly ToolTip _tip = new() { MaxWidth = 390 };
    private readonly TextBlock _detail = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ChartTooltipFollower _follower;
    private readonly Pen _previousPen = new(Brushes.Gray, 1.8) { DashStyle = DashStyles.Dash };
    private Rect _bounds;
    private ChartValueScale _scale;
    private int _index;
    private bool _previous;
    private Hit? _hover;
    private ContextMenu? _choices;
    private StreamGeometry? _currentPath, _priorPath;

    public static readonly DependencyProperty PlotProperty = DependencyProperty.Register(nameof(Plot),
        typeof(PerformancePlot), typeof(PerformanceChart), new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender, (o, _) => ((PerformanceChart)o).Reset()));
    public PerformancePlot? Plot { get => (PerformancePlot?)GetValue(PlotProperty); set => SetValue(PlotProperty, value); }
    public static readonly DependencyProperty SelectedEpisodeProperty = DependencyProperty.Register(nameof(SelectedEpisode),
        typeof(PerformanceTarget), typeof(PerformanceChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public PerformanceTarget? SelectedEpisode
    {
        get => (PerformanceTarget?)GetValue(SelectedEpisodeProperty);
        set => SetValue(SelectedEpisodeProperty, value);
    }

    public PerformanceChart()
    {
        Focusable = true;
        SetResourceReference(BorderBrushProperty, "PtjTextSecondaryBrush");
        _tip.SetResourceReference(BackgroundProperty, "PtjSurfaceElevatedBrush");
        _detail.SetResourceReference(TextBlock.ForegroundProperty, "PtjTextPrimaryBrush");
        _tip.Content = _detail;
        ToolTip = _tip;
        _follower = new(this, _tip);
        Unloaded += (_, _) => ClosePopups();
        IsEnabledChanged += (_, _) => { if (!IsEnabled) ClosePopups(); };
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartPeer(this);

    private sealed class ChartPeer(PerformanceChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(PerformanceChart);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
    }

    private void ClosePopups()
    {
        if (_choices is not null) _choices.IsOpen = false;
        _follower.ReleaseKeyboard();
    }

    private void Reset()
    {
        AutomationProperties.SetHelpText(this, Plot?.Help ?? "");
        _currentPath = _priorPath = null;
        _bounds = Rect.Empty;
        _hover = null;
        ClosePopups();
        _previous = Plot?.Current.Count == 0;
        _index = -1;
        var vm = DataContext as PerformanceViewModel;
        var prior = Plot?.IsDrawdown == true ? vm?.DrawdownSelection : vm?.CurveSelection;
        if (Plot is { Count: > 0 } plot)
        {
            _scale = ChartValueScale.For([plot.Minimum, plot.Maximum]);
            if (prior is not null)
            {
                var points = prior.Previous ? plot.Previous : plot.Current;
                if (points.Count > 0) _previous = prior.Previous;
                _index = prior.Target?.FindIndex(points, static p => p.Target) ?? -1;
                vm!.RememberPoint(plot, prior.Previous, _index < 0 ? null : points[_index].Target);
            }
            else _index = 0;
            Inspect();
            if (_index < 0 && IsKeyboardFocused && AutomationPeer.ListenerExists(AutomationEvents.Notification))
                UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(
                    AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent,
                    _detail.Text, nameof(PerformanceChart));
        }
        else
        {
            if (Plot is not null && prior is not null) vm!.RememberPoint(Plot, prior.Previous, null);
            _detail.Text = "No complete values to plot.";
            AutomationProperties.SetItemStatus(this, _detail.Text);
        }
    }

    private IReadOnlyList<PlotPoint> Active => Plot is null ? [] : _previous ? Plot.Previous : Plot.Current;
    private double X(int n) => _bounds.Left + n * _bounds.Width / Plot!.Count;
    private double Y(decimal amount) => ScaledY((double)amount);
    private double ScaledY(double amount) => _bounds.Top + (_scale.Maximum - amount) /
        (_scale.Maximum - _scale.Minimum) * _bounds.Height;

    private StreamGeometry PathFor(IReadOnlyList<PlotPoint> points)
    {
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            ctx.BeginFigure(new(X(0), Y(0)), false, false);
            for (int i = 0; i < points.Count; i++)
                ctx.LineTo(new(X(i + 1), Y(points[i].Value)), true, true);
        }
        path.Freeze();
        return path;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, IsKeyboardFocused ? new Pen(Foreground, 1) : null, new Rect(RenderSize));
        if (ActualWidth < 105 || ActualHeight < 70) { _bounds = Rect.Empty; return; }
        FormattedText Text(string text) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11,
            BorderBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (Plot is not { Count: > 0 } plot)
        {
            var empty = Text("No complete values to plot.");
            empty.MaxTextWidth = ActualWidth - 10;
            dc.DrawText(empty, new Point(5, 15));
            return;
        }
        int decimals = Math.Clamp((int)Math.Ceiling(-Math.Log10(_scale.Step)), 0, 8);
        var ticks = Enumerable.Range(0, _scale.TickCount).Select(n => _scale.Minimum + n * _scale.Step).ToArray();
        var labels = ticks.Select(t => Text(ChartValueScale.TickText(t, "", decimals))).ToArray();
        double left = Math.Min(ActualWidth * .42, labels.Max(l => l.Width) + 10);
        var bounds = new Rect(left, 15, ActualWidth - left - 12, ActualHeight - 44);
        if (_bounds != bounds) { _bounds = bounds; _currentPath = _priorPath = null; }
        if (plot.IsDrawdown && SelectedEpisode?.CloseRange is { } range && range.Last < plot.Current.Count)
        {
            double padding = Math.Clamp(bounds.Width / plot.Count / 2, 2, 10);
            double start = Math.Max(bounds.Left, X(range.First + 1) - padding);
            double end = Math.Min(bounds.Right, X(range.Last + 1) + padding);
            dc.PushOpacity(.15);
            dc.DrawRectangle(Foreground, null, new Rect(start, bounds.Top, end - start, bounds.Height));
            dc.Pop();
        }
        for (int i = 0; i < ticks.Length; i++)
        {
            double y = ScaledY(ticks[i]);
            var label = labels[i];
            if (label.Width + 6 > left) label = Text(ticks[i].ToString("0.#E+0", CultureInfo.CurrentCulture));
            dc.DrawText(label, new Point(Math.Max(0, left - label.Width - 6), y - label.Height / 2));
            dc.PushOpacity(Math.Abs(ticks[i]) < _scale.Step / 1000 ? .55 : .17);
            dc.DrawLine(new Pen(BorderBrush, 1), new(left, y), new(bounds.Right, y));
            dc.Pop();
        }

        int slots = Math.Max(1, (int)(bounds.Width / 50));
        for (int i = 0; i <= Math.Min(slots, plot.Count); i++)
        {
            int n = (int)Math.Round((double)i * plot.Count / Math.Min(slots, plot.Count));
            var label = Text(n.ToString(CultureInfo.CurrentCulture));
            dc.DrawText(label, new Point(Math.Min(ActualWidth - label.Width, X(n) - label.Width / 2), bounds.Bottom + 6));
        }
        _previousPen.Brush = BorderBrush;
        if (plot.Previous.Count > 0)
            dc.DrawGeometry(null, _previousPen, _priorPath ??= PathFor(plot.Previous));
        if (plot.Current.Count > 0)
            dc.DrawGeometry(null, new Pen(Foreground, 2.2), _currentPath ??= PathFor(plot.Current));
        void End(IReadOnlyList<PlotPoint> points, Brush color)
        {
            if (points.Count > 0) dc.DrawEllipse(color, null, new(X(points.Count), Y(points[^1].Value)), 3.5, 3.5);
        }
        End(plot.Previous, BorderBrush);
        End(plot.Current, Foreground);
        if ((_hover is not null || IsKeyboardFocused) && DisplayIndex >= 0)
        {
            var center = Position(DisplayIndex, DisplayPoint.Value);
            dc.DrawLine(new Pen(BorderBrush, 1), new(center.X, bounds.Top), new(center.X, bounds.Bottom));
            dc.DrawEllipse(DisplayPrevious ? BorderBrush : Foreground, new Pen(Background, 1), center, 5, 5);
        }
    }

    private int DisplayIndex => _hover?.Index ?? _index;
    private bool DisplayPrevious => _hover?.Previous ?? _previous;
    private PlotPoint DisplayPoint => (DisplayPrevious ? Plot!.Previous : Plot!.Current)[DisplayIndex];

    private void Inspect()
    {
        if (Active.Count == 0) return;
        _detail.Text = DisplayIndex < 0
            ? "The selected observation is no longer available. Use the arrow keys to select another."
            : Plot!.Inspect(DisplayIndex, DisplayPrevious);
        AutomationProperties.SetItemStatus(this, _detail.Text);
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PreviewAt(e.GetPosition(this));
    }

    internal void PreviewAt(Point pointer)
    {
        if (_choices is { IsOpen: true }) return;
        _hover = Nearest(pointer, preview: true);
        Inspect();
    }

    private const double HitRadius = 8;
    private readonly record struct Hit(int Index, bool Previous, double DistanceSquared);
    internal ContextMenu? PeriodChoices => _choices;
    internal Point Position(int index, decimal value) => new(X(index + 1), Y(value));

    // Scan only the slots within reach, even when many closes share one pixel.
    // For hover, also consider the nearest slot away from the line.
    private Hit? Nearest(Point pos, bool preview, bool? series = null)
    {
        if (Plot is not { Count: > 0 } plot || _bounds.Width <= 0) return null;
        double spacing = _bounds.Width / plot.Count;
        double slot = (pos.X - _bounds.Left) / spacing;
        if (slot <= .5 || pos.X > _bounds.Right + HitRadius ||
            pos.Y < _bounds.Top - HitRadius || pos.Y > _bounds.Bottom + HitRadius) return null;
        double reach = Math.Max(preview ? .5 : 0, HitRadius / spacing);
        int first = Math.Max(1, (int)Math.Ceiling(slot - reach));
        int last = Math.Min(plot.Count, (int)Math.Floor(slot + reach));
        Hit? best = null;
        void Check(IReadOnlyList<PlotPoint> points, bool previous)
        {
            for (int i = first - 1; i < Math.Min(last, points.Count); i++)
            {
                double distance = (pos - Position(i, points[i].Value)).LengthSquared;
                if (!preview && distance > HitRadius * HitRadius) continue;
                if (best is null || distance < best.Value.DistanceSquared) best = new(i, previous, distance);
            }
        }
        if (series != true) Check(plot.Current, false);
        if (series != false) Check(plot.Previous, true);
        return best;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        Inspect();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (OpenAt(e.GetPosition(this))) e.Handled = true;
    }

    internal bool OpenAt(Point pos)
    {
        if (!IsEnabled || DataContext is not PerformanceViewModel vm || Plot is not { } plot ||
            Nearest(pos, preview: false) is not { } hit) return false;
        var target = (hit.Previous ? plot.Previous : plot.Current)[hit.Index].Target;
        if (!vm.ViewTradesCommand.CanExecute(target)) return false;
        if (Nearest(pos, preview: false, series: !hit.Previous) is not { } other)
        {
            _hover = null;
            _index = hit.Index;
            _previous = hit.Previous;
            Inspect();
            Focus();
            Open();
            return true;
        }

        ClosePopups();
        var menu = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.MousePoint };
        menu.SetResourceReference(StyleProperty, "PtjEntityActionMenuStyle");
        void Add(PerformanceTarget choice) => menu.Items.Add(new MenuItem
        {
            Header = choice.Label, Command = vm.ViewTradesCommand, CommandParameter = choice
        });
        Add(plot.Current[hit.Previous ? other.Index : hit.Index].Target);
        Add(plot.Previous[hit.Previous ? hit.Index : other.Index].Target);
        menu.Closed += (_, _) => { if (_choices == menu) _choices = null; };
        _choices = menu;
        menu.IsOpen = true;
        return true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (_index >= 0 && Active.Count > 0 && DataContext is PerformanceViewModel vm)
            vm.RememberPoint(Plot!, _previous, Active[_index].Target);
        Inspect();
        if (Active.Count > 0 && !IsMouseOver) _follower.AnchorToKeyboard();
    }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _follower.ReleaseKeyboard();
        InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!SelectByKey(e.Key)) return;
        if (e.Key != Key.Enter) _follower.AnchorToKeyboard();
        e.Handled = true;
    }

    internal bool SelectByKey(Key key)
    {
        // Ignore unsupported keys before promoting a pointer preview to a selection.
        if (Active.Count == 0 || key is not (Key.Left or Key.Right or Key.Home or Key.End or Key.Up or Key.Down or Key.Enter))
            return false;
        if (key is Key.Up or Key.Down && Plot is not { HasCurrent: true, HasPrevious: true }) return false;
        if (_hover is { } hover)
        {
            // A passive hover must not re-arm Enter after a selected observation disappears.
            if (_index >= 0) { _index = hover.Index; _previous = hover.Previous; }
            _hover = null;
            Inspect();
        }
        switch (key)
        {
            case Key.Left: _index--; break;
            case Key.Right: _index++; break;
            case Key.Home: _index = 0; break;
            case Key.End: _index = Active.Count - 1; break;
            case Key.Up: _previous = false; break;
            case Key.Down: _previous = true; break;
            case Key.Enter:
                if (_index >= 0) Open();
                return true;
        }
        _index = Math.Clamp(_index, 0, Active.Count - 1);
        if (DataContext is PerformanceViewModel vm) vm.RememberPoint(Plot!, _previous, Active[_index].Target);
        Inspect();
        return true;
    }

    private void Open()
    {
        if (DataContext is not PerformanceViewModel vm) return;
        var target = Active[_index].Target;
        if (vm.ViewTradesCommand.CanExecute(target)) vm.ViewTradesCommand.Execute(target);
    }
}
