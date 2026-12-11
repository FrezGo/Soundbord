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
        _ => "",
    };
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
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public VoiceEffect Effect
    {
        get => (VoiceEffect)_requested;
        set => _requested = (int)value;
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
