namespace KeyTonesWin;

/// <summary>The built-in glow presets that ship with the app.</summary>
public static class GlowPresets
{
    private static readonly string[] FactoryIds = { "classic", "split", "subtle", "neon", "spotlight", "capsalert" };

    public static bool IsFactoryId(string id) =>
        Array.IndexOf(FactoryIds, id) >= 0;

    /// <summary>The factory presets in display order. Fresh objects on every call, so callers may edit them.</summary>
    public static List<GlowPreset> Factory() => new()
    {
        Make("classic", "Classic",
            S(true, "#4DA3FF", 400, 120, 100, 0), S(true, "#FF6B3D", 400, 120, 100, 0), S(true, "#4DA3FF", 400, 120, 100, 0),
            S(false, "#B48CFF", 400, 120, 100, 0), S(true, "#4DA3FF", 400, 120, 100, 0)),
        // Lowercase glows from the right half and uppercase from the left, so a shifted letter is easy to spot.
        Make("split", "Left and Right",
            S(true, "#06B6D4", 400, 140, 50, 1), S(true, "#C026D3", 400, 140, 50, -1), S(true, "#E5E7EB", 350, 100, 30, 0),
            S(false, "#B48CFF", 300, 100, 30, 0), S(true, "#06B6D4", 400, 140, 50, 1)),
        Make("subtle", "Subtle",
            S(true, "#8AB4F8", 250, 40, 100, 0), S(true, "#F6AD7B", 300, 50, 100, 0), S(true, "#8AB4F8", 250, 40, 100, 0),
            S(false, "#C4B5FD", 250, 40, 100, 0), S(true, "#8AB4F8", 250, 40, 100, 0)),
        Make("neon", "Neon",
            S(true, "#00E5FF", 600, 220, 100, 0), S(true, "#FF2D95", 700, 240, 100, 0), S(true, "#7CFF6B", 600, 220, 100, 0),
            S(true, "#FFD60A", 300, 120, 100, 0), S(true, "#B388FF", 600, 220, 100, 0)),
        Make("spotlight", "Spotlight",
            S(true, "#4DA3FF", 450, 180, 35, 0), S(true, "#FF6B3D", 500, 200, 45, 0), S(true, "#4DA3FF", 450, 160, 60, 0),
            S(false, "#B48CFF", 300, 120, 35, 0), S(true, "#4DA3FF", 450, 180, 35, 0)),
        // Only uppercase glows, so it doubles as a Caps Lock warning.
        Make("capsalert", "Caps Alert",
            S(false, "#4DA3FF", 400, 120, 100, 0), S(true, "#FF3B30", 700, 200, 100, 0), S(false, "#4DA3FF", 400, 120, 100, 0),
            S(false, "#B48CFF", 400, 120, 100, 0), S(false, "#4DA3FF", 400, 120, 100, 0)),
    };

    // (enabled, color, fadeMs, height, width, position) for one group.
    private static GlowShape S(bool enabled, string color, double fadeMs, double height, double width, double position) => new()
    {
        Enabled = enabled,
        Color = color,
        FadeMs = fadeMs,
        Height = height,
        Width = width,
        Position = position,
    };

    // Arguments are in the order Lowercase, Uppercase, Space, Modifier, Other.
    private static GlowPreset Make(string id, string name,
        GlowShape lower, GlowShape upper, GlowShape space, GlowShape modifier, GlowShape other) => new()
    {
        Id = id,
        Name = name,
        Shapes = new Dictionary<KeyGroup, GlowShape>
        {
            [KeyGroup.Lowercase] = lower,
            [KeyGroup.Uppercase] = upper,
            [KeyGroup.Space] = space,
            [KeyGroup.Modifier] = modifier,
            [KeyGroup.Other] = other,
        },
    };
}
