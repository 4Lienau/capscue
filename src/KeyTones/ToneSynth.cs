namespace KeyTonesWin;

/// <summary>
/// Renders short percussive sounds into mono float buffers: six synthesized
/// voices plus imported audio samples, all driven by the same four knobs
/// (pitch in semitones, length, damping, volume).
/// </summary>
public static class ToneSynth
{
    public const int SampleRate = 44100;

    /// <summary>The synthesized sounds a key group can use, in picker order.</summary>
    public static IReadOnlyList<(string Id, string Name)> BuiltInVoices { get; } = new[]
    {
        ("tone", "Tone"),
        ("click", "Click"),
        ("knock", "Knock"),
        ("wood", "Wood block"),
        ("bell", "Bell"),
        ("pop", "Pop"),
    };

    public static bool IsBuiltIn(string id) =>
        BuiltInVoices.Any(v => v.Id == id);

    // Peak level every voice is normalized to before Volume is applied, so all
    // voices are equally loud at the same Volume.
    private const double PeakLevel = 0.6;

    private static double BaseFrequency(string voice) => voice switch
    {
        "click" => 2500,
        "knock" => 180,
        "wood" => 800,
        "bell" => 880,
        "pop" => 500,
        _ => 440,
    };

    /// <param name="voice">A built-in sound id; anything unknown renders as "tone".</param>
    /// <param name="semitones">Offset from the sound's natural pitch.</param>
    /// <param name="lengthMs">Total duration in milliseconds.</param>
    /// <param name="damping">0 = ring for the full length, 1 = die off almost instantly (clicky).</param>
    /// <param name="volume">0 to 1 linear gain; 0 renders silence of the right length.</param>
    public static float[] Render(string voice, double semitones, double lengthMs, double damping, double volume)
    {
        if (!IsBuiltIn(voice)) voice = "tone";
        lengthMs = Math.Clamp(lengthMs, 10, 1000);
        damping = Math.Clamp(damping, 0, 1);
        volume = Math.Clamp(volume, 0, 1);
        double f = Math.Clamp(BaseFrequency(voice) * Math.Pow(2, semitones / 12.0), 30, 12000);

        double lengthSec = lengthMs / 1000.0;
        int n = Math.Max(32, (int)(SampleRate * lengthSec));
        var buf = new float[n];

        // Exponential decay constant: low damping rings through the whole
        // window, high damping collapses it into a click.
        double tau = lengthSec * (0.05 + 0.95 * Math.Pow(1.0 - damping, 2));
        double attack = Math.Min(0.0015, lengthSec * 0.1);

        // Fixed seed: a noisy sound must be identical every time it is rendered.
        var rng = new Random(12345);

        // Band-pass state for "click" (two-pole resonator, RBJ cookbook, 0 dB peak gain).
        double b0 = 0, a1 = 0, a2 = 0, x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        if (voice == "click")
        {
            double w0 = 2 * Math.PI * f / SampleRate;
            double alpha = Math.Sin(w0) / (2 * 3.0);
            double a0 = 1 + alpha;
            b0 = alpha / a0;
            a1 = -2 * Math.Cos(w0) / a0;
            a2 = (1 - alpha) / a0;
        }

        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / SampleRate;
            double s;
            switch (voice)
            {
                case "click":
                {
                    double x = rng.NextDouble() * 2 - 1;
                    double y = b0 * x - b0 * x2 - a1 * y1 - a2 * y2;
                    x2 = x1; x1 = x; y2 = y1; y1 = y;
                    s = y * Math.Exp(-t / (tau * 0.6));
                    break;
                }
                case "knock":
                {
                    // Pitch drops from 1.8f to f over the first 15 ms: the "thud".
                    double glide = Math.Min(t / 0.015, 1.0);
                    phase += 2 * Math.PI * f * (1.8 - 0.8 * glide) / SampleRate;
                    s = Math.Sin(phase);
                    if (t < 0.004) s += 0.4 * (rng.NextDouble() * 2 - 1);
                    s *= Math.Exp(-t / tau);
                    break;
                }
                case "wood":
                    s = Math.Sin(2 * Math.PI * f * t) * Math.Exp(-t / tau)
                      + 0.5 * Math.Sin(2 * Math.PI * f * 2.76 * t) * Math.Exp(-t / (tau * 0.5));
                    break;
                case "bell":
                    s = 0;
                    for (int k = 0; k < BellRatios.Length; k++)
                    {
                        double pf = f * BellRatios[k];
                        if (pf > SampleRate * 0.45) continue; // would alias
                        s += BellAmplitudes[k] * Math.Sin(2 * Math.PI * pf * t)
                             * Math.Exp(-t * (1 + 0.6 * k) / tau);
                    }
                    break;
                case "pop":
                {
                    // Pitch rises from 0.6f to 1.4f across the buffer: a bubble.
                    phase += 2 * Math.PI * f * (0.6 + 0.8 * i / n) / SampleRate;
                    s = Math.Sin(phase) * Math.Exp(-t / tau);
                    break;
                }
                default:
                    s = (Math.Sin(2 * Math.PI * f * t)
                         + 0.35 * Math.Sin(2 * Math.PI * f * 2 * t) * Math.Exp(-t / (tau * 0.5)))
                        * Math.Exp(-t / tau);
                    break;
            }

            if (t < attack) s *= t / attack;
            buf[i] = (float)s;
        }

        FadeOut(buf);
        Normalize(buf, volume);
        return buf;
    }

    private static readonly double[] BellRatios = { 1, 2.0, 2.76, 5.4 };
    private static readonly double[] BellAmplitudes = { 1, 0.5, 0.35, 0.2 };

    /// <summary>
    /// Plays an imported sample through the same knobs: resampled for pitch, cut to the
    /// length, optionally decayed, and scaled. The source is already peak-normalized.
    /// </summary>
    public static float[] RenderSample(float[] source, double semitones, double lengthMs, double damping, double volume)
    {
        if (source.Length == 0) return Array.Empty<float>();
        lengthMs = Math.Clamp(lengthMs, 10, 1000);
        damping = Math.Clamp(damping, 0, 1);
        volume = Math.Clamp(volume, 0, 1);
        double ratio = Math.Pow(2, Math.Clamp(semitones, -60, 60) / 12.0);

        double lengthSec = lengthMs / 1000.0;
        int n = Math.Max(32, Math.Min((int)(SampleRate * lengthSec), (int)(source.Length / ratio)));
        var buf = new float[n];

        bool decay = damping >= 0.005;
        double tau = lengthSec * (0.05 + 0.95 * Math.Pow(1.0 - damping, 2));

        for (int i = 0; i < n; i++)
        {
            double pos = i * ratio;
            int idx = (int)pos;
            if (idx >= source.Length) break;
            double frac = pos - idx;
            double next = idx + 1 < source.Length ? source[idx + 1] : 0;
            double s = source[idx] * (1 - frac) + next * frac;
            if (decay) s *= Math.Exp(-((double)i / SampleRate) / tau);
            buf[i] = (float)(s * PeakLevel * volume);
        }

        FadeOut(buf);
        return buf;
    }

    // Short fade-out so the buffer always ends at zero (no click).
    private static void FadeOut(float[] buf)
    {
        int n = buf.Length;
        int fade = Math.Min(n, SampleRate * 4 / 1000);
        for (int i = 0; i < fade; i++)
            buf[n - 1 - i] *= (float)i / fade;
    }

    private static void Normalize(float[] buf, double volume)
    {
        float peak = 0;
        foreach (var v in buf) peak = Math.Max(peak, Math.Abs(v));
        float gain = peak > 1e-9f ? (float)(PeakLevel * volume / peak) : 0f;
        for (int i = 0; i < buf.Length; i++) buf[i] *= gain;
    }

    // The tone voice's natural pitch is 440 Hz, so a frequency maps to a semitone offset.
    private static double SemitonesFromA440(double hz) => 12 * Math.Log2(hz / 440.0);

    /// <summary>Two-note feedback blip: rising for unmute, falling for mute.</summary>
    public static float[] RenderBlip(bool rising)
    {
        double first = rising ? 440 : 660;
        double second = rising ? 660 : 330;
        var a = Render("tone", SemitonesFromA440(first), 70, 0.6, 0.5);
        var b = Render("tone", SemitonesFromA440(second), 110, 0.5, 0.5);
        int gap = SampleRate * 30 / 1000;
        var buf = new float[a.Length + gap + b.Length];
        a.CopyTo(buf, 0);
        b.CopyTo(buf, a.Length + gap);
        return buf;
    }
}
