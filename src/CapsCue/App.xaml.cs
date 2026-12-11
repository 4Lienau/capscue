using System.Drawing;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace CapsCue;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private KeyboardHook? _hook;
    private HotkeyManager? _hotkeys;
    private AudioEngine? _audio;
    private WinForms.NotifyIcon? _tray;
    private TrayMenu? _trayMenu;
    private Icon? _activeIcon;
    private Icon? _mutedIcon;
    private MainWindow? _settingsWindow;
    private readonly List<GlowOverlay> _glows = new();
    private readonly ForegroundAppTracker _appTracker = new();

    private readonly Dictionary<KeyGroup, float[]> _sounds = new();

    public static new App Current => (App)System.Windows.Application.Current;

    public AppSettings Settings { get; private set; } = new();

    private const int MuteHotkeyId = 1;
    private const int GlowHotkeyId = 2;

    /// <summary>True only when a mute shortcut is set and Windows accepted it.</summary>
    public bool MuteHotkeyActive { get; private set; }

    /// <summary>True only when a visual feedback shortcut is set and Windows accepted it.</summary>
    public bool GlowHotkeyActive { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "CapsCue_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "CapsCue is already running — look for its icon in the system tray.",
                "CapsCue", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        Settings = SettingsStore.Load();
        ThemeManager.Apply(Settings.Theme ?? ThemeManager.FromWindows());

        _audio = new AudioEngine(Settings.MasterVolume);
        OnAudioDeviceChanged();
        _audio.DeviceChanged += () => Dispatcher.BeginInvoke(OnAudioDeviceChanged);
        RebuildAllSounds();

        _hook = new KeyboardHook
        {
            TripleTapEnabled = Settings.TripleTapMute,
            TripleTapKey = Settings.TripleTapKey,
            CapsLockBehavior = Settings.CapsLockMode,
        };
        _hook.KeyPressed += OnKeyPressed;
        _hook.TripleTapDetected += () => SetMuted(!Settings.Muted);
        _hook.Install();
        if (Settings.CapsLockMode != CapsLockMode.Normal)
            KeyboardHook.ClearCapsLockState();

        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += id =>
        {
            if (id == MuteHotkeyId) SetMuted(!Settings.Muted);
            else if (id == GlowHotkeyId) SetGlowEnabled(!Settings.Glow.Enabled);
        };
        ApplyHotkeys();

        ApplyGlowSettings();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        CreateTrayIcon();
    }

    private void OnKeyPressed(KeyGroup group)
    {
        // Per-app rules silence both sound and glow, but never apply to this app's own window.
        var app = _appTracker.Current();
        if (!_appTracker.IsSelf && !Settings.Apps.IsActiveFor(app?.Exe)) return;

        // Sound and glow are independent: the glow ignores mute and the sound toggle.
        if (!Settings.Muted && Settings.ActivePreset.Voices.TryGetValue(group, out var voice) && voice.Volume > 0 &&
            _sounds.TryGetValue(group, out var buffer))
            _audio?.Play(buffer);

        if (Settings.Glow.Enabled && Settings.ActiveGlowPreset.Shapes[group].Enabled)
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
            glow.Configure(Settings.Glow, Settings.ActiveGlowPreset.Shapes);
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
        Settings.StoreToActiveDevice();
        ApplyGlowSettings();
        SettingsStore.Save(Settings);

        _settingsWindow?.RefreshGlowState();
    }

    public SampleLibrary Samples { get; } = new(SampleLibrary.DefaultFolder);

    public string? ImportSound(string path, out string? error) => Samples.Import(path, out error);

    public void SelectPreset(string id)
    {
        if (Settings.Presets.All(p => p.Id != id)) return;
        Settings.ActivePresetId = id;
        PresetsChanged();
    }

    public void SelectAdjacentPreset(int delta)
    {
        Settings.SelectAdjacentPreset(delta);
        PresetsChanged();
    }

    public void DuplicateActivePreset()
    {
        Settings.DuplicateActivePreset();
        PresetsChanged();
    }

    public bool RenameActivePreset(string name)
    {
        if (!Settings.RenameActivePreset(name)) return false;
        PresetsChanged();
        return true;
    }

    public void DeleteActivePreset()
    {
        if (Settings.DeleteActivePreset()) PresetsChanged();
    }

    public void RecallActivePresetDefaults()
    {
        if (Settings.RecallActivePresetDefaults()) PresetsChanged();
    }

    // Every preset operation changes which voices are live, so re-render, save and let the window follow.
    private void PresetsChanged()
    {
        RebuildAllSounds();
        SettingsStore.Save(Settings);
        _settingsWindow?.RefreshPresets();
    }

    public void SelectGlowPreset(string id)
    {
        if (Settings.GlowPresets.All(p => p.Id != id)) return;
        Settings.ActiveGlowPresetId = id;
        GlowPresetsChanged();
    }

    public void SelectAdjacentGlowPreset(int delta)
    {
        Settings.SelectAdjacentGlowPreset(delta);
        GlowPresetsChanged();
    }

    public void DuplicateActiveGlowPreset()
    {
        Settings.DuplicateActiveGlowPreset();
        GlowPresetsChanged();
    }

    public bool RenameActiveGlowPreset(string name)
    {
        if (!Settings.RenameActiveGlowPreset(name)) return false;
        GlowPresetsChanged();
        return true;
    }

    public void DeleteActiveGlowPreset()
    {
        if (Settings.DeleteActiveGlowPreset()) GlowPresetsChanged();
    }

    public void RecallActiveGlowPresetDefaults()
    {
        if (Settings.RecallActiveGlowPresetDefaults()) GlowPresetsChanged();
    }

    // Every glow preset operation changes which shapes are live, so re-apply them, save and let the window follow.
    private void GlowPresetsChanged()
    {
        ApplyGlowSettings();
        SettingsStore.Save(Settings);
        _settingsWindow?.RefreshGlowPresets();
    }

    /// <summary>Pulse a group's color regardless of its own glow flag, so color edits are visible.</summary>
    public void PreviewGlow(KeyGroup group)
    {
        if (!Settings.Glow.Enabled) return;
        PulseAll(group);
    }

    public void RebuildSound(KeyGroup group)
    {
        if (!Settings.ActivePreset.Voices.TryGetValue(group, out var voice)) return;

        float[]? sample = voice.Sound.StartsWith(VoiceSettings.ImportPrefix, StringComparison.Ordinal)
            ? Samples.Load(voice.Sound)
            : null;
        _sounds[group] = sample != null
            ? ToneSynth.RenderSample(sample, voice.Semitones, voice.LengthMs, voice.Damping, voice.Volume)
            // An imported file that has gone missing falls back to the plain tone.
            : ToneSynth.Render(voice.Sound.StartsWith(VoiceSettings.ImportPrefix, StringComparison.Ordinal) ? "tone" : voice.Sound,
                voice.Semitones, voice.LengthMs, voice.Damping, voice.Volume);
    }

    public void RebuildAllSounds()
    {
        foreach (var group in Settings.ActivePreset.Voices.Keys)
            RebuildSound(group);
    }

    public void PlayPreview(KeyGroup group)
    {
        if (_sounds.TryGetValue(group, out var buffer))
            _audio?.Play(buffer);

        // Mirror what typing would do for this group.
        if (Settings.ActiveGlowPreset.Shapes[group].Enabled)
            PreviewGlow(group);
    }

    public void SetMasterVolume(double volume)
    {
        Settings.MasterVolume = volume;
        Settings.StoreToActiveDevice();
        if (_audio != null) _audio.MasterVolume = (float)volume;
    }

    /// <summary>
    /// The output device changed (or was lost): swap in that device's profile and apply
    /// the live values everywhere. Runs on the UI thread.
    /// </summary>
    private void OnAudioDeviceChanged()
    {
        Settings.ActivateDevice(_audio?.DeviceId, _audio?.DeviceName);

        if (_audio != null) _audio.MasterVolume = (float)Settings.MasterVolume;
        UpdateTrayMuteState(Settings.Muted);
        ApplyGlowSettings();
        _settingsWindow?.RefreshDeviceState();
        SettingsStore.Save(Settings);
    }

    public void ForgetDevice(string id)
    {
        Settings.ForgetDevice(id);
        SettingsStore.Save(Settings);
        _settingsWindow?.RefreshDeviceState();
    }

    private void UpdateTrayMuteState(bool muted)
    {
        if (_tray != null && _activeIcon != null && _mutedIcon != null)
        {
            _tray.Icon = muted ? _mutedIcon : _activeIcon;
            _tray.Text = muted ? "CapsCue (muted)" : "CapsCue";
        }
    }

    public void SetTripleTapMute(bool enabled)
    {
        Settings.TripleTapMute = enabled;
        if (_hook != null) _hook.TripleTapEnabled = enabled;
    }

    public void SetTripleTapKey(TripleTapModifier key)
    {
        Settings.TripleTapKey = key;
        if (_hook != null) _hook.TripleTapKey = key;
        SettingsStore.Save(Settings);
    }

    public void SetTheme(AppTheme theme)
    {
        Settings.Theme = theme;
        ThemeManager.Apply(theme);
        SettingsStore.Save(Settings);
    }

    private void ApplyHotkeys()
    {
        MuteHotkeyActive = ApplyHotkey(MuteHotkeyId, Settings.MuteHotkey);
        GlowHotkeyActive = ApplyHotkey(GlowHotkeyId, Settings.GlowHotkey);

        var registered = new List<HotkeySetting>();
        if (MuteHotkeyActive && Settings.MuteHotkey != null) registered.Add(Settings.MuteHotkey);
        if (GlowHotkeyActive && Settings.GlowHotkey != null) registered.Add(Settings.GlowHotkey);
        _hook?.SetSuppressedHotkeys(registered);
    }

    private bool ApplyHotkey(int id, HotkeySetting? hotkey)
    {
        if (_hotkeys == null) return false;
        if (hotkey == null)
        {
            _hotkeys.Unregister(id);
            return false;
        }
        return _hotkeys.Register(id, hotkey);
    }

    public bool SetMuteHotkey(HotkeySetting? hotkey) => ChangeHotkey(hotkey, Settings.GlowHotkey, MuteHotkeyId);

    public bool SetGlowHotkey(HotkeySetting? hotkey) => ChangeHotkey(hotkey, Settings.MuteHotkey, GlowHotkeyId);

    private bool ChangeHotkey(HotkeySetting? hotkey, HotkeySetting? other, int id)
    {
        bool isMute = id == MuteHotkeyId;
        var previous = isMute ? Settings.MuteHotkey : Settings.GlowHotkey;

        if (hotkey != null)
        {
            if (!hotkey.IsValid || hotkey.SameAs(other)) return false;

            // Re-registering the unchanged combination must not fail against itself.
            if (_hotkeys == null || !_hotkeys.Register(id, hotkey))
            {
                if (previous != null) _hotkeys?.Register(id, previous);
                return false;
            }
        }

        if (isMute) Settings.MuteHotkey = hotkey;
        else Settings.GlowHotkey = hotkey;
        ApplyHotkeys();
        SettingsStore.Save(Settings);
        return true;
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
        Settings.StoreToActiveDevice();
        SettingsStore.Save(Settings);

        _audio?.Play(ToneSynth.RenderBlip(rising: !muted));

        // Mute can be toggled from the hook (UI thread) or tray; keep all
        // UI updates on the dispatcher to be safe.
        Dispatcher.Invoke(() =>
        {
            UpdateTrayMuteState(muted);
            _settingsWindow?.RefreshMuteState();
        });
    }

    private void CreateTrayIcon()
    {
        int iconSize = WinForms.SystemInformation.SmallIconSize.Width;
        _activeIcon = TrayIconRenderer.CreateIcon(iconSize, muted: false);
        _mutedIcon = TrayIconRenderer.CreateIcon(iconSize, muted: true);

        _trayMenu = new TrayMenu();
        _trayMenu.SettingsRequested += ShowSettingsWindow;
        _trayMenu.MuteToggled += () => SetMuted(!Settings.Muted);
        _trayMenu.GlowToggled += () => SetGlowEnabled(!Settings.Glow.Enabled);
        _trayMenu.AppToggled += () =>
        {
            if (LastTypedApp is { } app) ToggleApp(app);
        };
        _trayMenu.StartupToggled += () => StartupManager.SetEnabled(!StartupManager.IsEnabled());
        _trayMenu.ExitRequested += ExitApplication;

        _tray = new WinForms.NotifyIcon
        {
            Icon = Settings.Muted ? _mutedIcon : _activeIcon,
            Text = Settings.Muted ? "CapsCue (muted)" : "CapsCue",
            Visible = true,
        };
        _tray.MouseDoubleClick += (_, _) => ShowSettingsWindow();
        _tray.MouseUp += (_, e) =>
        {
            if (e.Button != WinForms.MouseButtons.Right) return;
            var last = LastTypedApp;
            _trayMenu.Update(
                Settings.Muted,
                Settings.Glow.Enabled,
                last != null ? DescribeToggle(last) : "Exclude active app",
                last != null,
                StartupManager.IsEnabled());
            _trayMenu.ShowAtCursor();
        };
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
        _trayMenu?.Close();
        _activeIcon?.Dispose();
        _mutedIcon?.Dispose();
        _hotkeys?.Dispose();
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
