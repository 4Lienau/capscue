using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace KeyTonesWin;

/// <summary>
/// Keeps a low-latency output stream open continuously and mixes pre-rendered
/// tone buffers into it, so playing a keystroke sound is just an enqueue —
/// no device-open cost on the hot path. Overlapping keystrokes mix naturally.
/// The output follows the Windows default render device and reopens itself when
/// that device changes or is lost (unplugged headset, remote session change).
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private const int RefreshDelayMs = 300;
    private const int RetryDelayMs = 500;
    private const int MaxRetries = 5;

    private readonly MixingSampleProvider _mixer;
    private readonly VolumeSampleProvider _volume;
    private readonly object _lock = new();
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly NotificationClient _notifications;
    private readonly System.Threading.Timer _timer;

    // Guarded by _lock for writes. The volatile ones are also read lock-free: the stop and
    // notification paths must never wait on _lock (Dispose holds it while an output stops).
    private volatile IWavePlayer? _output;
    private MMDevice? _device;
    private EventHandler<StoppedEventArgs>? _stoppedHandler;
    private volatile bool _healthy;
    private volatile bool _disposed;
    private volatile int _retries;

    public AudioEngine(double masterVolume)
    {
        _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(ToneSynth.SampleRate, 2))
        {
            ReadFully = true,
        };
        _volume = new VolumeSampleProvider(_mixer) { Volume = (float)masterVolume };

        _timer = new System.Threading.Timer(_ => Refresh(), null, Timeout.Infinite, Timeout.Infinite);
        _notifications = new NotificationClient(this);
        try
        {
            _enumerator.RegisterEndpointNotificationCallback(_notifications);
        }
        catch
        {
            // Without notifications the engine still works on the initial device.
        }

        RefreshCore(raiseEvent: false);
    }

    /// <summary>Id of the endpoint the output is open on; null when there is no output.</summary>
    public string? DeviceId { get; private set; }

    /// <summary>Friendly name of that endpoint; null when there is no output.</summary>
    public string? DeviceName { get; private set; }

    /// <summary>Raised after the output was reopened on a different endpoint, or lost. Never on the COM thread, never under the lock.</summary>
    public event Action? DeviceChanged;

    public float MasterVolume
    {
        get => _volume.Volume;
        set => _volume.Volume = Math.Clamp(value, 0f, 1f);
    }

    /// <summary>
    /// Make the output match the current default render device. Returns true when the
    /// output was reopened (or lost). Never throws.
    /// </summary>
    public bool Refresh() => RefreshCore(raiseEvent: true);

    private bool RefreshCore(bool raiseEvent)
    {
        bool changed;
        try
        {
            lock (_lock)
            {
                if (_disposed) return false;

                MMDevice? candidate = null;
                try
                {
                    // Throws when there is no default render endpoint.
                    candidate = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
                }
                catch
                {
                    candidate = null;
                }

                string? previousId = DeviceId;

                if (candidate != null && candidate.ID == previousId && _healthy && _output != null)
                {
                    candidate.Dispose();
                    return false;
                }

                CloseOutput();

                if (candidate == null)
                {
                    // No device: a later notification will trigger the next attempt.
                    _retries = 0;
                    changed = previousId != null;
                }
                else if (OpenOutput(candidate))
                {
                    _retries = 0;
                    changed = true;
                }
                else
                {
                    candidate.Dispose();
                    if (_retries < MaxRetries)
                    {
                        _retries++;
                        Schedule(RetryDelayMs);
                    }
                    changed = previousId != null;
                }
            }
        }
        catch
        {
            return false;
        }

        if (changed && raiseEvent)
        {
            try { DeviceChanged?.Invoke(); } catch { }
        }
        return changed;
    }

    /// <summary>Opens the output on the device. Caller holds the lock. Takes ownership of the device on success.</summary>
    private bool OpenOutput(MMDevice device)
    {
        IWavePlayer? output = null;
        try
        {
            try
            {
                output = new WasapiOut(device, AudioClientShareMode.Shared, true, 25);
                output.Init(_volume);
            }
            catch
            {
                try { output?.Dispose(); } catch { }
                output = new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 };
                output.Init(_volume);
            }

            EventHandler<StoppedEventArgs>? handler = null;
            handler = (sender, _) => OnPlaybackStopped(sender);
            output.PlaybackStopped += handler;

            _output = output;
            _device = device;
            _stoppedHandler = handler;
            _healthy = true;
            output.Play();

            DeviceId = SafeId(device);
            DeviceName = SafeName(device);
            return true;
        }
        catch
        {
            try { output?.Dispose(); } catch { }
            _output = null;
            _device = null;
            _stoppedHandler = null;
            _healthy = false;
            return false;
        }
    }

    /// <summary>Disposes the current output. Caller holds the lock.</summary>
    private void CloseOutput()
    {
        var output = _output;
        var device = _device;
        var handler = _stoppedHandler;
        _output = null;
        _device = null;
        _stoppedHandler = null;
        _healthy = false;
        DeviceId = null;
        DeviceName = null;

        // Detach first so the stop caused by our own Dispose is not mistaken for device loss.
        if (output != null && handler != null)
        {
            try { output.PlaybackStopped -= handler; } catch { }
        }
        try { output?.Dispose(); } catch { }
        try { device?.Dispose(); } catch { }
    }

    private static string? SafeId(MMDevice device)
    {
        try { return device.ID; } catch { return null; }
    }

    private static string? SafeName(MMDevice device)
    {
        try { return device.FriendlyName; } catch { return null; }
    }

    private void OnPlaybackStopped(object? sender)
    {
        // Lock-free on purpose: this can run on the playback thread that Dispose is
        // waiting for while it holds _lock. Events from a replaced output are ignored.
        if (_disposed || !ReferenceEquals(sender, _output)) return;
        _healthy = false;
        _retries = 0;
        Schedule(RefreshDelayMs);
    }

    /// <summary>
    /// Called from COM notification callbacks. Only (re)starts the timer: touching audio
    /// devices from inside the callback can deadlock, and one physical change fires several.
    /// </summary>
    private void ScheduleFromNotification()
    {
        _retries = 0;
        Schedule(RefreshDelayMs);
    }

    private void Schedule(int delayMs)
    {
        if (_disposed) return;
        try { _timer.Change(delayMs, Timeout.Infinite); } catch { }
    }

    public void Play(float[] monoBuffer)
    {
        if (monoBuffer.Length == 0) return;
        // No usable output (unplugged, being reopened): drop the sound. Recovery comes
        // from the device notifications, not from the keystroke path.
        if (!_healthy) return;
        try
        {
            _mixer.AddMixerInput(new MonoToStereoSampleProvider(new BufferProvider(monoBuffer)));
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            try { _enumerator.UnregisterEndpointNotificationCallback(_notifications); } catch { }
            try { _timer.Dispose(); } catch { }
            CloseOutput();
            try { _enumerator.Dispose(); } catch { }
        }
    }

    /// <summary>Receives COM device notifications and does nothing but schedule a refresh.</summary>
    private sealed class NotificationClient : IMMNotificationClient
    {
        private readonly AudioEngine _engine;

        public NotificationClient(AudioEngine engine)
        {
            _engine = engine;
        }

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            if (flow == DataFlow.Render) _engine.ScheduleFromNotification();
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => _engine.ScheduleFromNotification();

        public void OnDeviceAdded(string pwstrDeviceId) => _engine.ScheduleFromNotification();

        public void OnDeviceRemoved(string deviceId) => _engine.ScheduleFromNotification();

        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
        {
        }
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
