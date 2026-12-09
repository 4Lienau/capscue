using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyTonesWin;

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

public sealed class GroupSettings
{
    private bool _legacyDisabled;

    // Migration from settings files written before the per-group sound switch was
    // replaced by "Volume at 0". Only record the flag here: "Volume" can appear later
    // in the JSON and would overwrite a value set from this setter.
    [JsonPropertyName("Enabled")]
    public bool LegacyEnabled
    {
        set { if (!value) _legacyDisabled = true; }
    }

    internal void ApplyLegacy()
    {
        if (!_legacyDisabled) return;
        Volume = 0;
        _legacyDisabled = false;
    }

    public double Pitch { get; set; } = 440;
    public double LengthMs { get; set; } = 60;
    public double Damping { get; set; } = 0.7;
    public double Volume { get; set; } = 0.5;

    // Nullable on purpose: null means "written before the glow feature existed",
    // so EnsureAllGroups can fill in the default instead of guessing.
    public bool? GlowEnabled { get; set; }
    /// <summary>Glow color as #RRGGBB.</summary>
    public string? GlowColor { get; set; }
    public double? GlowFadeMs { get; set; }
    /// <summary>Band thickness in device-independent pixels.</summary>
    public double? GlowHeight { get; set; }
    /// <summary>Band length as a percentage of the edge length.</summary>
    public double? GlowWidth { get; set; }
    /// <summary>-1 = far left/top, 0 = centered, 1 = far right/bottom.</summary>
    public double? GlowPosition { get; set; }
}

public sealed class AppSettings
{
    public double MasterVolume { get; set; } = 0.8;
    public bool Muted { get; set; }
    public bool TripleTapMute { get; set; } = true;
    public CapsLockMode CapsLockMode { get; set; } = CapsLockMode.Normal;

    // Migration from settings files written before CapsLockMode existed.
    [JsonPropertyName("DisableCapsLock")]
    public bool LegacyDisableCapsLock
    {
        set { if (value) CapsLockMode = CapsLockMode.Disabled; }
    }
    public GlowSettings Glow { get; set; } = new();
    public AppRules Apps { get; set; } = new();
    public Dictionary<KeyGroup, GroupSettings> Groups { get; set; } = DefaultGroups();

    public static Dictionary<KeyGroup, GroupSettings> DefaultGroups() => new()
    {
        // Each group gets a distinct register so mistakes are audible:
        // uppercase is noticeably brighter and ringier than lowercase.
        [KeyGroup.Lowercase] = new() { Pitch = 520, LengthMs = 60, Damping = 0.70, Volume = 0.50, GlowEnabled = true, GlowColor = "#4DA3FF", GlowFadeMs = 400, GlowHeight = 120, GlowWidth = 100, GlowPosition = 0 },
        [KeyGroup.Uppercase] = new() { Pitch = 880, LengthMs = 95, Damping = 0.45, Volume = 0.70, GlowEnabled = true, GlowColor = "#FF6B3D", GlowFadeMs = 400, GlowHeight = 120, GlowWidth = 100, GlowPosition = 0 },
        [KeyGroup.Space] = new() { Pitch = 260, LengthMs = 70, Damping = 0.75, Volume = 0.50, GlowEnabled = true, GlowColor = "#4DA3FF", GlowFadeMs = 400, GlowHeight = 120, GlowWidth = 100, GlowPosition = 0 },
        [KeyGroup.Modifier] = new() { Pitch = 660, LengthMs = 45, Damping = 0.85, Volume = 0.40, GlowEnabled = false, GlowColor = "#B48CFF", GlowFadeMs = 400, GlowHeight = 120, GlowWidth = 100, GlowPosition = 0 },
        [KeyGroup.Other] = new() { Pitch = 440, LengthMs = 55, Damping = 0.75, Volume = 0.45, GlowEnabled = true, GlowColor = "#4DA3FF", GlowFadeMs = 400, GlowHeight = 120, GlowWidth = 100, GlowPosition = 0 },
    };

    /// <summary>
    /// Fill in any groups missing from an older settings file, and any fields
    /// (such as the glow options) that file predates.
    /// </summary>
    public void EnsureAllGroups()
    {
        var defaults = DefaultGroups();
        foreach (var (group, settings) in defaults)
            Groups.TryAdd(group, settings);

        foreach (var (group, settings) in defaults)
        {
            var loaded = Groups[group];
            loaded.ApplyLegacy();
            loaded.GlowEnabled ??= settings.GlowEnabled;
            if (!GlowOverlay.TryParseColor(loaded.GlowColor, out _))
                loaded.GlowColor = settings.GlowColor;
            loaded.GlowFadeMs = Math.Clamp(loaded.GlowFadeMs ?? settings.GlowFadeMs!.Value, 100, 2000);
            loaded.GlowHeight = Math.Clamp(loaded.GlowHeight ?? settings.GlowHeight!.Value, 10, 400);
            loaded.GlowWidth = Math.Clamp(loaded.GlowWidth ?? settings.GlowWidth!.Value, 5, 100);
            loaded.GlowPosition = Math.Clamp(loaded.GlowPosition ?? settings.GlowPosition!.Value, -1, 1);
        }

        Glow ??= new();
        Apps ??= new();
        Apps.Normalize();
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
        "KeyTonesWin", "settings.json");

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
