using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace KeyTonesWin;

/// <summary>
/// Binds one key group's knobs to the settings UI. Every change re-renders
/// that group's tone buffer immediately and schedules a debounced save.
/// </summary>
public sealed class GroupViewModel : INotifyPropertyChanged
{
    private readonly GroupSettings _settings;
    private readonly Action _onChanged;

    public GroupViewModel(KeyGroup group, string displayName, GroupSettings settings, Action onChanged)
    {
        Group = group;
        DisplayName = displayName;
        _settings = settings;
        _onChanged = onChanged;
    }

    public KeyGroup Group { get; }
    public string DisplayName { get; }

    public bool Enabled
    {
        get => _settings.Enabled;
        set { _settings.Enabled = value; Changed(); }
    }

    public double Pitch
    {
        get => _settings.Pitch;
        set { _settings.Pitch = value; Changed(); }
    }

    public double LengthMs
    {
        get => _settings.LengthMs;
        set { _settings.LengthMs = value; Changed(); }
    }

    public double Damping
    {
        get => _settings.Damping;
        set { _settings.Damping = value; Changed(); }
    }

    public double Volume
    {
        get => _settings.Volume;
        set { _settings.Volume = value; Changed(); }
    }

    private void Changed([CallerMemberName] string? property = null)
    {
        App.Current.RebuildSound(Group);
        _onChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
