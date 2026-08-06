namespace KeyTonesWin;

/// <summary>
/// Renders short percussive tones (a damped sine plus a decaying second
/// harmonic) into mono float buffers, mirroring KeyTones' four knobs:
/// pitch, length, damping, volume.
/// </summary>
public static class ToneSynth
{
    public const int SampleRate = 44100;

    /// <param name="pitch">Fundamental frequency in Hz.</param>
    /// <param name="lengthMs">Total duration of the tone in milliseconds.</param>
    /// <param name="damping">0 = ring for the full length, 1 = die off almost instantly (clicky).</param>
    /// <param name="volume">0–1 linear gain for this tone.</param>
    public static float[] Render(double pitch, double lengthMs, double damping, double volume)
    {
        pitch = Math.Clamp(pitch, 40, 8000);
        lengthMs = Math.Clamp(lengthMs, 10, 1000);
        damping = Math.Clamp(damping, 0, 1);
        volume = Math.Clamp(volume, 0, 1);

        double lengthSec = lengthMs / 1000.0;
        int n = Math.Max(32, (int)(SampleRate * lengthSec));
        var buf = new float[n];

        // Exponential decay constant: low damping rings through the whole
        // window, high damping collapses it into a click.
        double tau = lengthSec * (0.05 + 0.95 * Math.Pow(1.0 - damping, 2));
        double attack = Math.Min(0.0015, lengthSec * 0.1);

        for (int i = 0; i < n; i++)
        {
            double t = (double)i / SampleRate;
            double env = Math.Exp(-t / tau);
            if (t < attack) env *= t / attack;

            double s = Math.Sin(2 * Math.PI * pitch * t)
                     + 0.35 * Math.Sin(2 * Math.PI * pitch * 2 * t) * Math.Exp(-t / (tau * 0.5));

            buf[i] = (float)(s * env * volume * 0.6);
        }

        // Short fade-out so the buffer always ends at zero (no click).
        int fade = Math.Min(n, SampleRate * 4 / 1000);
        for (int i = 0; i < fade; i++)
            buf[n - 1 - i] *= (float)i / fade;

        return buf;
    }

    /// <summary>Two-note feedback blip: rising for unmute, falling for mute.</summary>
    public static float[] RenderBlip(bool rising)
    {
        double first = rising ? 440 : 660;
        double second = rising ? 660 : 330;
        var a = Render(first, 70, 0.6, 0.5);
        var b = Render(second, 110, 0.5, 0.5);
        int gap = SampleRate * 30 / 1000;
        var buf = new float[a.Length + gap + b.Length];
        a.CopyTo(buf, 0);
        b.CopyTo(buf, a.Length + gap);
        return buf;
    }
}
