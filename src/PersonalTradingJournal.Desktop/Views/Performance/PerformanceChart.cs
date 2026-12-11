using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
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
    private StreamGeometry? _currentPath, _priorPath;

    public static readonly DependencyProperty PlotProperty = DependencyProperty.Register(nameof(Plot),
        typeof(PerformancePlot), typeof(PerformanceChart), new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender, (o, _) => ((PerformanceChart)o).Reset()));
    public PerformancePlot? Plot { get => (PerformancePlot?)GetValue(PlotProperty); set => SetValue(PlotProperty, value); }

    public PerformanceChart()
    {
        Focusable = true;
        SetResourceReference(BorderBrushProperty, "PtjTextSecondaryBrush");
        _tip.SetResourceReference(BackgroundProperty, "PtjSurfaceElevatedBrush");
        _detail.SetResourceReference(TextBlock.ForegroundProperty, "PtjTextPrimaryBrush");
        _tip.Content = _detail;
        ToolTip = _tip;
        _follower = new(this, _tip);
        Unloaded += (_, _) => _follower.ReleaseKeyboard();
        AutomationProperties.SetHelpText(this, "Use Left and Right for observations, Up and Down for periods. Enter opens the selected Trades.");
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartPeer(this);

    private sealed class ChartPeer(PerformanceChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(PerformanceChart);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
    }

    private void Reset()
    {
        _currentPath = _priorPath = null;
        _follower.ReleaseKeyboard();
        _previous = Plot?.Current.Count == 0;
        _index = -1;
        if (Plot is { Count: > 0 } plot)
        {
            _scale = ChartValueScale.For([plot.Minimum, plot.Maximum]);
            if (DataContext is PerformanceViewModel { ReturnPoint: { } prior } vm &&
                vm.ReturnFocus == (plot.IsDrawdown ? "drawdown" : "curve"))
            {
                var points = prior.Previous ? plot.Previous : plot.Current;
                if (points.Count > 0) _previous = prior.Previous;
                for (int i = 0; i < points.Count; i++)
                {
                    if (!points[i].Target.SameSelection(prior)) continue;
                    _index = i;
                    break;
                }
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
        if (ActualWidth < 105 || ActualHeight < 70) return;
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
        if ((IsKeyboardFocused || IsMouseOver) && _index >= 0)
        {
            var center = new Point(X(_index + 1), Y(Active[_index].Value));
            dc.DrawLine(new Pen(BorderBrush, 1), new(center.X, bounds.Top), new(center.X, bounds.Bottom));
            dc.DrawEllipse(_previous ? BorderBrush : Foreground, new Pen(Background, 1), center, 5, 5);
        }
    }

    private void Inspect()
    {
        if (Active.Count == 0) return;
        _detail.Text = _index < 0
            ? "The selected observation is no longer available. Use the arrow keys to select another."
            : Active[_index].Target.Details;
        AutomationProperties.SetItemStatus(this, _detail.Text);
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SelectAt(e.GetPosition(this));
    }

    private bool SelectAt(Point pos)
    {
        if (Plot is not { Count: > 0 } plot || _bounds.Width == 0 || !_bounds.Contains(pos)) return false;
        int slot = (int)Math.Round((pos.X - _bounds.X) * plot.Count / _bounds.Width);
        if (slot == 0) return false; // The zero baseline has no contributing Trades.
        _index = Math.Min(slot, plot.Count) - 1;
        _previous = _index >= plot.Current.Count || (_index < plot.Previous.Count &&
            Math.Abs(pos.Y - Y(plot.Previous[_index].Value)) < Math.Abs(pos.Y - Y(plot.Current[_index].Value)));
        Inspect();
        return true;
    }

    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); InvalidateVisual(); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!SelectAt(e.GetPosition(this))) return;
        Focus();
        Open();
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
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
        if (Active.Count == 0) return false;
        switch (key)
        {
            case Key.Left: _index--; break;
            case Key.Right: _index++; break;
            case Key.Home: _index = 0; break;
            case Key.End: _index = Active.Count - 1; break;
            case Key.Up when Plot!.Current.Count > 0: _previous = false; break;
            case Key.Down when Plot!.Previous.Count > 0: _previous = true; break;
            case Key.Enter:
                if (_index >= 0) Open();
                return true;
            default: return false;
        }
        _index = Math.Clamp(_index, 0, Active.Count - 1);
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
