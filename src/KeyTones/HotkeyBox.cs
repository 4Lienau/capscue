using System.Globalization;
using System.Windows;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using System.Windows.Input;
using System.Windows.Media;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;

namespace KeyTonesWin;

/// <summary>
/// Shows a global shortcut and captures a new one. It never changes its own
/// Hotkey: it raises HotkeyEntered and the window decides whether to accept it.
/// Drawn in OnRender so it needs no XAML template.
/// </summary>
public sealed class HotkeyBox : WpfButtonBase
{
    public static readonly DependencyProperty HotkeyProperty = DependencyProperty.Register(
        nameof(Hotkey), typeof(HotkeySetting), typeof(HotkeyBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly WpfBrush Accent = Frozen("#2F7BF6");
    private static readonly WpfBrush Normal = Frozen("#E9E9E9");
    private static readonly WpfBrush Hover = Frozen("#E2E2E2");
    private static readonly WpfBrush TextBrush = Frozen("#1D1D1F");
    private static readonly WpfBrush MutedBrush = Frozen("#6E6E73");

    private bool _capturing;

    public HotkeyBox()
    {
        Height = 32;
        MinWidth = 200;
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = System.Windows.Input.Cursors.Hand;
    }

    public HotkeySetting? Hotkey
    {
        get => (HotkeySetting?)GetValue(HotkeyProperty);
        set => SetValue(HotkeyProperty, value);
    }

    /// <summary>Raised when the user enters a new combination, or null when they clear it.</summary>
    public event Action<HotkeyBox, HotkeySetting?>? HotkeyEntered;

    /// <summary>
    /// The decision logic, kept pure so it can be tested without key presses:
    /// the setting for a valid combination, or null for a modifier key, Key.None,
    /// or no modifier held.
    /// </summary>
    public static HotkeySetting? FromKey(Key key, ModifierKeys modifiers)
    {
        if (key == Key.None) return null;

        var mods = HotkeyModifiers.None;
        if (modifiers.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Ctrl;
        if (modifiers.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
        if (modifiers.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
        if (modifiers.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;
        if (mods == HotkeyModifiers.None) return null;

        var setting = new HotkeySetting { Modifiers = mods, Key = KeyInterop.VirtualKeyFromKey(key) };
        return setting.IsValid ? setting : null;
    }

    protected override void OnClick()
    {
        base.OnClick();
        BeginCapture();
    }

    private void BeginCapture()
    {
        Focus();
        _capturing = true;
        InvalidateVisual();
    }

    private void EndCapture()
    {
        _capturing = false;
        InvalidateVisual();
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!_capturing) return;

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        if (key == Key.Escape)
        {
            EndCapture();
            return;
        }
        if (mods == ModifierKeys.None && key is Key.Back or Key.Delete)
        {
            EndCapture();
            HotkeyEntered?.Invoke(this, null);
            return;
        }

        var setting = FromKey(key, mods);
        if (setting == null) return;
        EndCapture();
        HotkeyEntered?.Invoke(this, setting);
    }

    // ButtonBase already turns Space into a click; Enter needs this.
    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!_capturing && !e.Handled && e.Key == Key.Enter)
        {
            e.Handled = true;
            BeginCapture();
        }
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _capturing = false;
        InvalidateVisual();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnMouseEnter(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        bool focusCue = _capturing || IsKeyboardFocused;
        System.Windows.Media.Pen? pen = focusCue ? new System.Windows.Media.Pen(Accent, 1.5) : null;
        pen?.Freeze();
        var rect = new Rect(0.75, 0.75, Math.Max(0, w - 1.5), Math.Max(0, h - 1.5));
        dc.DrawRoundedRectangle(IsMouseOver ? Hover : Normal, pen, rect, 8, 8);

        string text;
        WpfBrush brush = TextBrush;
        if (_capturing) text = "Press a shortcut...";
        else if (Hotkey is { } hk) text = hk.ToString();
        else
        {
            text = "None";
            brush = MutedBrush;
        }

        var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
            typeface, 13.5, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(1, w - 16),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
        };
        dc.DrawText(formatted, new System.Windows.Point(8, (h - formatted.Height) / 2));
    }

    private static WpfBrush Frozen(string hex)
    {
        var brush = new SolidColorBrush((WpfColor)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
