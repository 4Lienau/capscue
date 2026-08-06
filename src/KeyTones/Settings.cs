using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyTonesWin;

public sealed class GroupSettings
{
    public bool Enabled { get; set; } = true;
    public double Pitch { get; set; } = 440;
    public double LengthMs { get; set; } = 60;
    public double Damping { get; set; } = 0.7;
    public double Volume { get; set; } = 0.5;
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
    public Dictionary<KeyGroup, GroupSettings> Groups { get; set; } = DefaultGroups();

    public static Dictionary<KeyGroup, GroupSettings> DefaultGroups() => new()
    {
        // Each group gets a distinct register so mistakes are audible:
        // uppercase is noticeably brighter and ringier than lowercase.
        [KeyGroup.Lowercase] = new() { Pitch = 520, LengthMs = 60, Damping = 0.70, Volume = 0.50 },
        [KeyGroup.Uppercase] = new() { Pitch = 880, LengthMs = 95, Damping = 0.45, Volume = 0.70 },
        [KeyGroup.Space] = new() { Pitch = 260, LengthMs = 70, Damping = 0.75, Volume = 0.50 },
        [KeyGroup.Modifier] = new() { Pitch = 660, LengthMs = 45, Damping = 0.85, Volume = 0.40 },
        [KeyGroup.Other] = new() { Pitch = 440, LengthMs = 55, Damping = 0.75, Volume = 0.45 },
    };

    /// <summary>Fill in any groups missing from an older settings file.</summary>
    public void EnsureAllGroups()
    {
        var defaults = DefaultGroups();
        foreach (var (group, settings) in defaults)
            Groups.TryAdd(group, settings);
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
