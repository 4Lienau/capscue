using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace KeyTonesWin;

/// <summary>
/// Binds one key group's knobs to the settings UI. Every change re-renders
/// that group's tone buffer immediately and schedules a debounced save.
/// The glow options only refresh the group's glow color and never re-render the tone.
/// </summary>
public sealed class GroupViewModel : INotifyPropertyChanged
{
    private static readonly string[] AllProperties =
    {
        nameof(Pitch), nameof(LengthMs), nameof(Damping), nameof(Volume),
        nameof(PitchText), nameof(LengthText), nameof(DampText), nameof(VolumeText),
        nameof(GlowEnabled), nameof(GlowColor), nameof(GlowBrush),
        nameof(GlowFadeMs), nameof(GlowHeight), nameof(GlowWidth), nameof(GlowPosition),
        nameof(FadeText), nameof(HeightText), nameof(WidthText),
    };

    private readonly GroupSettings _settings;
    private readonly Action _onChanged;
    private readonly GroupSettings _defaults;

    public GroupViewModel(KeyGroup group, string displayName, string description, GroupSettings settings, Action onChanged)
    {
        Group = group;
        DisplayName = displayName;
        Description = description;
        _settings = settings;
        _onChanged = onChanged;
        _defaults = AppSettings.DefaultGroups()[group];
        (Icon, Title) = group switch
        {
            KeyGroup.Uppercase => ("A", "Uppercase"),
            KeyGroup.Lowercase => ("a", "Lowercase"),
            KeyGroup.Space => ("\u2581", "Space bar"),
            KeyGroup.Modifier => ("\u21E7", "Modifier"),
            _ => ("#", "Other keys"),
        };
    }

    /// <summary>Short badge text for the glow card.</summary>
    public string Icon { get; }
    public string Title { get; }

    public KeyGroup Group { get; }
    public string DisplayName { get; }
    public string Description { get; }

    public double DefaultPitch => _defaults.Pitch;
    public double DefaultLengthMs => _defaults.LengthMs;
    public double DefaultDamping => _defaults.Damping;
    public double DefaultVolume => _defaults.Volume;
    public double DefaultGlowFadeMs => _defaults.GlowFadeMs!.Value;
    public double DefaultGlowHeight => _defaults.GlowHeight!.Value;
    public double DefaultGlowWidth => _defaults.GlowWidth!.Value;
    public double DefaultGlowPosition => _defaults.GlowPosition!.Value;

    public double Pitch
    {
        get => _settings.Pitch;
        set { _settings.Pitch = value; Changed(nameof(PitchText)); }
    }

    public double LengthMs
    {
        get => _settings.LengthMs;
        set { _settings.LengthMs = value; Changed(nameof(LengthText)); }
    }

    public double Damping
    {
        get => _settings.Damping;
        set { _settings.Damping = value; Changed(nameof(DampText)); }
    }

    public double Volume
    {
        get => _settings.Volume;
        set { _settings.Volume = value; Changed(nameof(VolumeText)); }
    }

    public string PitchText => $"{Pitch:0} Hz";
    public string LengthText => $"{LengthMs:0}ms";
    public string DampText => Damping < 0.005 ? "OFF" : $"{Damping * 100:0}";
    public string VolumeText => Volume < 0.005 ? "OFF" : $"{Volume * 100:0}";

    public bool GlowEnabled
    {
        get => _settings.GlowEnabled ?? false;
        set { _settings.GlowEnabled = value; GlowChanged(); }
    }

    public string GlowColor
    {
        get => _settings.GlowColor ?? "";
        set
        {
            if (_settings.GlowColor == value) return;
            _settings.GlowColor = value;
            GlowChanged(colorChanged: true);
        }
    }

    public double GlowFadeMs
    {
        get => _settings.GlowFadeMs ?? DefaultGlowFadeMs;
        set { _settings.GlowFadeMs = value; GlowChanged(textProperty: nameof(FadeText)); }
    }

    public double GlowHeight
    {
        get => _settings.GlowHeight ?? DefaultGlowHeight;
        set { _settings.GlowHeight = value; GlowChanged(textProperty: nameof(HeightText)); }
    }

    public double GlowWidth
    {
        get => _settings.GlowWidth ?? DefaultGlowWidth;
        set { _settings.GlowWidth = value; GlowChanged(textProperty: nameof(WidthText)); }
    }

    public double GlowPosition
    {
        get => _settings.GlowPosition ?? DefaultGlowPosition;
        set { _settings.GlowPosition = value; GlowChanged(); }
    }

    public string FadeText => $"{GlowFadeMs / 1000:0.0}s";
    public string HeightText => $"{GlowHeight:0}";
    public string WidthText => $"{GlowWidth:0} %";

    public SolidColorBrush GlowBrush
    {
        get
        {
            var color = GlowOverlay.TryParseColor(_settings.GlowColor, out var c) ? c : Colors.Gray;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>Re-read every bindable value, e.g. after Recall Default changed the settings.</summary>
    public void Refresh()
    {
        foreach (var name in AllProperties)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // Separate from Changed(): glow options must not re-render the tone buffer.
    private void GlowChanged(bool colorChanged = false, string? textProperty = null,
        [CallerMemberName] string? property = null)
    {
        App.Current.ApplyGlowSettings();
        _onChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        if (textProperty != null)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(textProperty));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlowBrush)));
        if (colorChanged) App.Current.PreviewGlow(Group);
    }

    private void Changed(string textProperty, [CallerMemberName] string? property = null)
    {
        App.Current.RebuildSound(Group);
        _onChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(textProperty));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
