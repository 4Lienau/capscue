using System.Windows;
using System.Windows.Threading;

namespace KeyTonesWin;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _saveTimer;
    private bool _initializing = true;

    public MainWindow()
    {
        InitializeComponent();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SettingsStore.Save(App.Current.Settings);
        };

        var settings = App.Current.Settings;
        MuteBox.IsChecked = settings.Muted;
        TripleTapBox.IsChecked = settings.TripleTapMute;
        CapsModeCombo.SelectedIndex = (int)settings.CapsLockMode;
        StartupBox.IsChecked = StartupManager.IsEnabled();
        MasterVolumeSlider.Value = settings.MasterVolume;

        GroupsList.ItemsSource = new[]
        {
            CreateVm(KeyGroup.Lowercase, "Lowercase letters"),
            CreateVm(KeyGroup.Uppercase, "Uppercase letters (Shift / Caps Lock)"),
            CreateVm(KeyGroup.Space, "Space bar"),
            CreateVm(KeyGroup.Modifier, "Modifier keys (Shift, Ctrl, Alt, Win, Caps)"),
            CreateVm(KeyGroup.Other, "Other keys (numbers, punctuation, Enter…)"),
        };

        _initializing = false;
    }

    private GroupViewModel CreateVm(KeyGroup group, string name) =>
        new(group, name, App.Current.Settings.Groups[group], ScheduleSave);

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
        App.Current.SetMasterVolume(MasterVolumeSlider.Value);
        ScheduleSave();
    }

    private void OnTestClicked(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GroupViewModel vm)
            App.Current.PlayPreview(vm.Group);
    }
}
