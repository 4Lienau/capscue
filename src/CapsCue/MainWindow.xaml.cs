using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace CapsCue;

/// <summary>One entry in a row's sound picker.</summary>
public class SoundChoice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>One row of the known-devices list in the Settings tab.</summary>
public sealed class DeviceRow
{
    public DeviceRow(DeviceProfile profile, bool isActive)
    {
        Id = profile.Id;
        Name = string.IsNullOrWhiteSpace(profile.Name) ? "Unknown device" : profile.Name;
        IsActive = isActive;
        VolumeText = $"{(int)Math.Round(profile.Volume * 100)}%";
        GlowOpacity = profile.GlowEnabled ? 1.0 : 0.3;
    }

    public string Id { get; }
    public string Name { get; }
    public bool IsActive { get; }
    public string VolumeText { get; }
    public double GlowOpacity { get; }
    public Visibility ActiveVisibility => IsActive ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ForgetVisibility => IsActive ? Visibility.Collapsed : Visibility.Visible;
}

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _saveTimer;
    private bool _initializing = true;
    private GroupViewModel[] _groups = Array.Empty<GroupViewModel>();
    private readonly DispatcherTimer _playAllTimer;
    private int _playAllIndex;
    private readonly DispatcherTimer _playAllGlowTimer;
    private int _playAllGlowIndex;

    private sealed record DisplayItem(string Label, string Value);
    private sealed record PresetItem(string Id, string Name);

    /// <summary>Built-in sounds, imported files, and the import action; shared by every row's picker.</summary>
    public ObservableCollection<SoundChoice> SoundChoices { get; } = new();

    private sealed class WindowOwner : WinForms.IWin32Window
    {
        public WindowOwner(IntPtr handle) => Handle = handle;
        public IntPtr Handle { get; }
    }

    public MainWindow()
    {
        InitializeComponent();
        Icon = TrayIconRenderer.CreateImageSource(48, muted: false);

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

        _playAllGlowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _playAllGlowTimer.Tick += (_, _) =>
        {
            _playAllGlowIndex++;
            if (_playAllGlowIndex >= _groups.Length)
            {
                _playAllGlowTimer.Stop();
                return;
            }
            App.Current.PreviewGlow(_groups[_playAllGlowIndex].Group);
        };

        var settings = App.Current.Settings;
        MuteBox.IsChecked = settings.Muted;
        TripleTapBox.IsChecked = settings.TripleTapMute;
        TripleTapKeyCombo.SelectedIndex = (int)settings.TripleTapKey;
        CapsModeCombo.SelectedIndex = (int)settings.CapsLockMode;
        StartupBox.IsChecked = StartupManager.IsEnabled();
        MasterVolumeKnob.Value = settings.MasterVolume;
        (ThemeManager.Current == AppTheme.Dark ? ThemeDarkButton : ThemeLightButton).IsChecked = true;

        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Action onThemeChanged = () =>
        {
            ThemeManager.ApplyTitleBar(this);
            // Keep the sun/moon toggle in step when the theme changes from somewhere else,
            // without the Checked handler treating it as a new user choice.
            bool wasInitializing = _initializing;
            _initializing = true;
            (ThemeManager.Current == AppTheme.Dark ? ThemeDarkButton : ThemeLightButton).IsChecked = true;
            _initializing = wasInitializing;
        };
        ThemeManager.Changed += onThemeChanged;
        Closed += (_, _) => ThemeManager.Changed -= onThemeChanged;

        LoadGlowControls();

        _groups = new[]
        {
            CreateVm(KeyGroup.Uppercase, "UPPERCASE", "Uppercase letters (Shift / Caps Lock)"),
            CreateVm(KeyGroup.Lowercase, "LOWERCASE", "Lowercase letters"),
            CreateVm(KeyGroup.Space, "SPACE BAR", "Space bar"),
            CreateVm(KeyGroup.Modifier, "MODIFIER", "Modifier keys (Shift, Ctrl, Alt, Win, Caps)"),
            CreateVm(KeyGroup.Other, "OTHER KEYS", "Other keys (numbers, punctuation, Enter…)"),
        };
        foreach (var vm in _groups) vm.ImportRequested += OnImportRequested;
        GroupsList.ItemsSource = _groups;
        GlowList.ItemsSource = _groups;
        RefreshPresets();
        RefreshGlowPresets();
        RefreshApps();
        Activated += (_, _) => UpdateExcludeButton();

        RefreshDeviceState();
        MuteHotkeyBox.HotkeyEntered += OnHotkeyEntered;
        GlowHotkeyBox.HotkeyEntered += OnHotkeyEntered;
        RefreshHotkeys();
        _initializing = false;
    }

    /// <summary>Re-read both shortcuts from the settings into the boxes, without saving.</summary>
    public void RefreshHotkeys()
    {
        var app = App.Current;
        var settings = app.Settings;
        MuteHotkeyBox.Hotkey = settings.MuteHotkey;
        GlowHotkeyBox.Hotkey = settings.GlowHotkey;
        bool wasInitializing = _initializing;
        _initializing = true; // setting the combo must not save
        TripleTapKeyCombo.SelectedIndex = (int)settings.TripleTapKey;
        _initializing = wasInitializing;

        string status = "";
        if (settings.MuteHotkey != null && !app.MuteHotkeyActive)
            status = $"{settings.MuteHotkey} could not be registered because another program is using it.";
        else if (settings.GlowHotkey != null && !app.GlowHotkeyActive)
            status = $"{settings.GlowHotkey} could not be registered because another program is using it.";
        SetHotkeyStatus(status);
    }

    private void SetHotkeyStatus(string text)
    {
        HotkeyStatus.Text = text;
        HotkeyStatus.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnHotkeyEntered(HotkeyBox box, HotkeySetting? hotkey)
    {
        var app = App.Current;
        bool ok = ReferenceEquals(box, MuteHotkeyBox) ? app.SetMuteHotkey(hotkey) : app.SetGlowHotkey(hotkey);
        if (ok)
        {
            box.Hotkey = hotkey;
            SetHotkeyStatus("");
        }
        else
        {
            SetHotkeyStatus($"{hotkey} is already in use, or is the same as the other shortcut.");
        }
    }

    private void OnTripleTapKeyChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || TripleTapKeyCombo.SelectedIndex < 0) return;
        App.Current.SetTripleTapKey((TripleTapModifier)TripleTapKeyCombo.SelectedIndex);
    }

    private GroupViewModel CreateVm(KeyGroup group, string name, string description)
    {
        var preset = App.Current.Settings.ActivePreset;
        var glow = App.Current.Settings.ActiveGlowPreset;
        return new(group, name, description,
            preset.Voices[group], FactoryVoice(preset, group),
            glow.Shapes[group], FactoryGlow(glow, group), ScheduleSave);
    }

    // User presets have no original to return to, so they get no factory shape.
    private static GlowShape? FactoryGlow(GlowPreset preset, KeyGroup group) =>
        preset.IsFactory
            ? GlowPresets.Factory().FirstOrDefault(p => p.Id == preset.Id)?.Shapes.GetValueOrDefault(group)
            : null;

    /// <summary>Re-reads the glow presets into the preset bar and every row. Never saves or applies anything.</summary>
    public void RefreshGlowPresets()
    {
        bool wasInitializing = _initializing;
        _initializing = true;

        var settings = App.Current.Settings;
        var active = settings.ActiveGlowPreset;

        var items = settings.GlowPresets.Select(p => new PresetItem(p.Id, p.Name)).ToList();
        if (GlowPresetCombo.ItemsSource is not List<PresetItem> current || !current.SequenceEqual(items))
            GlowPresetCombo.ItemsSource = items;
        GlowPresetCombo.SelectedValue = active.Id;

        foreach (var vm in _groups)
            vm.SetGlow(active.Shapes[vm.Group], FactoryGlow(active, vm.Group));

        RemoveGlowPresetButton.IsEnabled = !active.IsFactory;
        RenameGlowPresetButton.IsEnabled = !active.IsFactory;
        RecallGlowButton.IsEnabled = active.IsFactory;

        _initializing = wasInitializing;
    }

    // User presets have no original to return to, so they get no factory voice.
    private static VoiceSettings? FactoryVoice(SoundPreset preset, KeyGroup group) =>
        preset.IsFactory
            ? SoundPresets.Factory().FirstOrDefault(p => p.Id == preset.Id)?.Voices.GetValueOrDefault(group)
            : null;

    /// <summary>Re-reads the presets into the preset bar and every row. Never saves anything.</summary>
    public void RefreshPresets()
    {
        bool wasInitializing = _initializing;
        _initializing = true;

        var settings = App.Current.Settings;
        var active = settings.ActivePreset;

        var items = settings.Presets.Select(p => new PresetItem(p.Id, p.Name)).ToList();
        if (PresetCombo.ItemsSource is not List<PresetItem> current || !current.SequenceEqual(items))
            PresetCombo.ItemsSource = items;
        PresetCombo.SelectedValue = active.Id;

        // Choices first: a row can only select a sound that is already in the list.
        RefreshSoundChoices();
        foreach (var vm in _groups)
            vm.SetVoice(active.Voices[vm.Group], FactoryVoice(active, vm.Group));

        RemovePresetButton.IsEnabled = !active.IsFactory;
        RenamePresetButton.IsEnabled = !active.IsFactory;
        RecallSoundButton.IsEnabled = active.IsFactory;

        _initializing = wasInitializing;
    }

    /// <summary>Rebuilds the sound picker list: built-ins, imported files, missing files, then the import action.</summary>
    public void RefreshSoundChoices()
    {
        var choices = new List<SoundChoice>();
        foreach (var (id, name) in ToneSynth.BuiltInVoices)
            choices.Add(new SoundChoice { Id = id, Name = name });

        foreach (var id in App.Current.Samples.List())
            choices.Add(new SoundChoice { Id = id, Name = SampleLibrary.DisplayName(id) });

        // A preset can name a file that is no longer in the folder; keep it visible rather than blank.
        foreach (var voice in App.Current.Settings.ActivePreset.Voices.Values)
        {
            if (voice.Sound.StartsWith(VoiceSettings.ImportPrefix, StringComparison.Ordinal) &&
                choices.All(c => c.Id != voice.Sound))
                choices.Add(new SoundChoice { Id = voice.Sound, Name = $"{SampleLibrary.DisplayName(voice.Sound)} (missing)" });
        }
        choices.Add(new SoundChoice { Id = GroupViewModel.ImportAction, Name = "Import sound file..." });

        // Reconcile in place instead of clearing. A picker whose selected item is
        // removed and added back goes blank, because WPF does not re-apply a bound
        // SelectedValue that has not changed.
        bool wasInitializing = _initializing;
        _initializing = true;
        for (int i = SoundChoices.Count - 1; i >= 0; i--)
        {
            var existing = SoundChoices[i];
            if (!choices.Any(c => c.Id == existing.Id && c.Name == existing.Name))
                SoundChoices.RemoveAt(i);
        }
        for (int i = 0; i < choices.Count; i++)
        {
            if (i < SoundChoices.Count && SoundChoices[i].Id == choices[i].Id) continue;
            SoundChoices.Insert(i, choices[i]);
        }
        while (SoundChoices.Count > choices.Count)
            SoundChoices.RemoveAt(SoundChoices.Count - 1);
        _initializing = wasInitializing;
    }

    private void OnPresetSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || PresetCombo.SelectedValue is not string id) return;
        App.Current.SelectPreset(id);
    }

    private void OnPrevPresetClicked(object sender, RoutedEventArgs e) => App.Current.SelectAdjacentPreset(-1);

    private void OnNextPresetClicked(object sender, RoutedEventArgs e) => App.Current.SelectAdjacentPreset(1);

    private void OnAddPresetClicked(object sender, RoutedEventArgs e) => App.Current.DuplicateActivePreset();

    private void OnRemovePresetClicked(object sender, RoutedEventArgs e)
    {
        var preset = App.Current.Settings.ActivePreset;
        if (preset.IsFactory) return;
        if (System.Windows.MessageBox.Show(this, $"Delete the preset \"{preset.Name}\"?", "CapsCue",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Current.DeleteActivePreset();
    }

    private void OnRenamePresetClicked(object sender, RoutedEventArgs e)
    {
        var preset = App.Current.Settings.ActivePreset;
        if (preset.IsFactory) return;
        var dialog = new RenameDialog(preset.Name) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (!App.Current.RenameActivePreset(dialog.Value))
            System.Windows.MessageBox.Show(this, "That name is empty, too long, or already in use.", "CapsCue",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnGlowPresetSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || GlowPresetCombo.SelectedValue is not string id) return;
        App.Current.SelectGlowPreset(id);
    }

    private void OnPrevGlowPresetClicked(object sender, RoutedEventArgs e) => App.Current.SelectAdjacentGlowPreset(-1);

    private void OnNextGlowPresetClicked(object sender, RoutedEventArgs e) => App.Current.SelectAdjacentGlowPreset(1);

    private void OnAddGlowPresetClicked(object sender, RoutedEventArgs e) => App.Current.DuplicateActiveGlowPreset();

    private void OnRemoveGlowPresetClicked(object sender, RoutedEventArgs e)
    {
        var preset = App.Current.Settings.ActiveGlowPreset;
        if (preset.IsFactory) return;
        if (System.Windows.MessageBox.Show(this, $"Delete the preset \"{preset.Name}\"?", "CapsCue",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Current.DeleteActiveGlowPreset();
    }

    private void OnRenameGlowPresetClicked(object sender, RoutedEventArgs e)
    {
        var preset = App.Current.Settings.ActiveGlowPreset;
        if (preset.IsFactory) return;
        var dialog = new RenameDialog(preset.Name) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (!App.Current.RenameActiveGlowPreset(dialog.Value))
            System.Windows.MessageBox.Show(this, "That name is empty, too long, or already in use.", "CapsCue",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnPlayAllGlowClicked(object sender, RoutedEventArgs e)
    {
        _playAllGlowTimer.Stop();
        _playAllGlowIndex = 0;
        if (_groups.Length == 0) return;
        App.Current.PreviewGlow(_groups[0].Group);
        _playAllGlowTimer.Start();
    }

    private void OnImportRequested(GroupViewModel vm)
    {
        // Let the picker finish its own selection change before a modal dialog opens.
        Dispatcher.BeginInvoke(() =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Audio files|*.wav;*.mp3;*.aiff;*.aif;*.flac;*.m4a;*.wma",
            };
            if (dialog.ShowDialog(this) == true)
                ImportInto(vm, dialog.FileName);
        });
    }

    private void OnSoundCellDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) return;
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] { Length: > 0 } files &&
            (sender as FrameworkElement)?.DataContext is GroupViewModel vm)
        {
            ImportInto(vm, files[0]);
            e.Handled = true;
        }
    }

    private void ImportInto(GroupViewModel vm, string path)
    {
        var id = App.Current.ImportSound(path, out var error);
        if (id == null)
        {
            System.Windows.MessageBox.Show(this, error ?? "This file could not be imported.", "CapsCue",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        RefreshSoundChoices();
        vm.Sound = id;
        App.Current.PlayPreview(vm.Group);
    }

    private void OnSoundPicked(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing || e.AddedItems.Count == 0) return;
        // Picking the import entry, or the picker snapping back from it, is not a sound change.
        if (e.AddedItems.OfType<SoundChoice>().Any(c => c.Id == GroupViewModel.ImportAction) ||
            e.RemovedItems.OfType<SoundChoice>().Any(c => c.Id == GroupViewModel.ImportAction)) return;
        if ((sender as FrameworkElement)?.DataContext is GroupViewModel vm)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                () => App.Current.PlayPreview(vm.Group));
    }

    private void OnThemeChecked(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        App.Current.SetTheme(ReferenceEquals(sender, ThemeDarkButton) ? AppTheme.Dark : AppTheme.Light);
    }

    /// <summary>A small modal prompt for a preset name.</summary>
    private sealed class RenameDialog : Window
    {
        private readonly System.Windows.Controls.TextBox _box;

        public RenameDialog(string current)
        {
            Title = "Rename preset";
            Width = 360;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "WindowBrush");
            SetResourceReference(ForegroundProperty, "InkBrush");
            SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
            FontSize = 13.5;

            _box = new System.Windows.Controls.TextBox
            {
                Text = current,
                BorderThickness = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            _box.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "InkBrush");
            _box.SetResourceReference(System.Windows.Controls.TextBox.CaretBrushProperty, "InkBrush");
            var field = new System.Windows.Controls.Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 10, 6),
                Child = _box,
            };
            field.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "PillBrush");

            var flat = (Style)System.Windows.Application.Current.FindResource("FlatButton");
            var ok = new System.Windows.Controls.Button
            {
                Content = "OK", Style = flat, IsDefault = true, MinWidth = 76, Margin = new Thickness(0, 0, 8, 0),
            };
            ok.Click += (_, _) => DialogResult = true;
            var cancel = new System.Windows.Controls.Button
            {
                Content = "Cancel", Style = flat, IsCancel = true, MinWidth = 76,
            };
            var buttons = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0),
                Children = { ok, cancel },
            };
            var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(18) };
            root.Children.Add(field);
            root.Children.Add(buttons);
            Content = root;

            Loaded += (_, _) =>
            {
                _box.Focus();
                _box.SelectAll();
            };
        }

        public string Value => _box.Text;
    }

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

        // CenterScreen was applied before the content gave the window its height, so
        // the window sat low and ran off the bottom. Center again with the real size,
        // inside the work area so the taskbar is never covered.
        var area = SystemParameters.WorkArea;
        Left = area.Left + Math.Max(0, (area.Width - ActualWidth) / 2);
        Top = area.Top + Math.Max(0, (area.Height - Height) / 2);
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
            ? "CapsCue is active only in the apps below:"
            : "CapsCue is active in every app except the ones below:";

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
        var preset = App.Current.Settings.ActivePreset;
        if (!preset.IsFactory) return;
        if (System.Windows.MessageBox.Show(this, $"Reset \"{preset.Name}\" to its original sounds?", "CapsCue",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Current.RecallActivePresetDefaults();
    }

    private void OnRecallGlowClicked(object sender, RoutedEventArgs e)
    {
        var preset = App.Current.Settings.ActiveGlowPreset;
        if (!preset.IsFactory) return;
        if (System.Windows.MessageBox.Show(this, $"Reset \"{preset.Name}\" to its original look?", "CapsCue",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Current.RecallActiveGlowPresetDefaults();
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

    /// <summary>
    /// Called by App when the active output device changes or a device is forgotten:
    /// shows the live values and the device list. Saves nothing.
    /// </summary>
    public void RefreshDeviceState()
    {
        bool wasInitializing = _initializing;
        _initializing = true;
        try
        {
            var settings = App.Current.Settings;
            MasterVolumeKnob.Value = settings.MasterVolume;
            MuteBox.IsChecked = settings.Muted;
            GlowBox.IsChecked = settings.Glow.Enabled;

            var active = settings.ActiveDevice;
            DeviceCaption.Text = active != null && !string.IsNullOrWhiteSpace(active.Name)
                ? active.Name
                : "No sound output device";
            GlowDeviceHint.Text = active != null && !string.IsNullOrWhiteSpace(active.Name)
                ? $"Show the glow while \"{active.Name}\" is the active sound output."
                : "Pulse a soft glow at the screen edge on every keystroke.";

            var rows = settings.Devices
                .OrderByDescending(d => d.Id == settings.ActiveDeviceId)
                .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(d => new DeviceRow(d, d.Id == settings.ActiveDeviceId))
                .ToList();
            DeviceList.ItemsSource = rows;
            DeviceListEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _initializing = wasInitializing;
        }
    }

    private void OnForgetDeviceClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DeviceRow row })
            App.Current.ForgetDevice(row.Id);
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
