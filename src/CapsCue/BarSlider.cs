using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace CapsCue;

/// <summary>
/// A horizontal slider drawn entirely in OnRender: a thin track, an accent fill and a
/// round thumb. FillOrigin lets the fill start from a middle value (for example 0 on
/// a -1..1 range). EditCompleted fires only for user gestures, never for programmatic
/// Value changes.
/// </summary>
public sealed class BarSlider : RangeBase
{
    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(BarSlider),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillOriginProperty = DependencyProperty.Register(
        nameof(FillOrigin), typeof(double), typeof(BarSlider),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Inset = 10;
    private const double TrackHeight = 4;
    private const double ThumbRadius = 10;

    private static readonly Brush ShadowOuter = Frozen(new SolidColorBrush(Color.FromArgb(0x14, 0, 0, 0)));
    private static readonly Brush ShadowInner = Frozen(new SolidColorBrush(Color.FromArgb(0x1E, 0, 0, 0)));

    // Theme-dependent drawing resources, rebuilt by RefreshTheme.
    private Brush _trackBrush = null!;
    private Brush _accentBrush = null!;
    private Brush _dotBrush = null!;
    private Brush _thumbBrush = null!;
    private Pen _thumbPen = null!;
    private Pen _focusPen = null!;

    private bool _dragging;
    private double _startX;
    private double _startValue;

    public BarSlider()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = System.Windows.Input.Cursors.Hand;
        SnapsToDevicePixels = true;
        Height = 24;
        RefreshTheme();
        Loaded += (_, _) =>
        {
            ThemeManager.Changed += OnThemeChanged;
            OnThemeChanged();
        };
        Unloaded += (_, _) => ThemeManager.Changed -= OnThemeChanged;
    }

    public event EventHandler? EditCompleted;

    public double DefaultValue
    {
        get => (double)GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    public double FillOrigin
    {
        get => (double)GetValue(FillOriginProperty);
        set => SetValue(FillOriginProperty, value);
    }

    private void OnThemeChanged()
    {
        RefreshTheme();
        InvalidateVisual();
    }

    private void RefreshTheme()
    {
        _trackBrush = ThemeManager.Brush("SliderTrackBrush");
        _accentBrush = ThemeManager.Brush("AccentBrush");
        _dotBrush = ThemeManager.Brush("SliderDotBrush");
        _thumbBrush = ThemeManager.Brush("SliderThumbBrush");
        _thumbPen = Frozen(new Pen(ThemeManager.Brush("SliderThumbEdgeBrush"), 1));
        _focusPen = Frozen(new Pen(_accentBrush, 1.5));
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private double TrackWidth => Math.Max(1, ActualWidth - 2 * Inset);

    private double XFor(double value)
    {
        double range = Maximum - Minimum;
        double fraction = range <= 0 ? 0 : Math.Clamp((value - Minimum) / range, 0, 1);
        return Inset + fraction * TrackWidth;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w <= 2 * Inset) return;

        double cy = h / 2;
        dc.DrawRoundedRectangle(_trackBrush, null,
            new Rect(Inset, cy - TrackHeight / 2, w - 2 * Inset, TrackHeight), TrackHeight / 2, TrackHeight / 2);

        double thumbX = XFor(Value);
        double originX = double.IsNaN(FillOrigin) ? Inset : XFor(FillOrigin);
        double left = Math.Min(originX, thumbX), right = Math.Max(originX, thumbX);
        if (right - left > 0.5)
            dc.DrawRoundedRectangle(_accentBrush, null,
                new Rect(left, cy - TrackHeight / 2, right - left, TrackHeight), TrackHeight / 2, TrackHeight / 2);

        if (!double.IsNaN(FillOrigin))
            dc.DrawEllipse(_dotBrush, null, new Point(originX, cy + TrackHeight / 2 + 5), 1, 1);

        var center = new Point(thumbX, cy);
        var shadowCenter = new Point(thumbX, cy + 1.5);
        dc.DrawEllipse(ShadowOuter, null, shadowCenter, ThumbRadius + 1.5, ThumbRadius + 1.5);
        dc.DrawEllipse(ShadowInner, null, shadowCenter, ThumbRadius + 0.5, ThumbRadius + 0.5);
        dc.DrawEllipse(_thumbBrush, _thumbPen, center, ThumbRadius, ThumbRadius);

        if (IsKeyboardFocused)
            dc.DrawEllipse(null, _focusPen, center, ThumbRadius + 2, ThumbRadius + 2);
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

    private double ValueAt(double x) =>
        Minimum + Math.Clamp((x - Inset) / TrackWidth, 0, 1) * (Maximum - Minimum);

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

        double x = e.GetPosition(this).X;
        SetClamped(ValueAt(x));
        _startX = x;
        _startValue = Value;
        _dragging = CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging || !IsMouseCaptured) return;

        double x = e.GetPosition(this).X;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            SetClamped(_startValue + (x - _startX) / TrackWidth * (Maximum - Minimum) / 4);
        else
            SetClamped(ValueAt(x));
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
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? range / 200 : range / 50;
        SetClamped(Value + Math.Sign(e.Delta) * step);
        e.Handled = true;
        Complete();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double range = Maximum - Minimum;
        switch (e.Key)
        {
            case Key.Right:
            case Key.Up:
                SetClamped(Value + range / 100);
                break;
            case Key.Left:
            case Key.Down:
                SetClamped(Value - range / 100);
                break;
            case Key.PageUp:
                SetClamped(Value + range / 10);
                break;
            case Key.PageDown:
                SetClamped(Value - range / 10);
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
