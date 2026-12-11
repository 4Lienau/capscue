using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CapsCue;

public enum GlowEdge { Bottom, Top, Left, Right }

public sealed class GlowSettings
{
    public const string PrimaryDisplay = "primary";
    public const string ActiveDisplay = "active";
    public const string AllDisplays = "all";

    public bool Enabled { get; set; } = true;
    public GlowEdge Edge { get; set; } = GlowEdge.Bottom;
    /// <summary>"primary", "all", "active" (the display holding the foreground window), or a display device name such as \\.\DISPLAY2.</summary>
    public string Display { get; set; } = PrimaryDisplay;
}

public enum AppFilterMode { AllExceptExcluded, AllowedOnly }

public sealed class AppEntry
{
    /// <summary>Executable file name, for example Code.exe. Rules match on this, case-insensitively.</summary>
    public string Exe { get; set; } = "";
    /// <summary>Full path last seen for that executable. Only used to show its icon.</summary>
    public string? Path { get; set; }
}

public sealed class AppRules
{
    public AppFilterMode Mode { get; set; } = AppFilterMode.AllExceptExcluded;
    public List<AppEntry> Excluded { get; set; } = new();
    public List<AppEntry> Allowed { get; set; } = new();

    /// <summary>The list the current mode uses.</summary>
    [JsonIgnore]
    public List<AppEntry> ActiveList => Mode == AppFilterMode.AllowedOnly ? Allowed : Excluded;

    // Rules match on the executable name, not the full path: installers and updaters
    // move apps between versioned folders, so a path rule would silently stop matching.
    public bool IsListed(string? exe) =>
        !string.IsNullOrEmpty(exe) &&
        ActiveList.Any(a => string.Equals(a.Exe, exe, StringComparison.OrdinalIgnoreCase));

    /// <summary>An unknown (null) app is active in the first mode and inactive in the second.</summary>
    public bool IsActiveFor(string? exe) =>
        Mode == AppFilterMode.AllowedOnly ? IsListed(exe) : !IsListed(exe);

    internal void Normalize()
    {
        Excluded = Clean(Excluded);
        Allowed = Clean(Allowed);
    }

    private static List<AppEntry> Clean(List<AppEntry>? list)
    {
        var result = new List<AppEntry>();
        foreach (var entry in list ?? new List<AppEntry>())
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Exe)) continue;
            if (result.Any(a => string.Equals(a.Exe, entry.Exe, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(entry);
        }
        return result;
    }
}

/// <summary>One key group's sound: which sound, and its four knobs.</summary>
public sealed class VoiceSettings
{
    public const string ImportPrefix = "file:";
    /// <summary>A built-in sound id (see ToneSynth.BuiltInVoices) or "file:" + file name of an imported sound.</summary>
    public string Sound { get; set; } = "tone";
    public double Semitones { get; set; }          // -30..30, 0 = the sound's natural pitch
    public double LengthMs { get; set; } = 60;     // 20..400
    public double Damping { get; set; } = 0.7;     // 0..1
    public double Volume { get; set; } = 0.5;      // 0..1, 0 = OFF

    public VoiceSettings Clone() => new()
    {
        Sound = Sound,
        Semitones = Semitones,
        LengthMs = LengthMs,
        Damping = Damping,
        Volume = Volume,
    };
}

/// <summary>A named set of the five key groups' sound settings.</summary>
public sealed class SoundPreset
{
    /// <summary>A factory id such as "classic", or a GUID string for user presets.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Dictionary<KeyGroup, VoiceSettings> Voices { get; set; } = new();

    [JsonIgnore]
    public bool IsFactory => SoundPresets.IsFactoryId(Id);

    /// <summary>Deep copy of the voices under a new id and name.</summary>
    public SoundPreset Clone(string newId, string newName) => new()
    {
        Id = newId,
        Name = newName,
        Voices = Voices.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
    };
}

/// <summary>One key group's glow: whether it glows, and its color and shape.</summary>
public sealed class GlowShape
{
    public bool Enabled { get; set; } = true;
    /// <summary>Glow color as #RRGGBB.</summary>
    public string Color { get; set; } = "#4DA3FF";
    public double FadeMs { get; set; } = 400;      // 100..2000
    /// <summary>Band thickness in device-independent pixels.</summary>
    public double Height { get; set; } = 120;      // 10..400
    /// <summary>Band length as a percentage of the edge length.</summary>
    public double Width { get; set; } = 100;       // 5..100
    /// <summary>-1 = far left/top, 0 = centered, 1 = far right/bottom.</summary>
    public double Position { get; set; }           // -1..1

    public GlowShape Clone() => new()
    {
        Enabled = Enabled,
        Color = Color,
        FadeMs = FadeMs,
        Height = Height,
        Width = Width,
        Position = Position,
    };
}

/// <summary>A named set of the five key groups' glow shapes.</summary>
public sealed class GlowPreset
{
    /// <summary>A factory id such as "classic", or a GUID string for user presets.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Dictionary<KeyGroup, GlowShape> Shapes { get; set; } = new();

    [JsonIgnore]
    public bool IsFactory => GlowPresets.IsFactoryId(Id);

    /// <summary>Deep copy of the shapes under a new id and name.</summary>
    public GlowPreset Clone(string newId, string newName) => new()
    {
        Id = newId,
        Name = newName,
        Shapes = Shapes.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
    };
}

public sealed class GroupSettings
{
    // Migration from settings files written before sound presets existed, when the
    // knobs lived on each group. These setters only record what the file held:
    // "Volume" can appear before or after "Enabled" in the JSON, so the combined
    // result is worked out later, in TakeLegacyVoice.
    private double? _legacyPitch;
    private double? _legacyLengthMs;
    private double? _legacyDamping;
    private double? _legacyVolume;
    private bool? _legacyEnabled;

    [JsonPropertyName("Pitch")]
    public double LegacyPitch { set => _legacyPitch = value; }

    [JsonPropertyName("LengthMs")]
    public double LegacyLengthMs { set => _legacyLengthMs = value; }

    [JsonPropertyName("Damping")]
    public double LegacyDamping { set => _legacyDamping = value; }

    [JsonPropertyName("Volume")]
    public double LegacyVolume { set => _legacyVolume = value; }

    [JsonPropertyName("Enabled")]
    public bool LegacyEnabled { set => _legacyEnabled = value; }

    /// <summary>
    /// The sound this group had in an old settings file, or null if the file had none.
    /// Fires once: the captured fields are cleared.
    /// </summary>
    internal VoiceSettings? TakeLegacyVoice()
    {
        if (_legacyPitch == null && _legacyLengthMs == null && _legacyDamping == null &&
            _legacyVolume == null && _legacyEnabled == null)
            return null;

        var voice = new VoiceSettings { Sound = "tone" };
        if (_legacyPitch is { } hz)
            voice.Semitones = hz > 0 ? Math.Clamp(12 * Math.Log2(hz / 440.0), -30, 30) : -30;
        if (_legacyLengthMs is { } length) voice.LengthMs = length;
        if (_legacyDamping is { } damping) voice.Damping = damping;
        if (_legacyVolume is { } volume) voice.Volume = volume;
        if (_legacyEnabled == false) voice.Volume = 0;

        _legacyPitch = _legacyLengthMs = _legacyDamping = _legacyVolume = null;
        _legacyEnabled = null;
        return voice;
    }

    // Migration from settings files written before glow presets existed, when the
    // glow lived on each group. Same idea as above: record what the file held,
    // and work out the result in TakeLegacyGlow.
    private bool? _legacyGlowEnabled;
    private string? _legacyGlowColor;
    private double? _legacyGlowFadeMs;
    private double? _legacyGlowHeight;
    private double? _legacyGlowWidth;
    private double? _legacyGlowPosition;

    [JsonPropertyName("GlowEnabled")]
    public bool? LegacyGlowEnabled { set => _legacyGlowEnabled = value; }

    [JsonPropertyName("GlowColor")]
    public string? LegacyGlowColor { set => _legacyGlowColor = value; }

    [JsonPropertyName("GlowFadeMs")]
    public double? LegacyGlowFadeMs { set => _legacyGlowFadeMs = value; }

    [JsonPropertyName("GlowHeight")]
    public double? LegacyGlowHeight { set => _legacyGlowHeight = value; }

    [JsonPropertyName("GlowWidth")]
    public double? LegacyGlowWidth { set => _legacyGlowWidth = value; }

    [JsonPropertyName("GlowPosition")]
    public double? LegacyGlowPosition { set => _legacyGlowPosition = value; }

    /// <summary>
    /// The glow this group had in an old settings file, built on a copy of fallback, or null
    /// if the file had none. Fires once: the captured fields are cleared.
    /// </summary>
    internal GlowShape? TakeLegacyGlow(GlowShape fallback)
    {
        if (_legacyGlowEnabled == null && _legacyGlowColor == null && _legacyGlowFadeMs == null &&
            _legacyGlowHeight == null && _legacyGlowWidth == null && _legacyGlowPosition == null)
            return null;

        var shape = fallback.Clone();
        if (_legacyGlowEnabled is { } enabled) shape.Enabled = enabled;
        // A color that does not parse keeps the fallback's color.
        if (GlowOverlay.TryParseColor(_legacyGlowColor, out var color)) shape.Color = GlowOverlay.ToHex(color);
        if (_legacyGlowFadeMs is { } fade) shape.FadeMs = fade;
        if (_legacyGlowHeight is { } height) shape.Height = height;
        if (_legacyGlowWidth is { } width) shape.Width = width;
        if (_legacyGlowPosition is { } position) shape.Position = position;

        _legacyGlowEnabled = null;
        _legacyGlowColor = null;
        _legacyGlowFadeMs = _legacyGlowHeight = _legacyGlowWidth = _legacyGlowPosition = null;
        return shape;
    }
}

/// <summary>
/// Volume and glow remembered for one sound output device. Mute is deliberately not
/// part of this: it is one global switch, so muting silences every device and a
/// device change never brings the sound back unexpectedly.
/// </summary>
public sealed class DeviceProfile
{
    public string Id { get; set; } = "";          // Windows audio endpoint id
    public string Name { get; set; } = "";        // friendly name last seen
    public double Volume { get; set; } = 0.8;     // 0..1
    public bool GlowEnabled { get; set; } = true;
}

/// <summary>Which modifier key the triple-tap mute gesture listens for.</summary>
public enum TripleTapModifier { Ctrl, Shift, Alt }

public enum AppTheme { Light, Dark }

/// <summary>Modifier keys of a global hotkey. Values match the Win32 MOD_ flags.</summary>
[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>A global hotkey: one or more modifiers plus one non-modifier key.</summary>
public sealed class HotkeySetting
{
    public HotkeyModifiers Modifiers { get; set; }

    /// <summary>Windows virtual-key code of the non-modifier key.</summary>
    public int Key { get; set; }

    /// <summary>At least one modifier plus a key that is not itself a modifier.</summary>
    [JsonIgnore]
    public bool IsValid =>
        Modifiers != HotkeyModifiers.None
        && Key is >= 1 and <= 254
        && Key is not (0x10 or 0xA0 or 0xA1 or 0x11 or 0xA2 or 0xA3 or 0x12 or 0xA4 or 0xA5
            or 0x5B or 0x5C or 0x14);

    public bool SameAs(HotkeySetting? other) =>
        other != null && other.Modifiers == Modifiers && other.Key == Key;

    /// <summary>For display, e.g. "Ctrl + Alt + K". Modifier order: Ctrl, Alt, Shift, Win.</summary>
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(Key));
        return string.Join(" + ", parts);
    }

    public static string KeyName(int virtualKey)
    {
        if (virtualKey is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A) return ((char)virtualKey).ToString();
        if (virtualKey is >= 0x70 and <= 0x87) return "F" + (virtualKey - 0x6F);
        if (virtualKey is >= 0x60 and <= 0x69) return "Num " + (virtualKey - 0x60);
        return virtualKey switch
        {
            0x20 => "Space",
            0x0D => "Enter",
            0x09 => "Tab",
            0x1B => "Esc",
            0x08 => "Backspace",
            0x2E => "Delete",
            0x2D => "Insert",
            0x24 => "Home",
            0x23 => "End",
            0x21 => "Page Up",
            0x22 => "Page Down",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            0x13 => "Pause",
            0x2C => "Print Screen",
            0xBA => ";",
            0xBB => "=",
            0xBC => ",",
            0xBD => "-",
            0xBE => ".",
            0xBF => "/",
            0xC0 => "`",
            0xDB => "[",
            0xDC => "\\",
            0xDD => "]",
            0xDE => "'",
            _ => $"Key 0x{virtualKey:X2}",
        };
    }
}

public sealed class AppSettings
{
    public double MasterVolume { get; set; } = 0.8;
    public bool Muted { get; set; }
    public List<DeviceProfile> Devices { get; set; } = new();
    public string ActiveDeviceId { get; set; } = "";

    /// <summary>The profile whose id is ActiveDeviceId, or null when no output device is active.</summary>
    [JsonIgnore]
    public DeviceProfile? ActiveDevice =>
        string.IsNullOrEmpty(ActiveDeviceId) ? null : Devices.FirstOrDefault(d => d.Id == ActiveDeviceId);

    /// <summary>
    /// Switch to another output device: remember the live values under the old one, then
    /// load the new one's profile into the live values (MasterVolume, Glow.Enabled).
    /// A device seen for the first time inherits the live values. Muted is never touched.
    /// </summary>
    public DeviceProfile? ActivateDevice(string? id, string? name)
    {
        StoreToActiveDevice();

        if (string.IsNullOrEmpty(id))
        {
            ActiveDeviceId = "";
            return null;
        }

        var profile = Devices.FirstOrDefault(d => d.Id == id);
        if (profile != null)
        {
            if (!string.IsNullOrEmpty(name)) profile.Name = name;
            MasterVolume = profile.Volume;
            Glow.Enabled = profile.GlowEnabled;
        }
        else
        {
            profile = new DeviceProfile
            {
                Id = id,
                Name = name ?? "",
                Volume = MasterVolume,
                GlowEnabled = Glow.Enabled,
            };
            Devices.Add(profile);
        }
        ActiveDeviceId = id;
        return profile;
    }

    /// <summary>Copy the live values into the active device's profile; no-op without one.</summary>
    public void StoreToActiveDevice()
    {
        var profile = ActiveDevice;
        if (profile == null) return;
        profile.Volume = MasterVolume;
        profile.GlowEnabled = Glow.Enabled;
    }

    /// <summary>Remove a device's profile. False for the active device or an unknown id.</summary>
    public bool ForgetDevice(string id)
    {
        if (id == ActiveDeviceId) return false;
        var profile = Devices.FirstOrDefault(d => d.Id == id);
        return profile != null && Devices.Remove(profile);
    }

    public bool TripleTapMute { get; set; } = true;
    public TripleTapModifier TripleTapKey { get; set; } = TripleTapModifier.Ctrl;

    /// <summary>The user's chosen theme; null means they have not chosen, so follow Windows.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AppTheme? Theme { get; set; }

    /// <summary>Global shortcut that toggles mute; null means none.</summary>
    public HotkeySetting? MuteHotkey { get; set; }

    /// <summary>Global shortcut that toggles visual feedback; null means none.</summary>
    public HotkeySetting? GlowHotkey { get; set; }
    public CapsLockMode CapsLockMode { get; set; } = CapsLockMode.Normal;

    // Migration from settings files written before CapsLockMode existed.
    [JsonPropertyName("DisableCapsLock")]
    public bool LegacyDisableCapsLock
    {
        set { if (value) CapsLockMode = CapsLockMode.Disabled; }
    }
    public GlowSettings Glow { get; set; } = new();
    public AppRules Apps { get; set; } = new();
    public List<SoundPreset> Presets { get; set; } = SoundPresets.Factory();
    public string ActivePresetId { get; set; } = "classic";
    public List<GlowPreset> GlowPresets { get; set; } = CapsCue.GlowPresets.Factory();
    public string ActiveGlowPresetId { get; set; } = "classic";

    // Files from before presets kept sound and glow per key group under "Groups". Those
    // are read once, migrated into presets by EnsureAllGroups, and never written back.
    private Dictionary<KeyGroup, GroupSettings>? _legacyGroups;

    // System.Text.Json skips a setter-only dictionary property, so this has a getter too. It
    // always reads as null, which WhenWritingNull keeps out of the saved file.
    [JsonPropertyName("Groups")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<KeyGroup, GroupSettings>? LegacyGroups
    {
        get => null;
        set => _legacyGroups = value;
    }

    /// <summary>The preset whose id is ActivePresetId. Never null once EnsureAllGroups has run.</summary>
    [JsonIgnore]
    public SoundPreset ActivePreset =>
        Presets.FirstOrDefault(p => p.Id == ActivePresetId)
        ?? Presets.FirstOrDefault()
        ?? (Presets = SoundPresets.Factory())[0];

    /// <summary>The glow preset whose id is ActiveGlowPresetId. Never null once EnsureAllGroups has run.</summary>
    [JsonIgnore]
    public GlowPreset ActiveGlowPreset =>
        GlowPresets.FirstOrDefault(p => p.Id == ActiveGlowPresetId)
        ?? GlowPresets.FirstOrDefault()
        ?? (GlowPresets = CapsCue.GlowPresets.Factory())[0];

    /// <summary>
    /// Fill in anything an older settings file predates, move per-group sound and glow
    /// from such a file into presets, and bring every preset into range.
    /// </summary>
    public void EnsureAllGroups()
    {
        Glow ??= new();
        Apps ??= new();
        Apps.Normalize();

        // No migration step for per-device profiles: a settings file from before this
        // feature has no Devices, and its global volume and glow values become the first
        // device's profile through the inherit rule in ActivateDevice. A "Muted" value on
        // a profile written by an earlier build is simply ignored on load.
        Devices ??= new();
        var seenDevices = new HashSet<string>();
        var keptDevices = new List<DeviceProfile>();
        foreach (var device in Devices)
        {
            if (device == null || string.IsNullOrWhiteSpace(device.Id) || !seenDevices.Add(device.Id)) continue;
            device.Name ??= "";
            device.Volume = double.IsNaN(device.Volume) ? 0.8 : Math.Clamp(device.Volume, 0, 1);
            keptDevices.Add(device);
        }
        Devices = keptDevices;
        ActiveDeviceId ??= "";
        if (!Devices.Any(d => d.Id == ActiveDeviceId)) ActiveDeviceId = "";

        EnsurePresets();
        EnsureGlowPresets();

        if (MuteHotkey is { IsValid: false }) MuteHotkey = null;
        if (GlowHotkey is { IsValid: false }) GlowHotkey = null;
        if (GlowHotkey != null && GlowHotkey.SameAs(MuteHotkey)) GlowHotkey = null;

        // The legacy groups have been migrated; drop them so this only ever runs once.
        _legacyGroups = null;
    }

    private const int MaxPresetNameLength = 40;

    private void EnsurePresets()
    {
        var classic = SoundPresets.Factory().First(p => p.Id == "classic");

        // Drop broken entries, then lay out the factory presets first, in factory order.
        Presets ??= new();
        var seen = new HashSet<string>();
        var kept = new List<SoundPreset>();
        foreach (var preset in Presets)
        {
            if (preset == null || string.IsNullOrWhiteSpace(preset.Id) || !seen.Add(preset.Id)) continue;
            kept.Add(preset);
        }
        var ordered = new List<SoundPreset>();
        foreach (var factory in SoundPresets.Factory())
            ordered.Add(kept.FirstOrDefault(p => p.Id == factory.Id) ?? factory);
        ordered.AddRange(kept.Where(p => !SoundPresets.IsFactoryId(p.Id)));
        Presets = ordered;

        // Files from before presets: the per-group knobs become a user preset, unless they
        // are just the old defaults, in which case Classic already sounds the same.
        var legacy = new Dictionary<KeyGroup, VoiceSettings>();
        foreach (var (group, settings) in _legacyGroups ?? new())
        {
            if (settings == null) continue;
            var voice = settings.TakeLegacyVoice();
            if (voice != null) legacy[group] = voice;
        }
        if (legacy.Count > 0)
        {
            var migrated = new SoundPreset { Id = Guid.NewGuid().ToString(), Name = "My sounds" };
            bool differs = false;
            foreach (var group in classic.Voices.Keys)
            {
                var voice = legacy.TryGetValue(group, out var v) ? v : classic.Voices[group].Clone();
                NormalizeVoice(voice);
                var reference = classic.Voices[group];
                if (Math.Abs(voice.Semitones - reference.Semitones) > 0.25 ||
                    Math.Abs(voice.LengthMs - reference.LengthMs) > 0.5 ||
                    Math.Abs(voice.Damping - reference.Damping) > 0.005 ||
                    Math.Abs(voice.Volume - reference.Volume) > 0.005)
                    differs = true;
                migrated.Voices[group] = voice;
            }
            if (differs)
            {
                Presets.Add(migrated);
                ActivePresetId = migrated.Id;
            }
            else
            {
                ActivePresetId = "classic";
            }
        }

        foreach (var preset in Presets)
        {
            preset.Voices ??= new();
            foreach (var group in classic.Voices.Keys)
            {
                if (!preset.Voices.TryGetValue(group, out var voice) || voice == null)
                    preset.Voices[group] = voice = classic.Voices[group].Clone();
                NormalizeVoice(voice);
            }
            if (!preset.IsFactory && string.IsNullOrWhiteSpace(preset.Name))
                preset.Name = "Untitled";
        }

        if (!Presets.Any(p => p.Id == ActivePresetId))
            ActivePresetId = "classic";
    }

    private static void NormalizeVoice(VoiceSettings voice)
    {
        voice.Semitones = Math.Clamp(voice.Semitones, -30, 30);
        voice.LengthMs = Math.Clamp(voice.LengthMs, 20, 400);
        voice.Damping = Math.Clamp(voice.Damping, 0, 1);
        voice.Volume = Math.Clamp(voice.Volume, 0, 1);
        if (string.IsNullOrEmpty(voice.Sound) ||
            !(ToneSynth.IsBuiltIn(voice.Sound) || voice.Sound.StartsWith(VoiceSettings.ImportPrefix, StringComparison.Ordinal)))
            voice.Sound = "tone";
    }

    private void EnsureGlowPresets()
    {
        var classic = CapsCue.GlowPresets.Factory().First(p => p.Id == "classic");

        // Drop broken entries, then lay out the factory presets first, in factory order.
        GlowPresets ??= new();
        var seen = new HashSet<string>();
        var kept = new List<GlowPreset>();
        foreach (var preset in GlowPresets)
        {
            if (preset == null || string.IsNullOrWhiteSpace(preset.Id) || !seen.Add(preset.Id)) continue;
            kept.Add(preset);
        }
        var ordered = new List<GlowPreset>();
        foreach (var factory in CapsCue.GlowPresets.Factory())
            ordered.Add(kept.FirstOrDefault(p => p.Id == factory.Id) ?? factory);
        ordered.AddRange(kept.Where(p => !CapsCue.GlowPresets.IsFactoryId(p.Id)));
        GlowPresets = ordered;

        // Files from before glow presets: the per-group glow becomes a user preset, unless it
        // is just the old defaults, in which case Classic already looks the same.
        var legacy = new Dictionary<KeyGroup, GlowShape>();
        foreach (var (group, settings) in _legacyGroups ?? new())
        {
            if (settings == null || !classic.Shapes.TryGetValue(group, out var reference)) continue;
            var shape = settings.TakeLegacyGlow(reference);
            if (shape != null) legacy[group] = shape;
        }
        if (legacy.Count > 0)
        {
            var migrated = new GlowPreset { Id = Guid.NewGuid().ToString(), Name = "My glow" };
            bool differs = false;
            foreach (var group in classic.Shapes.Keys)
            {
                var reference = classic.Shapes[group];
                var shape = legacy.TryGetValue(group, out var v) ? v : reference.Clone();
                NormalizeShape(shape, reference);
                if (shape.Enabled != reference.Enabled ||
                    !string.Equals(shape.Color, reference.Color, StringComparison.OrdinalIgnoreCase) ||
                    Math.Abs(shape.FadeMs - reference.FadeMs) > 0.5 ||
                    Math.Abs(shape.Height - reference.Height) > 0.5 ||
                    Math.Abs(shape.Width - reference.Width) > 0.5 ||
                    Math.Abs(shape.Position - reference.Position) > 0.005)
                    differs = true;
                migrated.Shapes[group] = shape;
            }
            if (differs)
            {
                GlowPresets.Add(migrated);
                ActiveGlowPresetId = migrated.Id;
            }
            else
            {
                ActiveGlowPresetId = "classic";
            }
        }

        foreach (var preset in GlowPresets)
        {
            preset.Shapes ??= new();
            foreach (var group in classic.Shapes.Keys)
            {
                if (!preset.Shapes.TryGetValue(group, out var shape) || shape == null)
                    preset.Shapes[group] = shape = classic.Shapes[group].Clone();
                NormalizeShape(shape, classic.Shapes[group]);
            }
            if (!preset.IsFactory && string.IsNullOrWhiteSpace(preset.Name))
                preset.Name = "Untitled";
        }

        if (!GlowPresets.Any(p => p.Id == ActiveGlowPresetId))
            ActiveGlowPresetId = "classic";
    }

    private static void NormalizeShape(GlowShape shape, GlowShape fallback)
    {
        if (!GlowOverlay.TryParseColor(shape.Color, out _))
            shape.Color = fallback.Color;
        shape.FadeMs = Math.Clamp(shape.FadeMs, 100, 2000);
        shape.Height = Math.Clamp(shape.Height, 10, 400);
        shape.Width = Math.Clamp(shape.Width, 5, 100);
        shape.Position = Math.Clamp(shape.Position, -1, 1);
    }

    // The sound and glow preset operations differ only in which list they work on,
    // so the rules that must stay identical live here.

    private static int AdjacentIndex(int count, int index, int delta) =>
        ((index + delta) % count + count) % count;

    /// <summary>"{name} copy", then "{name} copy 2", "{name} copy 3"... until no preset uses it.</summary>
    private static string UniqueCopyName(string name, Func<string, bool> inUse)
    {
        string baseName = $"{name} copy";
        string result = baseName;
        for (int n = 2; inUse(result); n++)
            result = $"{baseName} {n}";
        return result;
    }

    /// <summary>Trims the name and checks it: not empty, at most 40 characters, and not used by another preset (ignoring case).</summary>
    private static bool TryCleanName(string? name, Func<string, bool> usedByOther, out string clean)
    {
        clean = (name ?? "").Trim();
        if (clean.Length == 0 || clean.Length > MaxPresetNameLength) return false;
        return !usedByOther(clean);
    }

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Moves the active preset by delta in list order, wrapping at both ends.</summary>
    public SoundPreset SelectAdjacentPreset(int delta)
    {
        int count = Presets.Count;
        int index = Math.Max(0, Presets.IndexOf(ActivePreset));
        var target = Presets[AdjacentIndex(count, index, delta)];
        ActivePresetId = target.Id;
        return target;
    }

    /// <summary>Copies the active preset as a new user preset and makes it active.</summary>
    public SoundPreset DuplicateActivePreset()
    {
        var source = ActivePreset;
        string name = UniqueCopyName(source.Name, n => Presets.Any(p => SameName(p.Name, n)));

        var copy = source.Clone(Guid.NewGuid().ToString(), name);
        Presets.Add(copy);
        ActivePresetId = copy.Id;
        return copy;
    }

    /// <summary>Renames the active user preset. False when it is built in or the name is not acceptable.</summary>
    public bool RenameActivePreset(string name)
    {
        var preset = ActivePreset;
        if (preset.IsFactory) return false;
        if (!TryCleanName(name, n => Presets.Any(p => p != preset && SameName(p.Name, n)), out var clean))
            return false;
        preset.Name = clean;
        return true;
    }

    /// <summary>Deletes the active user preset; the one before it in the list becomes active.</summary>
    public bool DeleteActivePreset()
    {
        var preset = ActivePreset;
        if (preset.IsFactory) return false;
        int index = Presets.IndexOf(preset);
        Presets.RemoveAt(index);
        ActivePresetId = Presets[Math.Max(0, index - 1)].Id;
        return true;
    }

    /// <summary>Restores the active built-in preset to its original sounds.</summary>
    public bool RecallActivePresetDefaults()
    {
        var preset = ActivePreset;
        if (!preset.IsFactory) return false;
        var fresh = SoundPresets.Factory().FirstOrDefault(p => p.Id == preset.Id);
        if (fresh == null) return false;
        preset.Voices = fresh.Voices;
        return true;
    }

    /// <summary>Moves the active glow preset by delta in list order, wrapping at both ends.</summary>
    public GlowPreset SelectAdjacentGlowPreset(int delta)
    {
        int count = GlowPresets.Count;
        int index = Math.Max(0, GlowPresets.IndexOf(ActiveGlowPreset));
        var target = GlowPresets[AdjacentIndex(count, index, delta)];
        ActiveGlowPresetId = target.Id;
        return target;
    }

    /// <summary>Copies the active glow preset as a new user preset and makes it active.</summary>
    public GlowPreset DuplicateActiveGlowPreset()
    {
        var source = ActiveGlowPreset;
        string name = UniqueCopyName(source.Name, n => GlowPresets.Any(p => SameName(p.Name, n)));

        var copy = source.Clone(Guid.NewGuid().ToString(), name);
        GlowPresets.Add(copy);
        ActiveGlowPresetId = copy.Id;
        return copy;
    }

    /// <summary>Renames the active user glow preset. False when it is built in or the name is not acceptable.</summary>
    public bool RenameActiveGlowPreset(string name)
    {
        var preset = ActiveGlowPreset;
        if (preset.IsFactory) return false;
        if (!TryCleanName(name, n => GlowPresets.Any(p => p != preset && SameName(p.Name, n)), out var clean))
            return false;
        preset.Name = clean;
        return true;
    }

    /// <summary>Deletes the active user glow preset; the one before it in the list becomes active.</summary>
    public bool DeleteActiveGlowPreset()
    {
        var preset = ActiveGlowPreset;
        if (preset.IsFactory) return false;
        int index = GlowPresets.IndexOf(preset);
        GlowPresets.RemoveAt(index);
        ActiveGlowPresetId = GlowPresets[Math.Max(0, index - 1)].Id;
        return true;
    }

    /// <summary>Restores the active built-in glow preset to its original look.</summary>
    public bool RecallActiveGlowPresetDefaults()
    {
        var preset = ActiveGlowPreset;
        if (!preset.IsFactory) return false;
        var fresh = CapsCue.GlowPresets.Factory().FirstOrDefault(p => p.Id == preset.Id);
        if (fresh == null) return false;
        preset.Shapes = fresh.Shapes;
        return true;
    }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CapsCue", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options);
                if (loaded != null)
                {
                    loaded.EnsureAllGroups();
                    return loaded;
                }
            }
        }
        catch
        {
            // Corrupt settings file: fall through to defaults rather than fail to start.
        }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
        }
        catch
        {
        }
    }
}
