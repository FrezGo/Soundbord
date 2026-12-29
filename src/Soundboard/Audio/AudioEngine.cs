using System.Collections.Concurrent;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Soundboard.Audio;

/// <summary>
/// Spielt Sounds gleichzeitig auf zwei Ausgängen ab:
///  1. "Kabel" (z.B. VB-CABLE "CABLE Input"): Discord nimmt "CABLE Output" als Mikrofon.
///     Hier wird zusätzlich das echte Mikrofon dazugemischt, damit man weiter sprechen kann.
///  2. "Mithören" (Kopfhörer): nur die Sounds, ohne eigenes Mikrofon.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    public static readonly WaveFormat MixFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    private readonly ConcurrentDictionary<string, CachedSound> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private readonly Dictionary<string, List<Voice>> _voices = new(StringComparer.OrdinalIgnoreCase);
    private OutputBus? _cableBus;
    private OutputBus? _monitorBus;
    private WasapiCapture? _mic;
    private VolumeSampleProvider? _micVolume;
    private VoiceEffectSampleProvider? _micEffect;
    private VoiceEffect _voiceEffect = VoiceEffect.None;
    private int _autotuneLevel;

    public float MasterVolume { get; set; } = 1f;

    /// <summary>Aus: Sounds laufen nur auf dem Mithör-Ausgang, Discord hört sie nicht (das Mikro bleibt aktiv).</summary>
    public bool SendSoundsToCable { get; set; } = true;

    public float MicVolume
    {
        get => _micVolume?.Volume ?? 1f;
        set { if (_micVolume != null) _micVolume.Volume = value; }
    }

    /// <summary>Stimmeffekt auf dem Mikrofon. Kann jederzeit live umgeschaltet werden.</summary>
    public VoiceEffect VoiceEffect
    {
        get => _voiceEffect;
        set
        {
            _voiceEffect = value;
            if (_micEffect != null) _micEffect.Effect = value;
        }
    }

    /// <summary>Stufe des Autotune-Reglers (Index in AutotuneLevel.All). Wirkt sofort.</summary>
    public int AutotuneLevelIndex
    {
        get => _autotuneLevel;
        set
        {
            _autotuneLevel = value;
            if (_micEffect != null) _micEffect.AutotuneLevelIndex = value;
        }
    }

    public static List<AudioDevice> GetDevices(DataFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        return enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)
            .Select(d => new AudioDevice(d.ID, d.FriendlyName))
            .OrderBy(d => d.Name)
            .ToList();
    }

    public static string? GetDefaultDeviceId(DataFlow flow, Role role)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            return enumerator.GetDefaultAudioEndpoint(flow, role).ID;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Baut die Audio-Ausgänge neu auf. Gibt Warnungen für die Statuszeile zurück.</summary>
    public List<string> Configure(string? cableId, string? monitorId, string? micId, bool micPassthrough, float micVolume)
    {
        var warnings = new List<string>();
        lock (_lock)
        {
            DisposeDevices();
            using var enumerator = new MMDeviceEnumerator();

            if (cableId != null)
            {
                try { _cableBus = new OutputBus(enumerator.GetDevice(cableId)); }
                catch (Exception ex) { warnings.Add("Discord-Ausgang konnte nicht geöffnet werden: " + ex.Message); }
            }

            if (monitorId != null && monitorId != cableId)
            {
                try { _monitorBus = new OutputBus(enumerator.GetDevice(monitorId)); }
                catch (Exception ex) { warnings.Add("Mithör-Ausgang konnte nicht geöffnet werden: " + ex.Message); }
            }

            if (_cableBus != null && micPassthrough && micId != null)
            {
                try { StartMic(enumerator.GetDevice(micId), micVolume); }
                catch (Exception ex) { warnings.Add("Mikrofon konnte nicht geöffnet werden: " + ex.Message); }
            }
        }
        return warnings;
    }

    private void StartMic(MMDevice device, float volume)
    {
        var capture = new WasapiCapture(device, true, 20);
        var buffered = new BufferedWaveProvider(PlainFormat(capture.WaveFormat))
        {
            DiscardOnBufferOverflow = true,
            BufferDuration = TimeSpan.FromMilliseconds(200),
            ReadFully = true, // liefert Stille, wenn gerade nichts da ist
        };
        capture.DataAvailable += (_, e) => buffered.AddSamples(e.Buffer, 0, e.BytesRecorded);

        _micEffect = new VoiceEffectSampleProvider(AudioFormats.ToMixFormat(buffered.ToSampleProvider()), _voiceEffect)
        {
            AutotuneLevelIndex = _autotuneLevel,
        };
        _micVolume = new VolumeSampleProvider(_micEffect) { Volume = volume };
        _cableBus!.SetPermanentInput(_micVolume);
        capture.StartRecording();
        _mic = capture;
    }

    /// <summary>WASAPI liefert meist WaveFormatExtensible; NAudio-Konverter wollen das "einfache" Format.</summary>
    private static WaveFormat PlainFormat(WaveFormat f)
    {
        if (f.Encoding != WaveFormatEncoding.Extensible) return f;
        return f.BitsPerSample == 32
            ? WaveFormat.CreateIeeeFloatWaveFormat(f.SampleRate, f.Channels)
            : new WaveFormat(f.SampleRate, f.BitsPerSample, f.Channels);
    }

    /// <summary>Dekodiert einen Sound im Hintergrund vor, damit der Hotkey sofort reagiert.</summary>
    public void Preload(string path) => Task.Run(() =>
    {
        try { GetSound(path); } catch { /* Fehler zeigt Play() an */ }
    });

    public void Invalidate(string path) => _cache.TryRemove(path, out _);

    private CachedSound GetSound(string path) => _cache.GetOrAdd(path, p => new CachedSound(p));

    /// <summary>Dekodierter Sound (aus dem Cache), z. B. für die Wellenform beim Zuschneiden.</summary>
    public CachedSound Load(string path) => GetSound(path);

    /// <summary>
    /// Spielt einen Sound ab. Mit <paramref name="key"/> lässt er sich später gezielt stoppen.
    /// <paramref name="trimStart"/>/<paramref name="trimEnd"/> (Sekunden, Ende 0 = bis Schluss) spielen nur einen Ausschnitt.
    /// <paramref name="monitorOnly"/>: nur auf den Kopfhörern (Vorhören), nicht in Discord, außer es gibt keinen Mithör-Ausgang.
    /// </summary>
    public void Play(string path, float volume, string? key = null, double trimStart = 0, double trimEnd = 0, bool monitorOnly = false)
    {
        var sound = GetSound(path);
        var (start, end) = sound.Range(trimStart, trimEnd);
        var duration = TimeSpan.FromSeconds((end - start) / (double)(MixFormat.SampleRate * MixFormat.Channels));
        float v = volume * MasterVolume;
        lock (_lock)
        {
            var started = new List<Voice>(2);
            var buses = monitorOnly && _monitorBus != null
                ? new[] { _monitorBus }
                : new[] { SendSoundsToCable ? _cableBus : null, _monitorBus };
            foreach (var bus in buses)
            {
                if (bus == null) continue;
                var voice = new Voice(new VolumeSampleProvider(new CachedSoundSampleProvider(sound, start, end)) { Volume = v }, duration);
                bus.Add(voice);
                started.Add(voice);
            }

            if (key != null && started.Count > 0)
            {
                if (!_voices.TryGetValue(key, out var list)) _voices[key] = list = new List<Voice>();
                list.RemoveAll(x => x.IsFinished);
                list.AddRange(started);
            }
        }
    }

    /// <summary>Läuft unter diesem Schlüssel gerade noch ein Sound?</summary>
    public bool IsPlaying(string key)
    {
        lock (_lock)
        {
            if (!_voices.TryGetValue(key, out var list)) return false;
            list.RemoveAll(x => x.IsFinished);
            if (list.Count > 0) return true;
            _voices.Remove(key);
            return false;
        }
    }

    /// <summary>Stoppt alle Sounds unter diesem Schlüssel. true, wenn etwas lief.</summary>
    public bool Stop(string key)
    {
        lock (_lock)
        {
            if (!_voices.Remove(key, out var list)) return false;
            bool any = false;
            foreach (var voice in list)
            {
                any |= !voice.IsFinished;
                voice.Stop();
            }
            return any;
        }
    }

    public void StopAll()
    {
        lock (_lock)
        {
            foreach (var voice in _voices.Values.SelectMany(l => l)) voice.Stop();
            _voices.Clear();
            _cableBus?.StopSounds();
            _monitorBus?.StopSounds();
        }
    }

    private void DisposeDevices()
    {
        foreach (var voice in _voices.Values.SelectMany(l => l)) voice.Stop();
        _voices.Clear();
        try { _mic?.StopRecording(); } catch { }
        _mic?.Dispose();
        _mic = null;
        _micVolume = null;
        _micEffect = null;
        _cableBus?.Dispose();
        _cableBus = null;
        _monitorBus?.Dispose();
        _monitorBus = null;
    }

    public void Dispose()
    {
        lock (_lock) DisposeDevices();
    }

    /// <summary>
    /// Ein laufender Sound auf einem Ausgang. Stop() lässt ihn beim nächsten Lesen enden,
    /// der Mixer entfernt ihn dann von selbst. Als Rückfall gilt er nach seiner Länge
    /// (+1 s) auch dann als fertig, wenn das Gerät hängt und nicht mehr liest.
    /// </summary>
    private sealed class Voice : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly long _deadline;
        private volatile bool _stopped;
        private volatile bool _ended;

        public Voice(ISampleProvider source, TimeSpan duration)
        {
            _source = source;
            _deadline = Environment.TickCount64 + (long)duration.TotalMilliseconds + 1000;
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public bool IsFinished => _stopped || _ended || Environment.TickCount64 > _deadline;

        public void Stop() => _stopped = true;

        public int Read(float[] buffer, int offset, int count)
        {
            if (_stopped) { _ended = true; return 0; }
            int read = _source.Read(buffer, offset, count);
            if (read < count) _ended = true; // MixingSampleProvider entfernt den Eingang dann
            return read;
        }
    }

    /// <summary>Ein Ausgabegerät mit eigenem Mixer, der dauerhaft läuft (Stille, wenn nichts spielt).</summary>
    private sealed class OutputBus : IDisposable
    {
        private readonly WasapiOut _output;
        private readonly MixingSampleProvider _mixer;
        private ISampleProvider? _permanent;

        public OutputBus(MMDevice device)
        {
            _mixer = new MixingSampleProvider(MixFormat) { ReadFully = true };
            _output = new WasapiOut(device, AudioClientShareMode.Shared, true, 40);
            _output.Init(_mixer);
            _output.Play();
        }

        public void Add(ISampleProvider input) => _mixer.AddMixerInput(input);

        public void SetPermanentInput(ISampleProvider input)
        {
            _permanent = input;
            _mixer.AddMixerInput(input);
        }

        public void StopSounds()
        {
            _mixer.RemoveAllMixerInputs();
            if (_permanent != null) _mixer.AddMixerInput(_permanent);
        }

        public void Dispose()
        {
            try { _output.Stop(); } catch { }
            _output.Dispose();
        }
    }
}
