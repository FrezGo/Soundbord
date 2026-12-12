using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Soundboard.Audio;

/// <summary>Komplett in den Speicher dekodierter Sound im Mix-Format (48 kHz, Stereo, float).</summary>
public sealed class CachedSound
{
    public float[] Data { get; }

    public CachedSound(string path)
    {
        using var reader = AudioFormats.OpenReader(path);
        var provider = AudioFormats.ToMixFormat((ISampleProvider)reader);
        var data = new List<float>((int)Math.Min(reader.Length / 2, 48000 * 2 * 60));
        var buffer = new float[AudioEngine.MixFormat.SampleRate * AudioEngine.MixFormat.Channels];
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
            data.AddRange(buffer.AsSpan(0, read).ToArray());
        Data = data.ToArray();
    }

    public TimeSpan Duration =>
        TimeSpan.FromSeconds((double)Data.Length / (AudioEngine.MixFormat.SampleRate * AudioEngine.MixFormat.Channels));

    /// <summary>
    /// Rechnet einen Ausschnitt in Sekunden (Ende 0 = bis Schluss) in Sample-Positionen um,
    /// auf ganze Stereo-Frames gerundet. Ungültige Angaben ergeben den ganzen Sound.
    /// </summary>
    public (long Start, long End) Range(double startSeconds, double endSeconds)
    {
        const int perSecond = 48000 * 2;
        long Pos(double sec) => Math.Clamp((long)(sec * perSecond) / 2 * 2, 0, Data.Length);
        long start = Pos(startSeconds);
        long end = endSeconds > 0 ? Pos(endSeconds) : Data.Length;
        if (end - start < 2) return (0, Data.Length);
        return (start, end);
    }
}

public sealed class CachedSoundSampleProvider : ISampleProvider
{
    private readonly CachedSound _sound;
    private readonly long _end;
    private long _position;

    public CachedSoundSampleProvider(CachedSound sound) : this(sound, 0, sound.Data.Length) { }

    /// <summary>Spielt nur die Samples von <paramref name="start"/> bis <paramref name="end"/> (zugeschnitten).</summary>
    public CachedSoundSampleProvider(CachedSound sound, long start, long end)
    {
        _sound = sound;
        _position = start;
        _end = end;
    }

    public WaveFormat WaveFormat => AudioEngine.MixFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        long available = _end - _position;
        int toCopy = (int)Math.Min(available, count);
        if (toCopy <= 0) return 0;
        Array.Copy(_sound.Data, _position, buffer, offset, toCopy);
        _position += toCopy;
        return toCopy;
    }
}

/// <summary>Nimmt bei Mehrkanal-Quellen (z.B. 4-Kanal-Mikrofon-Arrays) nur die ersten beiden Kanäle.</summary>
public sealed class FirstTwoChannelsSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _channels;
    private float[] _buffer = Array.Empty<float>();

    public FirstTwoChannelsSampleProvider(ISampleProvider source)
    {
        _source = source;
        _channels = source.WaveFormat.Channels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count)
    {
        int frames = count / 2;
        int needed = frames * _channels;
        if (_buffer.Length < needed) _buffer = new float[needed];
        int read = _source.Read(_buffer, 0, needed);
        int readFrames = read / _channels;
        for (int i = 0; i < readFrames; i++)
        {
            buffer[offset + i * 2] = _buffer[i * _channels];
            buffer[offset + i * 2 + 1] = _buffer[i * _channels + 1];
        }
        return readFrames * 2;
    }
}

public static class AudioFormats
{
    public static readonly string[] Extensions = { ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".wma", ".aiff" };

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>mp3/wav/aiff über NAudio, ogg über NAudio.Vorbis, der Rest über Windows Media Foundation.</summary>
    public static WaveStream OpenReader(string path) =>
        Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase)
            ? new NAudio.Vorbis.VorbisWaveReader(path)
            : new AudioFileReader(path);

    /// <summary>Bringt beliebiges Audio auf 48 kHz Stereo float, damit es in den Mixer passt.</summary>
    public static ISampleProvider ToMixFormat(ISampleProvider source)
    {
        var target = AudioEngine.MixFormat;
        if (source.WaveFormat.Channels == 1)
            source = new MonoToStereoSampleProvider(source);
        else if (source.WaveFormat.Channels > 2)
            source = new FirstTwoChannelsSampleProvider(source);
        if (source.WaveFormat.SampleRate != target.SampleRate)
            source = new WdlResamplingSampleProvider(source, target.SampleRate);
        return source;
    }
}
