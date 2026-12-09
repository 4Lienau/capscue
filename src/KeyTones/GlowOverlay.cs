using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Rectangle = System.Windows.Shapes.Rectangle;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using WinForms = System.Windows.Forms;

namespace KeyTonesWin;

/// <summary>
/// A borderless, click-through, never-activating window pinned along one edge of a
/// display. It holds one gradient band per key group, each with its own color, size
/// and fade time. Pulse flashes one group's band and fades it out; bands of
/// different groups animate independently so quick typing overlaps naturally.
/// </summary>
public sealed class GlowOverlay : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_LAYERED = 0x80000;

    private const uint SWP_NOSIZE = 0x1;
    private const uint SWP_NOMOVE = 0x2;
    private const uint SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    private const long TopmostReassertMs = 2000;

    private sealed class Band
    {
        public Rectangle Rect = null!;
        public GradientStop[] Stops = null!;
        public LinearGradientBrush Brush = null!;
        public Color Color = Color.FromRgb(0x4D, 0xA3, 0xFF);
        public DoubleAnimation? Fade;
    }

    private readonly Canvas _canvas = new();
    private readonly Dictionary<KeyGroup, Band> _bands = new();
    private GlowSettings _settings = new();
    private IReadOnlyDictionary<KeyGroup, GroupSettings> _groups = new Dictionary<KeyGroup, GroupSettings>();
    private IntPtr _hwnd;
    private (int X, int Y, int W, int H)? _lastRect;
    private long _lastTopmostAssert;

    public GlowOverlay(string? fixedDeviceName = null)
    {
        FixedDeviceName = fixedDeviceName;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 1;
        Height = 1;

        foreach (var group in Enum.GetValues<KeyGroup>())
        {
            var band = new Band();
            band.Stops = new[]
            {
                new GradientStop(WithAlpha(band.Color, 230), 0),
                new GradientStop(WithAlpha(band.Color, 110), 0.25),
                new GradientStop(WithAlpha(band.Color, 30), 0.6),
                new GradientStop(WithAlpha(band.Color, 0), 1),
            };
            band.Brush = new LinearGradientBrush(new GradientStopCollection(band.Stops));
            band.Rect = new Rectangle { Opacity = 0, Fill = band.Brush };
            _bands[group] = band;
            _canvas.Children.Add(band.Rect);
        }
        Content = _canvas;

        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    /// <summary>When set, this overlay always covers that display and ignores GlowSettings.Display.</summary>
    public string? FixedDeviceName { get; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        int style = GetWindowLong(_hwnd, GWL_EXSTYLE);
        SetWindowLong(_hwnd, GWL_EXSTYLE,
            style | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED);

        Reposition(force: true);
    }

    protected override void OnClosed(EventArgs e)
    {
        // Static event: without this the overlay would be kept alive forever.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        base.OnClosed(e);
    }

    public void Configure(GlowSettings settings, IReadOnlyDictionary<KeyGroup, GroupSettings> groups)
    {
        _settings = settings;
        _groups = groups;

        foreach (var (group, band) in _bands)
        {
            groups.TryGetValue(group, out var gs);

            // A color that does not parse keeps the previous one.
            if (gs != null && TryParseColor(gs.GlowColor, out var color) && color != band.Color)
            {
                band.Color = color;
                band.Stops[0].Color = WithAlpha(color, 230);
                band.Stops[1].Color = WithAlpha(color, 110);
                band.Stops[2].Color = WithAlpha(color, 30);
                band.Stops[3].Color = WithAlpha(color, 0);
            }

            ApplyGradientDirection(band);
            band.Rect.OpacityMask = (gs?.GlowWidth ?? 100) < 99.5 ? CreateSoftEnds() : null;

            var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(gs?.GlowFadeMs ?? 400))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            };
            fade.Freeze();
            band.Fade = fade;
        }

        Reposition(force: true);
    }

    public void Pulse(KeyGroup group)
    {
        if (_hwnd != IntPtr.Zero)
        {
            // Cheap when the target is unchanged: the rectangle cache skips the call.
            Reposition(force: false);

            long now = Environment.TickCount64;
            if (now - _lastTopmostAssert > TopmostReassertMs)
            {
                // The taskbar can climb above other topmost windows.
                SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                _lastTopmostAssert = now;
            }
        }

        if (_bands.TryGetValue(group, out var band) && band.Fade != null)
            band.Rect.BeginAnimation(OpacityProperty, band.Fade);
    }

    public static bool TryParseColor(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            color = (Color)System.Windows.Media.ColorConverter.ConvertFromString(text);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    // Fades the two ends of a shortened band so it does not stop with a hard edge.
    private LinearGradientBrush CreateSoftEnds()
    {
        bool horizontal = _settings.Edge is GlowEdge.Bottom or GlowEdge.Top;
        return new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Colors.Transparent, 0),
            new GradientStop(Colors.Black, 0.15),
            new GradientStop(Colors.Black, 0.85),
            new GradientStop(Colors.Transparent, 1),
        }, new Point(0, 0), horizontal ? new Point(1, 0) : new Point(0, 1));
    }

    // Gradients run from the screen edge inward.
    private void ApplyGradientDirection(Band band)
    {
        (band.Brush.StartPoint, band.Brush.EndPoint) = _settings.Edge switch
        {
            GlowEdge.Top => (new Point(0, 0), new Point(0, 1)),
            GlowEdge.Left => (new Point(0, 0), new Point(1, 0)),
            GlowEdge.Right => (new Point(1, 0), new Point(0, 0)),
            _ => (new Point(0, 1), new Point(0, 0)),
        };
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => Reposition(force: true));

    private WinForms.Screen ResolveScreen()
    {
        var primary = WinForms.Screen.PrimaryScreen ?? WinForms.Screen.AllScreens[0];

        if (FixedDeviceName != null)
        {
            foreach (var screen in WinForms.Screen.AllScreens)
                if (screen.DeviceName == FixedDeviceName) return screen;
            return primary;
        }

        string display = _settings.Display ?? GlowSettings.PrimaryDisplay;

        if (display == GlowSettings.ActiveDisplay)
        {
            var foreground = GetForegroundWindow();
            return foreground == IntPtr.Zero ? primary : WinForms.Screen.FromHandle(foreground);
        }

        if (display != GlowSettings.PrimaryDisplay && display != GlowSettings.AllDisplays)
        {
            foreach (var screen in WinForms.Screen.AllScreens)
                if (screen.DeviceName == display) return screen;
        }
        return primary;
    }

    private double MaxGlowHeight()
    {
        double max = 10;
        foreach (var gs in _groups.Values)
            max = Math.Max(max, gs.GlowHeight ?? 120);
        return max;
    }

    private void Reposition(bool force)
    {
        if (_hwnd == IntPtr.Zero) return;

        var bounds = ResolveScreen().Bounds;
        bool horizontal = _settings.Edge is GlowEdge.Bottom or GlowEdge.Top;
        int axis = horizontal ? bounds.Height : bounds.Width;

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        int t = (int)Math.Round(MaxGlowHeight() * scale);
        t = Math.Max(1, Math.Min(t, axis / 2));

        var rect = _settings.Edge switch
        {
            GlowEdge.Top => (bounds.Left, bounds.Top, bounds.Width, t),
            GlowEdge.Left => (bounds.Left, bounds.Top, t, bounds.Height),
            GlowEdge.Right => (bounds.Right - t, bounds.Top, t, bounds.Height),
            _ => (bounds.Left, bounds.Bottom - t, bounds.Width, t),
        };

        if (!force && _lastRect == rect) return;
        _lastRect = rect;
        SetWindowPos(_hwnd, HWND_TOPMOST, rect.Item1, rect.Item2, rect.Item3, rect.Item4, SWP_NOACTIVATE);
        _lastTopmostAssert = Environment.TickCount64;

        // DPI scale and edge length may have changed with the rectangle.
        double edgeLenDip = (horizontal ? bounds.Width : bounds.Height) / scale;
        LayoutBands(edgeLenDip, t / scale, horizontal);
    }

    private void LayoutBands(double edgeLenDip, double tDip, bool horizontal)
    {
        foreach (var (group, band) in _bands)
        {
            _groups.TryGetValue(group, out var gs);
            double h = Math.Min(gs?.GlowHeight ?? 120, tDip);
            double len = (gs?.GlowWidth ?? 100) / 100 * edgeLenDip;
            double offset = (edgeLenDip - len) / 2 * (1 + (gs?.GlowPosition ?? 0));

            double left, top, width, height;
            switch (_settings.Edge)
            {
                case GlowEdge.Top:
                    (left, top, width, height) = (offset, 0, len, h);
                    break;
                case GlowEdge.Left:
                    (left, top, width, height) = (0, offset, h, len);
                    break;
                case GlowEdge.Right:
                    (left, top, width, height) = (tDip - h, offset, h, len);
                    break;
                default:
                    (left, top, width, height) = (offset, tDip - h, len, h);
                    break;
            }

            Canvas.SetLeft(band.Rect, left);
            Canvas.SetTop(band.Rect, top);
            band.Rect.Width = Math.Max(0, width);
            band.Rect.Height = Math.Max(0, height);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
}
