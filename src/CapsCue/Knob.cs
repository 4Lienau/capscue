using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace CapsCue;

/// <summary>
/// A rotary knob drawn entirely in OnRender. Drag up/down, scroll, or use the
/// keyboard to change the value; double-click resets to DefaultValue. EditCompleted
/// fires only for user gestures, never for programmatic Value changes.
/// </summary>
public sealed class Knob : RangeBase
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(Knob),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(Knob),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TickCountProperty = DependencyProperty.Register(
        nameof(TickCount), typeof(int), typeof(Knob),
        new FrameworkPropertyMetadata(11, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// 0 = continuous. Above 0, drags land on multiples of Snap (hold Shift to skip that),
    /// and the wheel and arrow keys move by exactly Snap. Programmatic values are never rounded.
    /// </summary>
    public static readonly DependencyProperty SnapProperty = DependencyProperty.Register(
        nameof(Snap), typeof(double), typeof(Knob), new FrameworkPropertyMetadata(0.0));

    private const double LabelStrip = 18;
    private const double SweepDegrees = 270;
    private const double StartDegrees = 225;
    private const double DragRangePixels = 160;

    private static readonly Brush ShadowOuter = Frozen(new SolidColorBrush(Color.FromArgb(0x14, 0, 0, 0)));
    private static readonly Brush ShadowInner = Frozen(new SolidColorBrush(Color.FromArgb(0x1E, 0, 0, 0)));
    private static readonly Typeface LabelFont = new("Segoe UI");

    // Theme-dependent drawing resources, rebuilt by RefreshTheme.
    private Pen _tickPen = null!;
    private Pen _endTickPen = null!;
    private Brush _capBrush = null!;
    private Pen _capPen = null!;
    private Brush _inkBrush = null!;
    private Pen _pointerPen = null!;
    private Pen _focusPen = null!;

    private bool _dragging;
    private double _startY;
    private double _startValue;

    public Knob()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = System.Windows.Input.Cursors.SizeNS;
        SnapsToDevicePixels = true;
        RefreshTheme();
        Loaded += (_, _) =>
        {
            ThemeManager.Changed += OnThemeChanged;
            OnThemeChanged();
        };
        Unloaded += (_, _) => ThemeManager.Changed -= OnThemeChanged;
    }

    public event EventHandler? EditCompleted;

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public double DefaultValue
    {
        get => (double)GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    public double Snap
    {
        get => (double)GetValue(SnapProperty);
        set => SetValue(SnapProperty, value);
    }

    public int TickCount
    {
        get => (int)GetValue(TickCountProperty);
        set => SetValue(TickCountProperty, value);
    }

    private void OnThemeChanged()
    {
        RefreshTheme();
        InvalidateVisual();
    }

    private void RefreshTheme()
    {
        var tick = ThemeManager.Brush("KnobTickBrush");
        _tickPen = FrozenPen(tick, 1, round: false);
        _endTickPen = FrozenPen(tick, 2, round: false);
        _capBrush = Frozen(new LinearGradientBrush(
            ((SolidColorBrush)ThemeManager.Brush("KnobCapTopBrush")).Color,
            ((SolidColorBrush)ThemeManager.Brush("KnobCapBottomBrush")).Color, 90));
        _capPen = FrozenPen(ThemeManager.Brush("EdgeBrush"), 1, round: false);
        _inkBrush = ThemeManager.Brush("InkBrush");
        _pointerPen = FrozenPen(_inkBrush, 2.2, round: true);
        _focusPen = FrozenPen(ThemeManager.Brush("AccentBrush"), 1.5, round: false);
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static Pen FrozenPen(Brush brush, double thickness, bool round)
    {
        var pen = new Pen(brush, thickness);
        if (round)
        {
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
        }
        pen.Freeze();
        return pen;
    }

    // Degrees clockwise from 12 o'clock to a point on the sweep, 0..1 along it.
    private static Point OnCircle(Point center, double radius, double fraction)
    {
        double radians = (StartDegrees + SweepDegrees * fraction) * Math.PI / 180;
        return new Point(center.X + radius * Math.Sin(radians), center.Y - radius * Math.Cos(radians));
    }

    private double Fraction()
    {
        double range = Maximum - Minimum;
        return range <= 0 ? 0 : Math.Clamp((Value - Minimum) / range, 0, 1);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        double r = Math.Min(w, h - LabelStrip) / 2;
        if (r <= 0) return;
        var c = new Point(w / 2, (h - LabelStrip) / 2);

        int ticks = TickCount;
        for (int i = 0; i < ticks; i++)
        {
            double f = ticks > 1 ? (double)i / (ticks - 1) : 0;
            var pen = i == 0 || i == ticks - 1 ? _endTickPen : _tickPen;
            dc.DrawLine(pen, OnCircle(c, r * 0.80, f), OnCircle(c, r * 0.97, f));
        }

        var shadowCenter = new Point(c.X, c.Y + 1.5);
        dc.DrawEllipse(ShadowOuter, null, shadowCenter, r * 0.64, r * 0.64);
        dc.DrawEllipse(ShadowInner, null, shadowCenter, r * 0.61, r * 0.61);
        dc.DrawEllipse(_capBrush, _capPen, c, r * 0.58, r * 0.58);

        double fraction = Fraction();
        dc.DrawLine(_pointerPen, OnCircle(c, r * 0.14, fraction), OnCircle(c, r * 0.50, fraction));

        if (IsKeyboardFocused)
            dc.DrawEllipse(null, _focusPen, c, r * 0.62, r * 0.62);

        var text = new FormattedText(Label ?? "", CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
            LabelFont, 12.5, _inkBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point((w - text.Width) / 2, h - LabelStrip + (LabelStrip - text.Height) / 2));
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        InvalidateVisual();
    }

    protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
    {
        base.OnMinimumChanged(oldMinimum, newMinimum);
        InvalidateVisual();
    }

    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);
        InvalidateVisual();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }

    private void SetClamped(double value) => Value = Math.Clamp(value, Minimum, Maximum);

    private void Complete() => EditCompleted?.Invoke(this, EventArgs.Empty);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();

        if (e.ClickCount == 2)
        {
            if (!double.IsNaN(DefaultValue))
            {
                SetClamped(DefaultValue);
                Complete();
            }
            e.Handled = true;
            return;
        }

        _startY = e.GetPosition(this).Y;
        _startValue = Value;
        _dragging = CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging || !IsMouseCaptured) return;

        double delta = _startY - e.GetPosition(this).Y;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) delta /= 4;
        double value = _startValue + delta / DragRangePixels * (Maximum - Minimum);
        if (Snap > 0 && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            value = Math.Round(value / Snap) * Snap;
        SetClamped(value);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        Complete();
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double range = Maximum - Minimum;
        bool fine = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        double step = Snap > 0 ? (fine ? Snap / 10 : Snap) : (fine ? range / 200 : range / 50);
        SetClamped(Value + Math.Sign(e.Delta) * step);
        e.Handled = true;
        Complete();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double range = Maximum - Minimum;
        bool snapped = Snap > 0;
        double small = snapped ? (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Snap / 10 : Snap) : range / 100;
        double large = snapped ? Snap * 5 : range / 10;
        switch (e.Key)
        {
            case Key.Up:
            case Key.Right:
                SetClamped(Value + small);
                break;
            case Key.Down:
            case Key.Left:
                SetClamped(Value - small);
                break;
            case Key.PageUp:
                SetClamped(Value + large);
                break;
            case Key.PageDown:
                SetClamped(Value - large);
                break;
            case Key.Home:
                SetClamped(Minimum);
                break;
            case Key.End:
                SetClamped(Maximum);
                break;
            default:
                return;
        }
        e.Handled = true;
        Complete();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RangeBaseAutomationPeer(this);
}
