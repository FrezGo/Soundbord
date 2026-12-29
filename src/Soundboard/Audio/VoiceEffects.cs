using NAudio.Wave;

namespace Soundboard.Audio;

/// <summary>Live-Stimmeffekte für das Mikrofon.</summary>
public enum VoiceEffect
{
    None,
    Robot,
    Helium,
    Monster,
    Echo,
    Hall,
    Radio,
    Autotune,
}

public static class VoiceEffects
{
    public static readonly VoiceEffect[] All = Enum.GetValues<VoiceEffect>();

    public static string DisplayName(VoiceEffect effect) => effect switch
    {
        VoiceEffect.None => "Normal",
        VoiceEffect.Robot => "Roboter",
        VoiceEffect.Helium => "Helium",
        VoiceEffect.Monster => "Monster",
        VoiceEffect.Echo => "Echo",
        VoiceEffect.Hall => "Halle",
        VoiceEffect.Radio => "Funk",
        VoiceEffect.Autotune => "Autotune",
        _ => effect.ToString(),
    };

    public static string Description(VoiceEffect effect) => effect switch
    {
        VoiceEffect.None => "Deine normale Stimme",
        VoiceEffect.Robot => "Metallische Roboterstimme",
        VoiceEffect.Helium => "Hohe Mickymaus-Stimme",
        VoiceEffect.Monster => "Tiefe, dunkle Stimme",
        VoiceEffect.Echo => "Wiederholt das Gesagte leiser",
        VoiceEffect.Hall => "Klingt wie in einer großen Halle",
        VoiceEffect.Radio => "Blechern wie ein Funkgerät",
        VoiceEffect.Autotune => "Zieht deine Stimme auf den nächsten Halbton, am besten beim Singen",
        _ => "",
    };
}

/// <summary>Eine Stufe des Autotune-Reglers: Die Stimme springt nur noch in Schritten dieser Größe.</summary>
/// <param name="Semitones">Größe eines Tonsprungs in Halbtönen.</param>
/// <param name="Exaggeration">So stark wird die eigene Sprachmelodie vergrößert, damit die Sprünge auch beim Reden kommen.</param>
public sealed record AutotuneLevel(string Name, int Semitones, float Exaggeration, string Hint)
{
    public static readonly AutotuneLevel[] All =
    {
        new("Halbton", 1, 1f, "klassisches Autotune"),
        new("Ganzton", 2, 1.6f, "hörbar daneben"),
        new("Terz", 4, 2.5f, "wie ein Kuckuck"),
        new("Quarte", 5, 3.2f, "Tatütata"),
        new("Quinte", 7, 4.5f, "Achterbahn"),
        new("Oktave", 12, 8f, "komplett übergeschnappt"),
    };

    public static int Clamp(int index) => Math.Clamp(index, 0, All.Length - 1);
}

/// <summary>
/// Wendet den gewählten Stimmeffekt auf das Mikrofon an (48 kHz Stereo float).
/// Rechnet pro Sample ohne zusätzliche Pufferung, damit kaum Latenz entsteht.
/// Der Effekt kann jederzeit aus dem UI-Thread umgeschaltet werden.
/// </summary>
public sealed class VoiceEffectSampleProvider : ISampleProvider
{
    private const int FadeSamples = 960; // 20 ms Einblenden nach dem Umschalten, verhindert Knacken

    private readonly ISampleProvider _source;
    private readonly float _rate;
    private volatile int _requested;
    private VoiceEffect _active = VoiceEffect.None;
    private int _fade = FadeSamples;

    private readonly PitchShifter _pitch;
    private readonly Robot _robot;
    private readonly Echo _echo;
    private readonly Reverb _reverb;
    private readonly RadioFilter _radio;
    private readonly Autotune _autotune;

    public VoiceEffectSampleProvider(ISampleProvider source, VoiceEffect effect)
    {
        _source = source;
        _rate = source.WaveFormat.SampleRate;
        _requested = (int)effect;
        _pitch = new PitchShifter(_rate);
        _robot = new Robot(_rate);
        _echo = new Echo(_rate);
        _reverb = new Reverb(_rate);
        _radio = new RadioFilter(_rate);
        _autotune = new Autotune(_rate);
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public VoiceEffect Effect
    {
        get => (VoiceEffect)_requested;
        set => _requested = (int)value;
    }

    /// <summary>Stufe des Autotune-Reglers (Index in <see cref="AutotuneLevel.All"/>).</summary>
    public int AutotuneLevelIndex
    {
        get => _autotune.Level;
        set => _autotune.Level = AutotuneLevel.Clamp(value);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int read = _source.Read(buffer, offset, count);

        var wanted = (VoiceEffect)_requested;
        if (wanted != _active)
        {
            _active = wanted;
            ResetState();
            _fade = 0;
        }
        if (_active == VoiceEffect.None && _fade >= FadeSamples) return read;

        int channels = WaveFormat.Channels;
        for (int i = offset; i + channels - 1 < offset + read; i += channels)
        {
            // Mikrofon ist praktisch immer mono: beide Kanäle zusammenfassen, Effekt einmal rechnen.
            float x = 0;
            for (int c = 0; c < channels; c++) x += buffer[i + c];
            x /= channels;

            float y = _active switch
            {
                VoiceEffect.Robot => _robot.Process(x),
                VoiceEffect.Helium => _pitch.Process(x),
                VoiceEffect.Monster => _pitch.Process(x),
                VoiceEffect.Echo => _echo.Process(x),
                VoiceEffect.Hall => _reverb.Process(x),
                VoiceEffect.Radio => _radio.Process(x),
                VoiceEffect.Autotune => _autotune.Process(x),
                _ => x,
            };

            if (_fade < FadeSamples) y *= (float)_fade++ / FadeSamples;
            y = SoftClip(y);
            for (int c = 0; c < channels; c++) buffer[i + c] = y;
        }
        return read;
    }

    private void ResetState()
    {
        _pitch.Reset(_active switch
        {
            VoiceEffect.Helium => 1.6f,
            VoiceEffect.Monster => 0.68f,
            _ => 1f,
        });
        _robot.Reset();
        _echo.Reset();
        _reverb.Reset();
        _radio.Reset();
        _autotune.Reset();
    }

    /// <summary>Weiche Begrenzung, damit laute Effekte nicht hart übersteuern.</summary>
    private static float SoftClip(float x)
    {
        const float knee = 0.8f;
        float a = MathF.Abs(x);
        if (a <= knee) return x;
        float limited = knee + (1f - knee) * MathF.Tanh((a - knee) / (1f - knee));
        return x < 0 ? -limited : limited;
    }

    // ===================== Einzelne Effekte =====================

    /// <summary>Ringförmiger Puffer mit Lesen an gebrochener Position (lineare Interpolation).</summary>
    private sealed class DelayLine
    {
        private readonly float[] _buf;
        private int _write;

        public DelayLine(int length) => _buf = new float[length];

        public int Length => _buf.Length;

        public void Write(float x)
        {
            _buf[_write] = x;
            if (++_write == _buf.Length) _write = 0;
        }

        /// <summary>Liest den Wert von vor <paramref name="delay"/> Samples (1 = zuletzt geschrieben).</summary>
        public float Read(float delay)
        {
            float pos = _write - delay;
            while (pos < 0) pos += _buf.Length;
            int i0 = (int)pos;
            float frac = pos - i0;
            int i1 = i0 + 1;
            if (i0 >= _buf.Length) i0 -= _buf.Length;
            if (i1 >= _buf.Length) i1 -= _buf.Length;
            return _buf[i0] + (_buf[i1] - _buf[i0]) * frac;
        }

        public void Clear()
        {
            Array.Clear(_buf);
            _write = 0;
        }
    }

    /// <summary>
    /// Tonhöhe verschieben mit zwei Leseköpfen, die über eine Verzögerungsleitung laufen
    /// und sich überblenden. Latenz höchstens eine Fensterlänge (~35 ms).
    /// </summary>
    private sealed class PitchShifter
    {
        private readonly DelayLine _line;
        private readonly float _window;
        private float _phase;
        private float _step;

        public PitchShifter(float rate)
        {
            _window = rate * 0.035f;
            _line = new DelayLine((int)_window + 8);
        }

        public void Reset(float ratio)
        {
            _line.Clear();
            _phase = 0;
            _step = (1f - ratio) / _window; // Verzögerung ändert sich um (1 - ratio) pro Sample
        }

        public float Process(float x)
        {
            _line.Write(x);
            _phase += _step;
            if (_phase >= 1f) _phase -= 1f;
            else if (_phase < 0f) _phase += 1f;

            float p2 = _phase + 0.5f;
            if (p2 >= 1f) p2 -= 1f;

            // Hann-Fenster: beide Gewichte ergeben zusammen immer 1.
            float g1 = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * _phase);
            float g2 = 1f - g1;
            return _line.Read(1f + _phase * _window) * g1 + _line.Read(1f + p2 * _window) * g2;
        }
    }

    /// <summary>Ringmodulation plus kurzer Kammfilter: klassische Roboterstimme.</summary>
    private sealed class Robot
    {
        private readonly float _carrierStep;
        private readonly DelayLine _comb;
        private readonly int _combDelay;
        private float _carrier;

        public Robot(float rate)
        {
            _carrierStep = 2f * MathF.PI * 55f / rate;
            _combDelay = (int)(rate / 110f); // metallischer Grundton bei 110 Hz
            _comb = new DelayLine(_combDelay + 2);
        }

        public void Reset()
        {
            _carrier = 0;
            _comb.Clear();
        }

        public float Process(float x)
        {
            _carrier += _carrierStep;
            if (_carrier > 2f * MathF.PI) _carrier -= 2f * MathF.PI;
            float ring = x * MathF.Sin(_carrier) * 1.6f;
            float y = ring + 0.6f * _comb.Read(_combDelay);
            _comb.Write(y);
            return y * 0.7f;
        }
    }

    private sealed class Echo
    {
        private readonly DelayLine _line;
        private readonly int _delay;

        public Echo(float rate)
        {
            _delay = (int)(rate * 0.28f);
            _line = new DelayLine(_delay + 2);
        }

        public void Reset() => _line.Clear();

        public float Process(float x)
        {
            float delayed = _line.Read(_delay);
            _line.Write(x + delayed * 0.45f);
            return x + delayed * 0.55f;
        }
    }

    /// <summary>Einfacher Schroeder-Hall: vier Kammfilter parallel, zwei Allpässe hintereinander.</summary>
    private sealed class Reverb
    {
        private readonly (DelayLine line, int delay)[] _combs;
        private readonly float[] _combLp;
        private readonly (DelayLine line, int delay)[] _allpasses;

        public Reverb(float rate)
        {
            float s = rate / 44100f;
            _combs = new[] { 1557, 1617, 1491, 1422 }
                .Select(d => (new DelayLine((int)(d * s) + 2), (int)(d * s))).ToArray();
            _combLp = new float[_combs.Length];
            _allpasses = new[] { 556, 441 }
                .Select(d => (new DelayLine((int)(d * s) + 2), (int)(d * s))).ToArray();
        }

        public void Reset()
        {
            foreach (var c in _combs) c.line.Clear();
            foreach (var a in _allpasses) a.line.Clear();
            Array.Clear(_combLp);
        }

        public float Process(float x)
        {
            float wet = 0;
            for (int i = 0; i < _combs.Length; i++)
            {
                var (line, delay) = _combs[i];
                float d = line.Read(delay);
                _combLp[i] = d * 0.7f + _combLp[i] * 0.3f; // dämpft Höhen im Nachhall
                line.Write(x * 0.5f + _combLp[i] * 0.82f);
                wet += d;
            }
            wet *= 0.25f;
            foreach (var (line, delay) in _allpasses)
            {
                float d = line.Read(delay);
                float input = wet + d * 0.5f;
                line.Write(input);
                wet = d - input * 0.5f;
            }
            return x * 0.8f + wet * 0.9f;
        }
    }

    /// <summary>Bandpass 500 Hz bis 3 kHz, Verzerrung und leichtes Rauschen.</summary>
    private sealed class RadioFilter
    {
        private readonly Biquad _hp1, _hp2, _lp1, _lp2;
        private readonly Random _random = new();

        public RadioFilter(float rate)
        {
            _hp1 = Biquad.HighPass(rate, 500f);
            _hp2 = Biquad.HighPass(rate, 500f);
            _lp1 = Biquad.LowPass(rate, 3000f);
            _lp2 = Biquad.LowPass(rate, 3000f);
        }

        public void Reset()
        {
            _hp1.Reset(); _hp2.Reset(); _lp1.Reset(); _lp2.Reset();
        }

        public float Process(float x)
        {
            float y = _lp2.Process(_lp1.Process(_hp2.Process(_hp1.Process(x))));
            y = MathF.Tanh(y * 4f) * 0.45f;
            return y + ((float)_random.NextDouble() - 0.5f) * 0.006f;
        }
    }

    /// <summary>
    /// Autotune: misst laufend die Tonhöhe und zieht sie auf ein Raster aus Tonsprüngen.
    /// Bei großen Sprüngen wird die Sprachmelodie um die mittlere Stimmlage herum übertrieben (höchstens eine Oktave).
    /// Der Lesekopf läuft minimal schneller oder langsamer als die Aufnahme und springt bei Bedarf
    /// um ganze Stimmperioden; dadurch passen die Wellen beim Überblenden zusammen.
    /// Verzögerung: 10 ms plus ein bis zwei Perioden. Ohne erkennbaren Ton (Rauschen, Zischlaute) läuft das Signal mit normalem Tempo durch.
    /// </summary>
    private sealed class Autotune
    {
        private const int HoldMeasurements = 8;     // je 5 ms
        private const int CenterMeasurements = 300;
        private const float MaxShift = 14f;         // Halbtöne

        private readonly float _rate;
        private readonly PitchDetector _detector;
        private readonly DelayLine _line;
        private readonly float _minDelay;
        private readonly int _fadeLength;
        private readonly float _glide;

        private float _delay, _oldDelay;
        private int _fadeLeft;
        private float _period;
        private float _note;    // Abstand zum Anker in Halbtönen
        private bool _hasNote;
        private float _ratio, _targetRatio;
        private volatile int _level;
        private int _activeLevel;
        private float _center;  // mittlere Stimmlage (MIDI-Ton)
        private float _anchor;  // Mitte des Rasters, ganzer Halbton
        private int _voicedCount, _unvoicedCount;

        /// <summary>Index in AutotuneLevel.All. Darf aus dem UI-Thread geändert werden.</summary>
        public int Level { get => _level; set => _level = value; }

        public Autotune(float rate)
        {
            _rate = rate;
            _detector = new PitchDetector(rate);
            _minDelay = rate * 0.010f;
            _fadeLength = (int)(rate * 0.004f);
            _glide = 1f - MathF.Exp(-1f / (rate * 0.003f));
            _line = new DelayLine((int)(rate * 0.06f));
            Reset();
        }

        public void Reset()
        {
            _detector.Reset();
            _line.Clear();
            _delay = _oldDelay = _minDelay;
            _fadeLeft = 0;
            _period = _rate / 150f;
            _hasNote = false;
            _voicedCount = _unvoicedCount = 0;
            _ratio = _targetRatio = 1f;
        }

        public float Process(float x)
        {
            _line.Write(x);
            if (_detector.Process(x)) UpdateTarget(_detector.Period);

            _ratio += (_targetRatio - _ratio) * _glide;
            float step = 1f - _ratio;
            _delay += step;
            _oldDelay += step;

            if (_fadeLeft == 0)
            {
                // Bei großen Tonsprüngen läuft der Lesekopf während des Überblendens weit: dann mehrere Perioden springen.
                float span = _period * MathF.Max(1f, MathF.Ceiling(_fadeLength * MathF.Abs(step) / _period));
                float jump = _delay < _minDelay ? span
                    : _delay > _minDelay + span * 1.25f ? -span
                    : 0f;
                if (jump != 0f)
                {
                    _oldDelay = _delay;
                    _delay += jump;
                    _fadeLeft = _fadeLength;
                }
            }

            float y = _line.Read(_delay);
            if (_fadeLeft > 0)
            {
                float old = (float)_fadeLeft-- / _fadeLength;
                y += (_line.Read(_oldDelay) - y) * old;
            }
            return y;
        }

        /// <param name="period">Stimmperiode in Samples, 0 = kein Ton erkannt.</param>
        private void UpdateTarget(float period)
        {
            if (period <= 0f)
            {
                // Kurze Aussetzer (bis 40 ms) überbrücken, sonst fällt die Stimme mitten im Ton zurück.
                if (++_unvoicedCount < HoldMeasurements) return;
                _hasNote = false;
                _targetRatio = 1f;
                return;
            }
            _unvoicedCount = 0;
            _period = period;
            float pitch = 69f + 12f * MathF.Log2(_rate / period / 440f);

            // Mittlere Stimmlage: anfangs schnell, danach träge (rund 1,5 s) mitführen.
            if (_voicedCount < CenterMeasurements) _voicedCount++;
            if (_voicedCount == 1) _center = _anchor = pitch;
            // Ausreißer (kurz falsch erkannte Oktave) dürfen die Mitte kaum verschieben.
            _center += Math.Clamp(pitch - _center, -5f, 5f) / _voicedCount;
            if (_voicedCount == 1 || MathF.Abs(_center - _anchor) > 0.6f) _anchor = MathF.Round(_center);

            int level = _level;
            if (level != _activeLevel)
            {
                _activeLevel = level;
                _hasNote = false;
            }
            var (_, grid, exaggeration, _) = AutotuneLevel.All[level];
            float wanted = (pitch - _anchor) * exaggeration;
            // Erst etwas hinter der Mitte zwischen zwei Tönen wechseln, sonst flattert die Stimme.
            if (!_hasNote || MathF.Abs(wanted - _note) > 0.6f * grid)
            {
                int steps = (int)MathF.Round(wanted / grid);
                if (exaggeration > 1f) steps = Math.Clamp(steps, -(12 / grid), 12 / grid);
                _note = steps * grid;
            }
            _hasNote = true;
            float shift = Math.Clamp(_anchor + _note - pitch, -MaxShift, MaxShift);
            _targetRatio = MathF.Pow(2f, shift / 12f);
        }
    }

    /// <summary>
    /// Tonhöhenerkennung nach dem YIN-Verfahren (de Cheveigné/Kawahara) für 70 bis 800 Hz.
    /// Rechnet alle 5 ms auf einem auf ein Viertel heruntergetakteten Signal.
    /// </summary>
    private sealed class PitchDetector
    {
        private const int Decimation = 4;
        private const float Threshold = 0.2f;    // darunter gilt das Signal als Ton
        private const float ClearThreshold = 0.05f; // darunter ist das Minimum eindeutig
        private const float MinPower = 0.00001f; // etwa -50 dBFS, darunter Stille

        private readonly Biquad _lp1, _lp2;
        private readonly int _minLag, _maxLag, _window, _hop;
        private readonly float[] _ring, _frame, _diff;
        private int _write, _skip, _sinceLast;

        public PitchDetector(float rate)
        {
            float low = rate / Decimation;
            _lp1 = Biquad.LowPass(rate, 1500f);
            _lp2 = Biquad.LowPass(rate, 1500f);
            _minLag = (int)(low / 800f);
            _maxLag = (int)(low / 70f);
            _window = (int)(low * 0.018f);
            _hop = (int)(low * 0.005f);
            _ring = new float[_window + _maxLag + 1];
            _frame = new float[_ring.Length];
            _diff = new float[_maxLag + 2];
        }

        /// <summary>Zuletzt gemessene Periode in Samples der vollen Abtastrate, 0 = kein Ton.</summary>
        public float Period { get; private set; }

        public void Reset()
        {
            _lp1.Reset(); _lp2.Reset();
            Array.Clear(_ring);
            _write = _skip = _sinceLast = 0;
            Period = 0;
        }

        /// <summary>true, wenn gerade neu gemessen wurde.</summary>
        public bool Process(float x)
        {
            float y = _lp2.Process(_lp1.Process(x));
            if (++_skip < Decimation) return false;
            _skip = 0;
            _ring[_write] = y;
            if (++_write == _ring.Length) _write = 0;
            if (++_sinceLast < _hop) return false;
            _sinceLast = 0;
            Period = Measure() * Decimation;
            return true;
        }

        private float Measure()
        {
            int n = _ring.Length;
            Array.Copy(_ring, _write, _frame, 0, n - _write);
            Array.Copy(_ring, 0, _frame, n - _write, _write);

            float power = 0;
            foreach (float v in _frame) power += v * v;
            if (power / n < MinPower) return 0;

            // Unterschied zwischen Signal und um "lag" verschobenem Signal, normiert auf den bisherigen Mittelwert.
            float sum = 0;
            _diff[0] = 1f;
            for (int lag = 1; lag <= _maxLag + 1; lag++)
            {
                float d = 0;
                for (int i = 0; i < _window; i++)
                {
                    float e = _frame[i] - _frame[i + lag];
                    d += e * e;
                }
                sum += d;
                _diff[lag] = sum > 0 ? d * lag / sum : 1f;
            }

            // Erstes klares Minimum nehmen; gibt es keins, das tiefste. Ein zu lockerer Wert fürs erste
            // Minimum würde Obertöne für den Grundton halten (eine Oktave zu hoch).
            int best = 0;
            for (int lag = _minLag; lag <= _maxLag; lag++)
            {
                if (_diff[lag] > _diff[lag - 1] || _diff[lag] > _diff[lag + 1]) continue;
                if (best == 0 || _diff[lag] < _diff[best]) best = lag;
                if (_diff[lag] < ClearThreshold) break;
            }
            if (best == 0 || _diff[best] >= Threshold) return 0;

            // Parabel durch die drei Werte um das Minimum: genauer als ein ganzes Sample.
            float left = _diff[best - 1], mid = _diff[best], right = _diff[best + 1];
            float curve = left - 2 * mid + right;
            return curve > 0 ? best + Math.Clamp(0.5f * (left - right) / curve, -0.5f, 0.5f) : best;
        }
    }

    private sealed class Biquad
    {
        private readonly float _b0, _b1, _b2, _a1, _a2;
        private float _x1, _x2, _y1, _y2;

        private Biquad(float b0, float b1, float b2, float a0, float a1, float a2)
        {
            _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0;
        }

        // Formeln aus dem "Audio EQ Cookbook" (R. Bristow-Johnson), Q = 0.707.
        public static Biquad LowPass(float rate, float freq)
        {
            float w = 2f * MathF.PI * freq / rate, cos = MathF.Cos(w), alpha = MathF.Sin(w) / (2f * 0.7071f);
            return new Biquad((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
        }

        public static Biquad HighPass(float rate, float freq)
        {
            float w = 2f * MathF.PI * freq / rate, cos = MathF.Cos(w), alpha = MathF.Sin(w) / (2f * 0.7071f);
            return new Biquad((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
        }

        public void Reset() => _x1 = _x2 = _y1 = _y2 = 0;

        public float Process(float x)
        {
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }
    }
}
