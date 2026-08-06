using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace KeyTonesWin;

/// <summary>
/// Keeps a low-latency output stream open continuously and mixes pre-rendered
/// tone buffers into it, so playing a keystroke sound is just an enqueue —
/// no device-open cost on the hot path. Overlapping keystrokes mix naturally.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private readonly MixingSampleProvider _mixer;
    private readonly VolumeSampleProvider _volume;
    private IWavePlayer? _output;

    public AudioEngine(double masterVolume)
    {
        _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(ToneSynth.SampleRate, 2))
        {
            ReadFully = true,
        };
        _volume = new VolumeSampleProvider(_mixer) { Volume = (float)masterVolume };
        InitOutput();
    }

    private void InitOutput()
    {
        try
        {
            _output = new WasapiOut(AudioClientShareMode.Shared, useEventSync: true, latency: 25);
        }
        catch
        {
            _output = new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 };
        }
        _output.Init(_volume);
        _output.Play();
    }

    public float MasterVolume
    {
        get => _volume.Volume;
        set => _volume.Volume = Math.Clamp(value, 0f, 1f);
    }

    public void Play(float[] monoBuffer)
    {
        if (monoBuffer.Length == 0) return;
        try
        {
            _mixer.AddMixerInput(new MonoToStereoSampleProvider(new BufferProvider(monoBuffer)));
        }
        catch
        {
            // The output device may have disappeared (unplugged headset,
            // remote session change). Rebuild it once; drop the sound if
            // that also fails rather than crashing on a keystroke.
            try
            {
                _output?.Dispose();
                InitOutput();
                _mixer.AddMixerInput(new MonoToStereoSampleProvider(new BufferProvider(monoBuffer)));
            }
            catch
            {
            }
        }
    }

    public void Dispose()
    {
        _output?.Dispose();
        _output = null;
    }

    /// <summary>Plays a float buffer once; the mixer removes it when it ends.</summary>
    private sealed class BufferProvider : ISampleProvider
    {
        private readonly float[] _data;
        private int _pos;

        public BufferProvider(float[] data)
        {
            _data = data;
        }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(ToneSynth.SampleRate, 1);

        public int Read(float[] buffer, int offset, int count)
        {
            int available = Math.Min(count, _data.Length - _pos);
            Array.Copy(_data, _pos, buffer, offset, available);
            _pos += available;
            return available;
        }
    }
}
