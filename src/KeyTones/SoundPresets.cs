namespace KeyTonesWin;

/// <summary>The built-in sound presets that ship with the app.</summary>
public static class SoundPresets
{
    private static readonly string[] FactoryIds = { "classic", "clicky", "knock", "woodblock", "bells", "bubbles" };

    public static bool IsFactoryId(string id) =>
        Array.IndexOf(FactoryIds, id) >= 0;

    /// <summary>The factory presets in display order. Fresh objects on every call, so callers may edit them.</summary>
    public static List<SoundPreset> Factory() => new()
    {
        // Within a preset each group keeps its own register so mistakes stay audible:
        // uppercase is brighter and ringier than lowercase, the space bar sits low.
        Make("classic", "Classic", "tone",
            V(3, 60, 0.70, 0.50), V(12, 95, 0.45, 0.70), V(-9, 70, 0.75, 0.50), V(7, 45, 0.85, 0.40), V(0, 55, 0.75, 0.45)),
        Make("clicky", "Clicky", "click",
            V(0, 40, 0.60, 0.55), V(7, 55, 0.45, 0.70), V(-7, 60, 0.55, 0.60), V(4, 30, 0.75, 0.35), V(-2, 40, 0.60, 0.50)),
        Make("knock", "Knock", "knock",
            V(0, 70, 0.60, 0.60), V(7, 90, 0.45, 0.75), V(-5, 110, 0.55, 0.65), V(3, 50, 0.75, 0.40), V(-2, 70, 0.60, 0.55)),
        Make("woodblock", "Wood Block", "wood",
            V(0, 70, 0.60, 0.50), V(7, 100, 0.40, 0.65), V(-7, 90, 0.60, 0.55), V(4, 50, 0.75, 0.35), V(-3, 70, 0.60, 0.45)),
        Make("bells", "Bells", "bell",
            V(0, 220, 0.35, 0.40), V(7, 320, 0.25, 0.55), V(-12, 260, 0.40, 0.45), V(5, 140, 0.55, 0.30), V(-5, 200, 0.40, 0.40)),
        Make("bubbles", "Bubbles", "pop",
            V(0, 70, 0.50, 0.55), V(7, 90, 0.40, 0.70), V(-7, 110, 0.50, 0.60), V(3, 50, 0.65, 0.35), V(-3, 70, 0.50, 0.50)),
    };

    // (semitones, lengthMs, damping, volume) for one group.
    private static (double St, double Len, double Damp, double Vol) V(double st, double len, double damp, double vol) =>
        (st, len, damp, vol);

    // Arguments are in the order Lowercase, Uppercase, Space, Modifier, Other.
    private static SoundPreset Make(string id, string name, string sound,
        (double St, double Len, double Damp, double Vol) lower,
        (double St, double Len, double Damp, double Vol) upper,
        (double St, double Len, double Damp, double Vol) space,
        (double St, double Len, double Damp, double Vol) modifier,
        (double St, double Len, double Damp, double Vol) other)
    {
        VoiceSettings Voice((double St, double Len, double Damp, double Vol) v) => new()
        {
            Sound = sound,
            Semitones = v.St,
            LengthMs = v.Len,
            Damping = v.Damp,
            Volume = v.Vol,
        };

        return new SoundPreset
        {
            Id = id,
            Name = name,
            Voices = new Dictionary<KeyGroup, VoiceSettings>
            {
                [KeyGroup.Lowercase] = Voice(lower),
                [KeyGroup.Uppercase] = Voice(upper),
                [KeyGroup.Space] = Voice(space),
                [KeyGroup.Modifier] = Voice(modifier),
                [KeyGroup.Other] = Voice(other),
            },
        };
    }
}
