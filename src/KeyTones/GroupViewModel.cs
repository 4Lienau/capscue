using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace KeyTonesWin;

/// <summary>
/// Binds one key group's sound knobs and glow options to the settings UI. A sound
/// change re-renders that group's buffer immediately and schedules a debounced save.
/// The glow options only refresh the group's glow color and never re-render the sound.
/// The sound side edits a VoiceSettings that is swapped whenever the active preset changes.
/// </summary>
public sealed class GroupViewModel : INotifyPropertyChanged
{
    /// <summary>The picker entry that opens the import dialog instead of selecting a sound.</summary>
    public const string ImportAction = "@import";

    private static readonly string[] SoundProperties =
    {
        nameof(Sound), nameof(Semitones), nameof(LengthMs), nameof(Damping), nameof(Volume),
        nameof(PitchText), nameof(LengthText), nameof(DampText), nameof(VolumeText),
        nameof(DefaultSemitones), nameof(DefaultLengthMs), nameof(DefaultDamping), nameof(DefaultVolume),
    };

    private static readonly string[] GlowDefaultProperties =
    {
        nameof(DefaultGlowFadeMs), nameof(DefaultGlowHeight), nameof(DefaultGlowWidth), nameof(DefaultGlowPosition),
    };

    private static readonly string[] GlowProperties =
    {
        nameof(GlowEnabled), nameof(GlowColor), nameof(GlowBrush),
        nameof(GlowFadeMs), nameof(GlowHeight), nameof(GlowWidth), nameof(GlowPosition),
        nameof(FadeText), nameof(HeightText), nameof(WidthText),
    };

    private readonly Action _onChanged;
    private VoiceSettings _voice;
    private VoiceSettings? _factoryVoice;
    private GlowShape _glow;
    private GlowShape? _factoryGlow;

    public GroupViewModel(KeyGroup group, string displayName, string description,
        VoiceSettings voice, VoiceSettings? factoryVoice, GlowShape glow, GlowShape? factoryGlow, Action onChanged)
    {
        Group = group;
        DisplayName = displayName;
        Description = description;
        _voice = voice;
        _factoryVoice = factoryVoice;
        _glow = glow;
        _factoryGlow = factoryGlow;
        _onChanged = onChanged;
        (Icon, Title) = group switch
        {
            KeyGroup.Uppercase => ("A", "Uppercase"),
            KeyGroup.Lowercase => ("a", "Lowercase"),
            KeyGroup.Space => ("▁", "Space bar"),
            KeyGroup.Modifier => ("⇧", "Modifier"),
            _ => ("#", "Other keys"),
        };
    }

    /// <summary>Raised when the user picks "Import sound file..." in this row's sound picker.</summary>
    public event Action<GroupViewModel>? ImportRequested;

    /// <summary>Short badge text for the glow card.</summary>
    public string Icon { get; }
    public string Title { get; }

    public KeyGroup Group { get; }
    public string DisplayName { get; }
    public string Description { get; }

    /// <summary>Points the sound side at another preset's voice. Notifies the UI but neither re-renders nor saves.</summary>
    public void SetVoice(VoiceSettings voice, VoiceSettings? factoryVoice)
    {
        _voice = voice;
        _factoryVoice = factoryVoice;
        foreach (var name in SoundProperties)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>Points the glow side at another preset's shape. Notifies the UI but neither applies nor saves.</summary>
    public void SetGlow(GlowShape glow, GlowShape? factoryGlow)
    {
        _glow = glow;
        _factoryGlow = factoryGlow;
        foreach (var name in GlowProperties)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        foreach (var name in GlowDefaultProperties)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // NaN turns off the knob's double-click reset: user presets have no factory value to return to.
    public double DefaultSemitones => _factoryVoice?.Semitones ?? double.NaN;
    public double DefaultLengthMs => _factoryVoice?.LengthMs ?? double.NaN;
    public double DefaultDamping => _factoryVoice?.Damping ?? double.NaN;
    public double DefaultVolume => _factoryVoice?.Volume ?? double.NaN;
    public double DefaultGlowFadeMs => _factoryGlow?.FadeMs ?? double.NaN;
    public double DefaultGlowHeight => _factoryGlow?.Height ?? double.NaN;
    public double DefaultGlowWidth => _factoryGlow?.Width ?? double.NaN;
    public double DefaultGlowPosition => _factoryGlow?.Position ?? double.NaN;

    public string Sound
    {
        get => _voice.Sound;
        set
        {
            // A rebuilt picker list briefly clears the selection and pushes null back here.
            if (string.IsNullOrEmpty(value)) return;
            if (value == ImportAction)
            {
                // Not a sound: ask the window to import, and snap the picker back to the real value.
                ImportRequested?.Invoke(this);
                NotifySound();
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(NotifySound);
                return;
            }
            if (value == _voice.Sound) return;
            _voice.Sound = value;
            Changed();
        }
    }

    private void NotifySound() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Sound)));

    public double Semitones
    {
        get => _voice.Semitones;
        set { _voice.Semitones = value; Changed(nameof(PitchText)); }
    }

    public double LengthMs
    {
        get => _voice.LengthMs;
        set { _voice.LengthMs = value; Changed(nameof(LengthText)); }
    }

    public double Damping
    {
        get => _voice.Damping;
        set { _voice.Damping = value; Changed(nameof(DampText)); }
    }

    public double Volume
    {
        get => _voice.Volume;
        set { _voice.Volume = value; Changed(nameof(VolumeText)); }
    }

    /// <summary>Semitones to one decimal with an explicit sign: "+12", "0", "-9", "+2.9".</summary>
    public string PitchText
    {
        get
        {
            double rounded = Math.Round(Semitones, 1, MidpointRounding.AwayFromZero);
            return rounded == 0 ? "0" : rounded.ToString("+0.#;-0.#", CultureInfo.InvariantCulture);
        }
    }

    public string LengthText => $"{LengthMs:0}ms";
    public string DampText => Damping < 0.005 ? "OFF" : $"{Damping * 100:0}";
    public string VolumeText => Volume < 0.005 ? "OFF" : $"{Volume * 100:0}";

    public bool GlowEnabled
    {
        get => _glow.Enabled;
        set { _glow.Enabled = value; GlowChanged(); }
    }

    public string GlowColor
    {
        get => _glow.Color;
        set
        {
            if (_glow.Color == value) return;
            _glow.Color = value;
            GlowChanged(colorChanged: true);
        }
    }

    public double GlowFadeMs
    {
        get => _glow.FadeMs;
        set { _glow.FadeMs = value; GlowChanged(textProperty: nameof(FadeText)); }
    }

    public double GlowHeight
    {
        get => _glow.Height;
        set { _glow.Height = value; GlowChanged(textProperty: nameof(HeightText)); }
    }

    public double GlowWidth
    {
        get => _glow.Width;
        set { _glow.Width = value; GlowChanged(textProperty: nameof(WidthText)); }
    }

    public double GlowPosition
    {
        get => _glow.Position;
        set { _glow.Position = value; GlowChanged(); }
    }

    public string FadeText => $"{GlowFadeMs / 1000:0.0}s";
    public string HeightText => $"{GlowHeight:0}";
    public string WidthText => $"{GlowWidth:0} %";

    public SolidColorBrush GlowBrush
    {
        get
        {
            var color = GlowOverlay.TryParseColor(_glow.Color, out var c) ? c : Colors.Gray;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>Re-read every bindable value, e.g. after Recall Default changed the settings.</summary>
    public void Refresh()
    {
        foreach (var name in SoundProperties.Concat(GlowProperties))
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

    private void Changed(string? textProperty = null, [CallerMemberName] string? property = null)
    {
        App.Current.RebuildSound(Group);
        _onChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(textProperty));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
