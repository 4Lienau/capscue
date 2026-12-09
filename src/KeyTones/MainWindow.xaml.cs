using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace KeyTonesWin;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _saveTimer;
    private bool _initializing = true;
    private GroupViewModel[] _groups = Array.Empty<GroupViewModel>();
    private readonly DispatcherTimer _playAllTimer;
    private int _playAllIndex;

    private sealed record DisplayItem(string Label, string Value);

    private sealed class WindowOwner : WinForms.IWin32Window
    {
        public WindowOwner(IntPtr handle) => Handle = handle;
        public IntPtr Handle { get; }
    }

    public MainWindow()
    {
        InitializeComponent();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SettingsStore.Save(App.Current.Settings);
        };

        _playAllTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _playAllTimer.Tick += (_, _) =>
        {
            _playAllIndex++;
            if (_playAllIndex >= _groups.Length)
            {
                _playAllTimer.Stop();
                return;
            }
            App.Current.PlayPreview(_groups[_playAllIndex].Group);
        };

        var settings = App.Current.Settings;
        MuteBox.IsChecked = settings.Muted;
        TripleTapBox.IsChecked = settings.TripleTapMute;
        CapsModeCombo.SelectedIndex = (int)settings.CapsLockMode;
        StartupBox.IsChecked = StartupManager.IsEnabled();
        MasterVolumeKnob.Value = settings.MasterVolume;

        LoadGlowControls();

        _groups = new[]
        {
            CreateVm(KeyGroup.Uppercase, "UPPERCASE", "Uppercase letters (Shift / Caps Lock)"),
            CreateVm(KeyGroup.Lowercase, "LOWERCASE", "Lowercase letters"),
            CreateVm(KeyGroup.Space, "SPACE BAR", "Space bar"),
            CreateVm(KeyGroup.Modifier, "MODIFIER", "Modifier keys (Shift, Ctrl, Alt, Win, Caps)"),
            CreateVm(KeyGroup.Other, "OTHER KEYS", "Other keys (numbers, punctuation, Enter…)"),
        };
        GroupsList.ItemsSource = _groups;
        GlowList.ItemsSource = _groups;
        RefreshApps();
        Activated += (_, _) => UpdateExcludeButton();

        _initializing = false;
    }

    private GroupViewModel CreateVm(KeyGroup group, string name, string description) =>
        new(group, name, description, App.Current.Settings.Groups[group], ScheduleSave);

    private void LoadGlowControls()
    {
        bool wasInitializing = _initializing;
        _initializing = true;
        var glow = App.Current.Settings.Glow;
        GlowBox.IsChecked = glow.Enabled;
        GlowEdgeCombo.SelectedIndex = (int)glow.Edge;
        PopulateDisplays(glow.Display);
        _initializing = wasInitializing;
    }

    // Sound tab sets the natural height; keep that height on every tab.
    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        double natural = ActualHeight;
        SizeToContent = SizeToContent.Manual;
        MaxHeight = SystemParameters.WorkArea.Height;
        Height = Math.Min(natural, MaxHeight);
    }

    private void OnGlowSliderEditCompleted(object? sender, EventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GroupViewModel vm)
            App.Current.PreviewGlow(vm.Group);
    }

    private sealed record AppItem(string Exe, string? Path, System.Windows.Media.ImageSource? Icon);

    private static System.Windows.Media.ImageSource? LoadIcon(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return null;
            var source = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Re-read the app rules into the Apps tab. Never saves anything.</summary>
    public void RefreshApps()
    {
        bool wasInitializing = _initializing;
        _initializing = true;

        var rules = App.Current.Settings.Apps;
        bool allowedOnly = rules.Mode == AppFilterMode.AllowedOnly;
        AppModeCombo.SelectedIndex = (int)rules.Mode;
        AppListTitle.Text = allowedOnly ? "Allowed Applications" : "Excluded Applications";
        AppListHint.Text = allowedOnly
            ? "KeyTones is active only in the apps below:"
            : "KeyTones is active in every app except the ones below:";

        var items = rules.ActiveList.Select(a => new AppItem(a.Exe, a.Path, LoadIcon(a.Path))).ToList();
        AppList.ItemsSource = items;
        AppListEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveAppButton.IsEnabled = AppList.SelectedItem != null;
        UpdateExcludeButton();

        _initializing = wasInitializing;
    }

    private void UpdateExcludeButton()
    {
        var app = App.Current.LastTypedApp;
        if (app == null)
        {
            ExcludeAppButton.Visibility = Visibility.Collapsed;
            return;
        }
        ExcludeAppButton.Content = App.Current.DescribeToggle(app);
        ExcludeAppButton.Visibility = Visibility.Visible;
    }

    private void OnExcludeAppClicked(object sender, RoutedEventArgs e)
    {
        if (App.Current.LastTypedApp is { } app)
            App.Current.ToggleApp(app);
    }

    private void OnAppModeChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || AppModeCombo.SelectedIndex < 0) return;
        App.Current.SetAppFilterMode((AppFilterMode)AppModeCombo.SelectedIndex);
    }

    private void OnAppSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        RemoveAppButton.IsEnabled = AppList.SelectedItem != null;
    }

    private void OnRemoveAppClicked(object sender, RoutedEventArgs e)
    {
        if (AppList.SelectedItem is AppItem item)
            App.Current.RemoveApp(item.Exe);
    }

    private void OnAddAppClicked(object sender, RoutedEventArgs e)
    {
        var rules = App.Current.Settings.Apps;
        var running = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            try
            {
                if (process.Id == Environment.ProcessId || process.MainWindowHandle == IntPtr.Zero) continue;
                var path = ForegroundAppTracker.TryGetProcessPath(process.Id);
                if (path == null) continue;
                var exe = System.IO.Path.GetFileName(path);
                if (rules.IsListed(exe)) continue;
                running.TryAdd(exe, path);
            }
            catch
            {
                // One inaccessible process must not break the menu.
            }
            finally
            {
                process.Dispose();
            }
        }

        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = AddAppButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };
        foreach (var (exe, path) in running)
        {
            var item = new System.Windows.Controls.MenuItem { Header = exe };
            var icon = LoadIcon(path);
            if (icon != null)
                item.Icon = new System.Windows.Controls.Image { Source = icon, Width = 16, Height = 16 };
            item.Click += (_, _) => App.Current.AddApp(new AppEntry { Exe = exe, Path = path });
            menu.Items.Add(item);
        }
        if (running.Count > 0) menu.Items.Add(new System.Windows.Controls.Separator());

        var browse = new System.Windows.Controls.MenuItem { Header = "Browse..." };
        browse.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Programs (*.exe)|*.exe" };
            if (dialog.ShowDialog(this) == true)
                App.Current.AddApp(new AppEntry { Exe = System.IO.Path.GetFileName(dialog.FileName), Path = dialog.FileName });
        };
        menu.Items.Add(browse);
        menu.IsOpen = true;
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        // Checked fires during InitializeComponent, before the panels exist.
        if (SoundPanel == null || VisionPanel == null || AppsPanel == null || SettingsPanel == null) return;
        SoundPanel.Visibility = SoundTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VisionPanel.Visibility = VisionTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AppsPanel.Visibility = AppsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = SettingsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnKnobEditCompleted(object? sender, EventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GroupViewModel vm)
            App.Current.PlayPreview(vm.Group);
    }

    private void OnPlayAllClicked(object sender, RoutedEventArgs e)
    {
        _playAllTimer.Stop();
        _playAllIndex = 0;
        if (_groups.Length == 0) return;
        App.Current.PlayPreview(_groups[0].Group);
        _playAllTimer.Start();
    }

    private void OnRecallSoundClicked(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show("Reset every sound knob to its default?", "KeyTones",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Current.RecallSoundDefaults();
        foreach (var vm in _groups) vm.Refresh();
    }

    private void OnRecallGlowClicked(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show("Reset the glow settings and colors to their defaults?", "KeyTones",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Current.RecallGlowDefaults();
        LoadGlowControls();
        foreach (var vm in _groups) vm.Refresh();
    }

    private void OnGlowRowClicked(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GroupViewModel vm)
            App.Current.PreviewGlow(vm.Group);
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Called by App when mute is toggled via tray or triple-tap.</summary>
    public void RefreshMuteState()
    {
        _initializing = true;
        MuteBox.IsChecked = App.Current.Settings.Muted;
        _initializing = false;
    }

    /// <summary>Called by App when the glow is toggled via the tray.</summary>
    public void RefreshGlowState()
    {
        _initializing = true;
        GlowBox.IsChecked = App.Current.Settings.Glow.Enabled;
        _initializing = false;
    }

    private void PopulateDisplays(string saved)
    {
        var items = new List<DisplayItem>
        {
            new("Primary display", GlowSettings.PrimaryDisplay),
            new("All displays", GlowSettings.AllDisplays),
            new("Display with the active window", GlowSettings.ActiveDisplay),
        };
        var screens = WinForms.Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
        {
            var b = screens[i].Bounds;
            items.Add(new($"Display {i + 1} ({b.Width} x {b.Height})", screens[i].DeviceName));
        }
        // Keep a saved-but-unplugged display selectable so opening this window
        // does not silently overwrite the setting.
        if (items.All(x => x.Value != saved))
            items.Add(new($"{saved} (not connected)", saved));

        GlowDisplayCombo.DisplayMemberPath = nameof(DisplayItem.Label);
        GlowDisplayCombo.SelectedValuePath = nameof(DisplayItem.Value);
        GlowDisplayCombo.ItemsSource = items;
        GlowDisplayCombo.SelectedValue = saved;
    }

    private void OnGlowEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        App.Current.SetGlowEnabled(GlowBox.IsChecked == true);
    }

    private void OnGlowEdgeChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || GlowEdgeCombo.SelectedIndex < 0) return;
        App.Current.Settings.Glow.Edge = (GlowEdge)GlowEdgeCombo.SelectedIndex;
        GlowSettingsChanged();
    }

    private void OnGlowDisplayChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || GlowDisplayCombo.SelectedValue is not string value) return;
        App.Current.Settings.Glow.Display = value;
        GlowSettingsChanged();
    }

    private void GlowSettingsChanged()
    {
        ScheduleSave();
        App.Current.ApplyGlowSettings();
        App.Current.PreviewGlow(KeyGroup.Lowercase);
    }

    private void OnGlowColorClicked(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not GroupViewModel vm) return;

        var current = GlowOverlay.TryParseColor(vm.GlowColor, out var c)
            ? System.Drawing.Color.FromArgb(c.R, c.G, c.B)
            : System.Drawing.Color.Gray;
        using var dialog = new WinForms.ColorDialog { FullOpen = true, Color = current };
        if (dialog.ShowDialog(new WindowOwner(new WindowInteropHelper(this).Handle)) == WinForms.DialogResult.OK)
        {
            var picked = dialog.Color;
            vm.GlowColor = GlowOverlay.ToHex(System.Windows.Media.Color.FromRgb(picked.R, picked.G, picked.B));
        }
    }

    private void OnMuteChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        App.Current.SetMuted(MuteBox.IsChecked == true);
    }

    private void OnTripleTapChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        App.Current.SetTripleTapMute(TripleTapBox.IsChecked == true);
        ScheduleSave();
    }

    private void OnCapsModeChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || CapsModeCombo.SelectedIndex < 0) return;
        App.Current.SetCapsLockMode((CapsLockMode)CapsModeCombo.SelectedIndex);
        ScheduleSave();
    }

    private void OnStartupChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        StartupManager.SetEnabled(StartupBox.IsChecked == true);
    }

    private void OnMasterVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing) return;
        App.Current.SetMasterVolume(MasterVolumeKnob.Value);
        ScheduleSave();
    }

    private void OnTestClicked(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GroupViewModel vm)
            App.Current.PlayPreview(vm.Group);
    }
}
