using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace KeyTonesWin;

/// <summary>
/// The user's imported sounds: audio files copied into one folder, decoded on demand
/// into short mono buffers at the engine's sample rate, and cached.
/// </summary>
public sealed class SampleLibrary
{
    private const long MaxFileBytes = 20L * 1024 * 1024;
    private const double SilenceThreshold = 0.0031622776601683794; // -50 dBFS
    private const int MaxSeconds = 3;
    private const double MinAudibleSeconds = 0.005;

    private static readonly string[] SupportedExtensions = { ".wav", ".mp3", ".aiff", ".aif", ".flac", ".m4a", ".wma" };

    private readonly Dictionary<string, float[]> _cache = new();
    private readonly object _lock = new();

    public SampleLibrary(string folder)
    {
        Folder = folder;
    }

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "KeyTonesWin", "sounds");

    public string Folder { get; }

    /// <summary>Checks and copies a file into the library. Returns its sound id, or null with a short message.</summary>
    public string? Import(string sourcePath, out string? error)
    {
        error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                error = "The file could not be found.";
                return null;
            }
            if (!IsSupported(sourcePath))
            {
                error = "This file type is not supported.";
                return null;
            }
            var info = new FileInfo(sourcePath);
            if (info.Length > MaxFileBytes)
            {
                error = "The file is larger than 20 MB.";
                return null;
            }

            var buffer = Decode(sourcePath, out int audibleSamples);
            if (buffer == null)
            {
                error = "This file could not be read as audio.";
                return null;
            }
            if (audibleSamples < ToneSynth.SampleRate * MinAudibleSeconds)
            {
                error = "The file contains no audible sound.";
                return null;
            }

            Directory.CreateDirectory(Folder);
            string name = StoreFile(info);
            string id = VoiceSettings.ImportPrefix + name;
            lock (_lock) _cache[id] = buffer;
            return id;
        }
        catch
        {
            error = "This file could not be imported.";
            return null;
        }
    }

    // Copies the file in, unless it is already there or an identical copy is.
    private string StoreFile(FileInfo source)
    {
        string folder = Path.GetFullPath(Folder);
        string sourceDir = source.DirectoryName ?? "";
        if (string.Equals(Path.GetFullPath(sourceDir).TrimEnd('\\', '/'), folder.TrimEnd('\\', '/'),
                StringComparison.OrdinalIgnoreCase))
            return source.Name;

        string stem = Path.GetFileNameWithoutExtension(source.Name);
        string ext = source.Extension;
        string name = source.Name;
        for (int n = 2; ; n++)
        {
            string target = Path.Combine(folder, name);
            if (!File.Exists(target))
            {
                File.Copy(source.FullName, target);
                return name;
            }
            if (SameContent(source.FullName, target)) return name;
            name = $"{stem} ({n}){ext}";
        }
    }

    private static bool SameContent(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    /// <summary>The decoded buffer for a sound id, or null when the file is missing or unreadable.</summary>
    public float[]? Load(string id)
    {
        try
        {
            if (id == null || !id.StartsWith(VoiceSettings.ImportPrefix, StringComparison.Ordinal)) return null;
            lock (_lock)
            {
                if (_cache.TryGetValue(id, out var cached)) return cached;
            }

            // The id comes from a settings file: never let it point outside the folder.
            string name = id.Substring(VoiceSettings.ImportPrefix.Length);
            if (name.Length == 0 || Path.GetFileName(name) != name) return null;
            string path = Path.Combine(Folder, name);
            if (!File.Exists(path)) return null;

            var buffer = Decode(path, out _);
            if (buffer == null || buffer.Length == 0) return null;
            lock (_lock) _cache[id] = buffer;
            return buffer;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Ids of the supported files in the folder, sorted by name.</summary>
    public IReadOnlyList<string> List()
    {
        try
        {
            if (!Directory.Exists(Folder)) return Array.Empty<string>();
            return Directory.EnumerateFiles(Folder)
                .Where(IsSupported)
                .Select(Path.GetFileName)
                .OfType<string>()
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Select(n => VoiceSettings.ImportPrefix + n)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>The file name without the "file:" prefix and the extension.</summary>
    public static string DisplayName(string id)
    {
        string name = id.StartsWith(VoiceSettings.ImportPrefix, StringComparison.Ordinal)
            ? id.Substring(VoiceSettings.ImportPrefix.Length)
            : id;
        return Path.GetFileNameWithoutExtension(name);
    }

    private static bool IsSupported(string path) =>
        Array.IndexOf(SupportedExtensions, Path.GetExtension(path).ToLowerInvariant()) >= 0;

    /// <summary>
    /// Decodes to mono at the engine rate, trims leading silence, keeps at most the first
    /// three seconds and peak-normalizes. Null when it cannot be read or is all silence.
    /// </summary>
    private static float[]? Decode(string path, out int audibleSamples)
    {
        audibleSamples = 0;
        try
        {
            using var reader = new AudioFileReader(path);
            int channels = reader.WaveFormat.Channels;
            if (channels < 1) return null;

            ISampleProvider source = reader;
            if (reader.WaveFormat.SampleRate != ToneSynth.SampleRate)
                source = new WdlResamplingSampleProvider(source, ToneSynth.SampleRate);

            int maxFrames = ToneSynth.SampleRate * MaxSeconds;
            var mono = new List<float>(maxFrames);
            var block = new float[ToneSynth.SampleRate / 10 * channels];
            bool started = false;
            int audible = 0;

            while (mono.Count < maxFrames)
            {
                int read = source.Read(block, 0, block.Length);
                if (read <= 0) break;
                for (int i = 0; i + channels <= read && mono.Count < maxFrames; i += channels)
                {
                    float sum = 0;
                    for (int c = 0; c < channels; c++) sum += block[i + c];
                    float v = sum / channels;
                    bool loud = Math.Abs(v) > SilenceThreshold;
                    if (!started)
                    {
                        if (!loud) continue; // leading silence
                        started = true;
                    }
                    if (loud) audible++;
                    mono.Add(v);
                }
            }

            if (mono.Count == 0) return Array.Empty<float>(); // decoded fine, but all silence

            float peak = 0;
            foreach (var v in mono) peak = Math.Max(peak, Math.Abs(v));
            if (peak <= 0) return Array.Empty<float>();
            var result = mono.ToArray();
            for (int i = 0; i < result.Length; i++) result[i] /= peak;
            audibleSamples = audible;
            return result;
        }
        catch
        {
            return null;
        }
    }
}
