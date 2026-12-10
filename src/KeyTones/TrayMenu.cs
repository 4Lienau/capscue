using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace KeyTonesWin;

/// <summary>
/// The tray icon's right-click menu: a WPF ContextMenu styled like the settings window.
/// Checkable items only reflect state set through <see cref="Update"/>; clicks raise events.
/// </summary>
public sealed class TrayMenu
{
    private Window? _helper;

    public ContextMenu Menu { get; }
    public MenuItem SettingsItem { get; }
    public MenuItem MuteItem { get; }
    public MenuItem GlowItem { get; }
    public MenuItem AppItem { get; }
    public MenuItem StartupItem { get; }
    public MenuItem ExitItem { get; }

    public event Action? SettingsRequested;
    public event Action? MuteToggled;
    public event Action? GlowToggled;
    public event Action? AppToggled;
    public event Action? StartupToggled;
    public event Action? ExitRequested;

    public TrayMenu()
    {
        var app = System.Windows.Application.Current;
        var itemStyle = (Style)app.FindResource("TrayMenuItemStyle");
        var separatorStyle = (Style)app.FindResource("TrayMenuSeparatorStyle");

        Menu = new ContextMenu { Style = (Style)app.FindResource("TrayMenuStyle") };

        SettingsItem = MakeItem("Settings...", "", false, itemStyle, () => SettingsRequested?.Invoke());
        MuteItem = MakeItem("Mute", "", true, itemStyle, () => MuteToggled?.Invoke());
        GlowItem = MakeItem("Visual feedback", "", true, itemStyle, () => GlowToggled?.Invoke());
        AppItem = MakeItem("Exclude active app", "", false, itemStyle, () => AppToggled?.Invoke());
        StartupItem = MakeItem("Start with Windows", "", true, itemStyle, () => StartupToggled?.Invoke());
        ExitItem = MakeItem("Exit", "", false, itemStyle, () => ExitRequested?.Invoke());

        Menu.Items.Add(SettingsItem);
        Menu.Items.Add(new Separator { Style = separatorStyle });
        Menu.Items.Add(MuteItem);
        Menu.Items.Add(GlowItem);
        Menu.Items.Add(AppItem);
        Menu.Items.Add(new Separator { Style = separatorStyle });
        Menu.Items.Add(StartupItem);
        Menu.Items.Add(new Separator { Style = separatorStyle });
        Menu.Items.Add(ExitItem);

        Menu.Closed += (_, _) => _helper?.Hide();
    }

    private static MenuItem MakeItem(string header, string glyph, bool hasSwitch, Style style, Action onClick)
    {
        var item = new MenuItem
        {
            Header = header,
            Tag = glyph,
            Style = style,
            IsCheckable = false,
            // The item template shows the switch only when this marker is set.
            InputGestureText = hasSwitch ? "switch" : string.Empty,
        };
        item.Click += (_, _) => onClick();
        return item;
    }

    public void Update(bool muted, bool glowEnabled, string appText, bool appEnabled, bool startWithWindows)
    {
        MuteItem.IsChecked = muted;
        GlowItem.IsChecked = glowEnabled;
        AppItem.Header = appText;
        AppItem.IsEnabled = appEnabled;
        StartupItem.IsChecked = startWithWindows;
    }

    public void ShowAtCursor()
    {
        // A menu opened from a tray icon only closes on an outside click when a window
        // of this process is in the foreground, so park a tiny invisible one at the cursor.
        if (_helper == null)
        {
            _helper = new Window
            {
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Transparent,
                Width = 0,
                Height = 0,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            _helper.Deactivated += (_, _) =>
            {
                if (Menu.IsOpen) Menu.IsOpen = false;
            };
        }

        var pos = System.Windows.Forms.Cursor.Position;
        _helper.Left = pos.X;
        _helper.Top = pos.Y;
        _helper.Show();
        _helper.Activate();
        SetForegroundWindow(new WindowInteropHelper(_helper).Handle);

        Menu.Placement = PlacementMode.MousePoint;
        Menu.IsOpen = true;
    }

    /// <summary>Releases the helper window. Call on app exit.</summary>
    public void Close()
    {
        Menu.IsOpen = false;
        _helper?.Close();
        _helper = null;
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
