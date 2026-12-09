using System.Drawing;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace KeyTonesWin;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private KeyboardHook? _hook;
    private AudioEngine? _audio;
    private WinForms.NotifyIcon? _tray;
    private WinForms.ToolStripMenuItem? _muteMenuItem;
    private Icon? _activeIcon;
    private Icon? _mutedIcon;
    private MainWindow? _settingsWindow;
    private readonly List<GlowOverlay> _glows = new();
    private readonly ForegroundAppTracker _appTracker = new();
    private WinForms.ToolStripMenuItem? _glowMenuItem;

    private readonly Dictionary<KeyGroup, float[]> _sounds = new();

    public static new App Current => (App)System.Windows.Application.Current;

    public AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "KeyTonesWin_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "KeyTones is already running — look for its icon in the system tray.",
                "KeyTones", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        Settings = SettingsStore.Load();

        _audio = new AudioEngine(Settings.MasterVolume);
        RebuildAllSounds();

        _hook = new KeyboardHook
        {
            TripleTapEnabled = Settings.TripleTapMute,
            CapsLockBehavior = Settings.CapsLockMode,
        };
        _hook.KeyPressed += OnKeyPressed;
        _hook.TripleTapDetected += () => SetMuted(!Settings.Muted);
        _hook.Install();
        if (Settings.CapsLockMode != CapsLockMode.Normal)
            KeyboardHook.ClearCapsLockState();

        ApplyGlowSettings();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        CreateTrayIcon();
    }

    private void OnKeyPressed(KeyGroup group)
    {
        if (!Settings.Groups.TryGetValue(group, out var gs)) return;

        // Per-app rules silence both sound and glow, but never apply to this app's own window.
        var app = _appTracker.Current();
        if (!_appTracker.IsSelf && !Settings.Apps.IsActiveFor(app?.Exe)) return;

        // Sound and glow are independent: the glow ignores mute and the sound toggle.
        if (!Settings.Muted && gs.Volume > 0 && _sounds.TryGetValue(group, out var buffer))
            _audio?.Play(buffer);

        if (Settings.Glow.Enabled && gs.GlowEnabled == true)
        {
            // Keep the hook callback fast: do the window work after it returns.
            Dispatcher.BeginInvoke(() => PulseAll(group));
        }
    }

    public AppEntry? LastTypedApp => _appTracker.LastOther;

    public string DescribeToggle(AppEntry app)
    {
        bool listed = Settings.Apps.IsListed(app.Exe);
        return Settings.Apps.Mode == AppFilterMode.AllowedOnly
            ? (listed ? $"Remove {app.Exe} from allowed apps" : $"Allow {app.Exe}")
            : (listed ? $"Include {app.Exe}" : $"Exclude {app.Exe}");
    }

    public void AddApp(AppEntry app)
    {
        var list = Settings.Apps.ActiveList;
        var existing = list.FirstOrDefault(a => string.Equals(a.Exe, app.Exe, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
            existing.Path = app.Path ?? existing.Path;
        else
            list.Add(new AppEntry { Exe = app.Exe, Path = app.Path });
        AppRulesChanged();
    }

    public void RemoveApp(string exe)
    {
        Settings.Apps.ActiveList.RemoveAll(a => string.Equals(a.Exe, exe, StringComparison.OrdinalIgnoreCase));
        AppRulesChanged();
    }

    public void ToggleApp(AppEntry app)
    {
        if (Settings.Apps.IsListed(app.Exe)) RemoveApp(app.Exe);
        else AddApp(app);
    }

    public void SetAppFilterMode(AppFilterMode mode)
    {
        Settings.Apps.Mode = mode;
        AppRulesChanged();
    }

    private void AppRulesChanged()
    {
        SettingsStore.Save(Settings);
        _settingsWindow?.RefreshApps();
    }

    private void PulseAll(KeyGroup group)
    {
        foreach (var glow in _glows) glow.Pulse(group);
    }

    // Follow monitors being added or removed so "all displays" mode keeps one overlay per screen.
    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(ApplyGlowSettings);

    public void ApplyGlowSettings()
    {
        if (!Settings.Glow.Enabled)
        {
            CloseGlows();
            return;
        }

        var wanted = Settings.Glow.Display == GlowSettings.AllDisplays
            ? WinForms.Screen.AllScreens.Select(sc => (string?)sc.DeviceName).ToList()
            : new List<string?> { null };

        if (!_glows.Select(g => g.FixedDeviceName).SequenceEqual(wanted))
        {
            CloseGlows();
            foreach (var name in wanted)
            {
                var glow = new GlowOverlay(name);
                _glows.Add(glow);
                glow.Show();
            }
        }

        foreach (var glow in _glows)
            glow.Configure(Settings.Glow, Settings.Groups);
    }

    private void CloseGlows()
    {
        foreach (var glow in _glows) glow.Close();
        _glows.Clear();
    }

    public void SetGlowEnabled(bool enabled)
    {
        if (Settings.Glow.Enabled == enabled) return;
        Settings.Glow.Enabled = enabled;
        ApplyGlowSettings();
        SettingsStore.Save(Settings);

        if (_glowMenuItem != null) _glowMenuItem.Checked = enabled;
        _settingsWindow?.RefreshGlowState();
    }

    public void RecallSoundDefaults()
    {
        var defaults = AppSettings.DefaultGroups();
        foreach (var (group, gs) in Settings.Groups)
        {
            var d = defaults[group];
            gs.Pitch = d.Pitch;
            gs.LengthMs = d.LengthMs;
            gs.Damping = d.Damping;
            gs.Volume = d.Volume;
        }
        RebuildAllSounds();
        SettingsStore.Save(Settings);
    }

    public void RecallGlowDefaults()
    {
        var fresh = new GlowSettings();
        Settings.Glow.Edge = fresh.Edge;
        Settings.Glow.Display = fresh.Display;

        var defaults = AppSettings.DefaultGroups();
        foreach (var (group, gs) in Settings.Groups)
        {
            gs.GlowEnabled = defaults[group].GlowEnabled;
            gs.GlowColor = defaults[group].GlowColor;
            gs.GlowFadeMs = defaults[group].GlowFadeMs;
            gs.GlowHeight = defaults[group].GlowHeight;
            gs.GlowWidth = defaults[group].GlowWidth;
            gs.GlowPosition = defaults[group].GlowPosition;
        }
        ApplyGlowSettings();
        SettingsStore.Save(Settings);
    }

    /// <summary>Pulse a group's color regardless of its own glow flag, so color edits are visible.</summary>
    public void PreviewGlow(KeyGroup group)
    {
        if (!Settings.Glow.Enabled) return;
        PulseAll(group);
    }

    public void RebuildSound(KeyGroup group)
    {
        var gs = Settings.Groups[group];
        _sounds[group] = ToneSynth.Render(gs.Pitch, gs.LengthMs, gs.Damping, gs.Volume);
    }

    public void RebuildAllSounds()
    {
        foreach (var group in Settings.Groups.Keys)
            RebuildSound(group);
    }

    public void PlayPreview(KeyGroup group)
    {
        if (_sounds.TryGetValue(group, out var buffer))
            _audio?.Play(buffer);

        // Mirror what typing would do for this group.
        if (Settings.Groups.TryGetValue(group, out var gs) && gs.GlowEnabled == true)
            PreviewGlow(group);
    }

    public void SetMasterVolume(double volume)
    {
        Settings.MasterVolume = volume;
        if (_audio != null) _audio.MasterVolume = (float)volume;
    }

    public void SetTripleTapMute(bool enabled)
    {
        Settings.TripleTapMute = enabled;
        if (_hook != null) _hook.TripleTapEnabled = enabled;
    }

    public void SetCapsLockMode(CapsLockMode mode)
    {
        Settings.CapsLockMode = mode;
        if (_hook != null) _hook.CapsLockBehavior = mode;
        if (mode != CapsLockMode.Normal)
            KeyboardHook.ClearCapsLockState();
    }

    public void SetMuted(bool muted)
    {
        if (Settings.Muted == muted) return;
        Settings.Muted = muted;
        SettingsStore.Save(Settings);

        _audio?.Play(ToneSynth.RenderBlip(rising: !muted));

        // Mute can be toggled from the hook (UI thread) or tray; keep all
        // UI updates on the dispatcher to be safe.
        Dispatcher.Invoke(() =>
        {
            if (_tray != null && _activeIcon != null && _mutedIcon != null)
            {
                _tray.Icon = muted ? _mutedIcon : _activeIcon;
                _tray.Text = muted ? "KeyTones (muted)" : "KeyTones";
            }
            if (_muteMenuItem != null) _muteMenuItem.Checked = muted;
            _settingsWindow?.RefreshMuteState();
        });
    }

    private void CreateTrayIcon()
    {
        _activeIcon = CreateIcon(muted: false);
        _mutedIcon = CreateIcon(muted: true);

        var menu = new WinForms.ContextMenuStrip();

        var settingsItem = new WinForms.ToolStripMenuItem("Settings…");
        settingsItem.Click += (_, _) => ShowSettingsWindow();
        menu.Items.Add(settingsItem);

        menu.Items.Add(new WinForms.ToolStripSeparator());

        _muteMenuItem = new WinForms.ToolStripMenuItem("Mute") { Checked = Settings.Muted };
        _muteMenuItem.Click += (_, _) => SetMuted(!Settings.Muted);
        menu.Items.Add(_muteMenuItem);

        _glowMenuItem = new WinForms.ToolStripMenuItem("Visual feedback") { Checked = Settings.Glow.Enabled };
        _glowMenuItem.Click += (_, _) => SetGlowEnabled(!Settings.Glow.Enabled);
        menu.Items.Add(_glowMenuItem);

        var appItem = new WinForms.ToolStripMenuItem("Exclude active app") { Enabled = false };
        appItem.Click += (_, _) =>
        {
            if (LastTypedApp is { } app) ToggleApp(app);
        };
        menu.Items.Add(appItem);
        menu.Opening += (_, _) =>
        {
            if (LastTypedApp is { } app)
            {
                appItem.Text = DescribeToggle(app);
                appItem.Enabled = true;
            }
            else
            {
                appItem.Text = "Exclude active app";
                appItem.Enabled = false;
            }
        };

        var startupItem = new WinForms.ToolStripMenuItem("Start with Windows")
        {
            Checked = StartupManager.IsEnabled(),
        };
        startupItem.Click += (_, _) =>
        {
            StartupManager.SetEnabled(!startupItem.Checked);
            startupItem.Checked = StartupManager.IsEnabled();
        };
        menu.Items.Add(startupItem);

        menu.Items.Add(new WinForms.ToolStripSeparator());

        var exitItem = new WinForms.ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(exitItem);

        _tray = new WinForms.NotifyIcon
        {
            Icon = Settings.Muted ? _mutedIcon : _activeIcon,
            Text = Settings.Muted ? "KeyTones (muted)" : "KeyTones",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _tray.MouseDoubleClick += (_, _) => ShowSettingsWindow();
    }

    private static Icon CreateIcon(bool muted)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var fill = muted ? Color.FromArgb(120, 120, 120) : Color.FromArgb(0, 122, 204);
        using var brush = new SolidBrush(fill);
        g.FillEllipse(brush, 1, 1, 30, 30);
        using var font = new Font("Segoe UI", 16, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };
        g.DrawString("K", font, Brushes.White, new RectangleF(0, 0, 32, 32), format);
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void ShowSettingsWindow()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new MainWindow();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        _settingsWindow.Show();
        _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    public void ExitApplication()
    {
        SettingsStore.Save(Settings);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        CloseGlows();
        if (_tray != null) _tray.Visible = false;
        _tray?.Dispose();
        _hook?.Dispose();
        _audio?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
