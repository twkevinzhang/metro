using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public enum Sfx { Click, Build, Zone, Bulldoze, Invalid, NoMoney, Cash, Loan, Bankrupt, Transit, Milestone }

/// <summary>A vehicle with its siren on: what drives, which one, where, and how loud it should be (0..1).</summary>
public readonly record struct Siren(byte Kind, int Tag, Vector3 At, float Loud);

/// <summary>All game audio: five looping ambience layers, the sirens of vehicles near by and the UI one-shots, synthesised into PCM at startup (no asset files).</summary>
public partial class AudioDirector : Node
{
    private const int Rate = 22050, Voices = 6;
    private const double Tau = Math.PI * 2;

    private enum Layer { Hum, Birds, Crickets, Wind, Water }

    // Per-layer and per-sound mix levels; everything is peak-normalised first, so these are the whole mix.
    private static readonly float[] LayerGain = { 0.42f, 0.2f, 0.13f, 0.3f, 0.3f };
    private static readonly float[] SfxGain = { 0.3f, 0.42f, 0.34f, 0.46f, 0.34f, 0.36f, 0.26f, 0.38f, 0.4f, 0.34f, 0.4f };
    // Tonal phrases get almost no pitch wobble, noisy ones a little more.
    private static readonly float[] SfxJitter = { 0.05f, 0.035f, 0.06f, 0.07f, 0.03f, 0.008f, 0.02f, 0.03f, 0f, 0.008f, 0f };

    private readonly AudioStreamPlayer[] _layers = new AudioStreamPlayer[5];
    private readonly float[] _level = new float[5];
    private readonly AudioStreamPlayer[] _voices = new AudioStreamPlayer[Voices];
    private readonly AudioStreamWav[] _sfx = new AudioStreamWav[10];
    private readonly ulong[] _lastPlayed = new ulong[10];
    private readonly Random _pitchRng = new(7);
    private Random _rng = new(20240);

    /// <summary>A siren being heard, which stays with its vehicle until it has died away.</summary>
    private sealed class Horn
    {
        public readonly AudioStreamPlayer3D Player = new() { AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled, AttenuationFilterCutoffHz = 20500, PanningStrength = 1.4f, VolumeDb = -80f };
        public Siren Of;
        public float Level, Target;
        public bool Busy;
    }

    private const int Horns = 3;
    private const float SirenGain = 0.2f;
    private readonly Horn[] _horns = new Horn[Horns];
    private readonly Dictionary<byte, AudioStreamWav> _sirens = new();
    private float _volume = 0.8f, _humPitch = 1f;
    private int _nextVoice;
    private bool _ready;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < _layers.Length; i++)
        {
            _rng = new Random(100 + i);
            _layers[i] = new AudioStreamPlayer { Stream = Wav(BuildLayer((Layer)i), true), VolumeDb = -80f };
            AddChild(_layers[i]);
            _layers[i].Play();
            _layers[i].StreamPaused = true;
        }
        for (int i = 0; i < _sfx.Length; i++)
        {
            _rng = new Random(200 + i);
            _sfx[i] = Wav(BuildSfx((Sfx)i), false);
        }
        for (int i = 0; i < Voices; i++) AddChild(_voices[i] = new AudioStreamPlayer());
        foreach (var kind in new[] { SimWorld.KindPolice, SimWorld.KindAmbulance, SimWorld.KindFireEngine }) _sirens[kind] = Wav(BuildSiren(kind), true);
        for (int i = 0; i < Horns; i++) AddChild((_horns[i] = new Horn()).Player);
        _ready = true;
    }

    /// <summary>Master volume 0..1 (0 = silent). Safe to call any time, including before _Ready.</summary>
    public void SetVolume(float v) => _volume = Mathf.Clamp(v, 0f, 1f);

    /// <summary>One-shot feedback sound; repeats of the same sound within 60 ms are dropped.</summary>
    public void Play(Sfx sfx)
    {
        int k = (int)sfx;
        if (!_ready || _volume <= 0f || (uint)k >= (uint)_sfx.Length) return;
        ulong now = Time.GetTicksMsec();
        if (_lastPlayed[k] != 0 && now - _lastPlayed[k] < 60) return;
        _lastPlayed[k] = Math.Max(now, 1);

        // First idle voice from the round-robin cursor; if all are busy, steal the oldest (the cursor itself).
        int pick = _nextVoice;
        for (int i = 0; i < Voices; i++)
            if (!_voices[(_nextVoice + i) % Voices].Playing) { pick = (_nextVoice + i) % Voices; break; }
        _nextVoice = (pick + 1) % Voices;
        var voice = _voices[pick];
        voice.Stream = _sfx[k];
        voice.VolumeDb = Db(SfxGain[k] * Master);
        voice.PitchScale = 1f + ((float)_pitchRng.NextDouble() * 2f - 1f) * SfxJitter[k];
        voice.Play();
    }

    /// <summary>Per-frame mix of the ambience layers. night/traffic/city/height/water are all 0..1. While the game is paused the city falls silent; only the sounds of the player's own clicks go on.</summary>
    public void UpdateAmbience(float delta, float night, float traffic, float city, float height, float water, bool paused)
    {
        if (!_ready) return;
        night = Mathf.Clamp(night, 0f, 1f); traffic = Mathf.Clamp(traffic, 0f, 1f); city = Mathf.Clamp(city, 0f, 1f);
        height = Mathf.Clamp(height, 0f, 1f); water = Mathf.Clamp(water, 0f, 1f);

        float near = Mathf.Lerp(1f, 0.35f, height);
        float busy = paused ? 0f : traffic;
        Span<float> target = stackalloc float[5];
        target[(int)Layer.Hum] = Mathf.Clamp(0.7f * busy + 0.3f * city, 0f, 1f) * Mathf.Lerp(1f, 0.25f, height);
        target[(int)Layer.Birds] = (1f - Mathf.SmoothStep(0.25f, 0.6f, night)) * Mathf.Lerp(1f, 0.3f, city) * near;
        target[(int)Layer.Crickets] = Mathf.SmoothStep(0.45f, 0.85f, night) * Mathf.Lerp(1f, 0.45f, city) * near;
        target[(int)Layer.Wind] = 0.1f + 0.9f * height * Mathf.Sqrt(height);
        target[(int)Layer.Water] = water * Mathf.Lerp(1f, 0.4f, height);

        if (paused) target.Clear();

        // into a pause it falls silent in about half a second, out of it and otherwise it drifts
        float k = 1f - Mathf.Exp(-Mathf.Max(delta, 0f) * (paused ? 7f : 2.2f));
        for (int i = 0; i < _layers.Length; i++)
        {
            _level[i] += (target[i] - _level[i]) * k;
            float gain = _level[i] * LayerGain[i] * Master;
            _layers[i].VolumeDb = Db(gain);
            // Inaudible layers are not mixed at all; resuming at -80 dB and fading up cannot pop.
            bool silent = gain < 0.0004f;
            if (_layers[i].StreamPaused != silent) _layers[i].StreamPaused = silent;
        }
        _humPitch += (0.92f + 0.16f * busy - _humPitch) * k;
        _layers[(int)Layer.Hum].PitchScale = _humPitch;
    }

    /// <summary>Lets the loudest few sirens be heard, each from where its vehicle is. A pause silences them, and they go on after it.</summary>
    public void UpdateSirens(float delta, List<Siren> near, bool paused)
    {
        if (!_ready) return;
        near.Sort((a, b) => b.Loud.CompareTo(a.Loud));
        foreach (var h in _horns) h.Target = 0;
        for (int i = 0; i < Math.Min(Horns, near.Count); i++)
        {
            var s = near[i];
            var horn = Array.Find(_horns, h => h.Busy && h.Of.Tag == s.Tag && h.Of.Kind == s.Kind);
            if (horn is null)
            {
                // one that is still dying away is not cut short: the new one waits until it can hardly be heard
                if ((horn = Array.Find(_horns, h => !h.Busy) ?? Array.Find(_horns, h => h.Level < 0.05f && !near.Exists(n => n.Tag == h.Of.Tag && n.Kind == h.Of.Kind))) is null) continue;
                horn.Busy = true;
                horn.Level = 0;
                horn.Player.Stream = _sirens[s.Kind];
                // two of a kind do not wail as one
                float own = (uint)s.Tag * 0.618f % 1f;
                horn.Player.PitchScale = 0.97f + 0.06f * own;
                horn.Player.Play(own * (float)horn.Player.Stream.GetLength());
            }
            horn.Of = s;
            horn.Target = s.Loud;
        }
        foreach (var h in _horns)
        {
            if (!h.Busy) continue;
            h.Level += ((paused ? 0 : h.Target) - h.Level) * (1f - Mathf.Exp(-Mathf.Max(delta, 0f) * 6f));
            float gain = h.Level * SirenGain * Master;
            h.Player.VolumeDb = Db(gain);
            h.Player.GlobalPosition = h.Of.At;
            bool silent = gain < 0.0004f;
            if (h.Player.StreamPaused != silent) h.Player.StreamPaused = silent;
            if (h.Target > 0 || h.Level > 0.004f) continue;
            h.Busy = false;
            h.Player.Stop();
        }
    }

    /// <summary>For the automated tour: the sirens to be heard right now.</summary>
    internal string SirensHeard()
    {
        var on = new List<string>();
        foreach (var h in _horns)
            if (h.Busy && !h.Player.StreamPaused)
                on.Add($"{(h.Of.Kind == SimWorld.KindPolice ? "police" : h.Of.Kind == SimWorld.KindAmbulance ? "ambulance" : "fire")} {h.Level:0.00} {(h.Player.Playing ? "" : "SILENT")}".TrimEnd());
        return on.Count == 0 ? "-" : string.Join(", ", on);
    }

    /// <summary>For the automated tour: how loud a vehicle's own siren is, 0 when it has none on.</summary>
    internal float Hears(byte kind, int tag) => Array.Find(_horns, h => h.Busy && h.Player.Playing && !h.Player.StreamPaused && h.Of.Kind == kind && h.Of.Tag == tag)?.Level ?? 0;

    /// <summary>For the automated tour: the sirens as files, to be listened to.</summary>
    internal void SaveSirens(string dir)
    {
        foreach (var (kind, wav) in _sirens) wav.SaveToWav($"{dir}/{(kind == SimWorld.KindPolice ? "police" : kind == SimWorld.KindAmbulance ? "ambulance" : "fire")}.wav");
    }

    // Squared so the slider feels even to the ear.
    private float Master => _volume * _volume;

    private static float Db(float linear) => linear < 0.0004f ? -80f : Mathf.LinearToDb(linear);

    // ---- ambience loops -------------------------------------------------------------------------

    private float[] BuildLayer(Layer layer)
    {
        switch (layer)
        {
            case Layer.Hum:
            {
                // Distant road rumble plus a band of tyre hiss that swells a few times per loop.
                int n = Rate * 4;
                var b = Bed(n, 30, 130);
                var tyres = Bed(n, 220, 650);
                var air = Bed(n, 900, 1800);
                for (int i = 0; i < n; i++)
                {
                    double p = (double)i / n;
                    b[i] = b[i] * (float)(1 + 0.2 * Math.Sin(Tau * p))
                         + tyres[i] * (float)(0.42 + 0.16 * Math.Sin(Tau * 2 * p + 1.3) + 0.08 * Math.Sin(Tau * 5 * p))
                         + air[i] * (float)(0.07 + 0.03 * Math.Sin(Tau * 3 * p + 0.4));
                }
                return b;
            }
            case Layer.Birds:
            {
                // Five short phrases of swept whistles scattered over six seconds; the gaps are the point.
                var b = new float[Rate * 6];
                for (int phrase = 0; phrase < 5; phrase++)
                {
                    double at = phrase * 1.2 + Rnd(0, 0.6), f = Rnd(2300, 4000), amp = Rnd(0.35, 1.0);
                    int notes = _rng.Next(2, 6);
                    double bend = Rnd(0.72, 1.35);
                    for (int j = 0; j < notes; j++)
                    {
                        double dur = Rnd(0.045, 0.09), nf = f * Rnd(0.94, 1.07);
                        Tone(b, at, dur, nf, nf * bend, amp * Rnd(0.7, 1.0), 0.012, dur * 0.7, 0.12);
                        at += dur + Rnd(0.03, 0.07);
                    }
                }
                return b;
            }
            case Layer.Crickets:
            {
                // Two insects with different pitch and chirp rate (both whole numbers per loop) over a faint shimmer.
                int n = Rate * 3;
                var b = Bed(n, 5200, 8000);
                for (int i = 0; i < n; i++) b[i] *= 0.05f;
                for (int c = 0; c < 6; c++)
                    for (int pulse = 0; pulse < 4; pulse++)
                        Tone(b, c * 0.5 + pulse * 0.027, 0.02, 4250, 4300, 0.55 + 0.1 * pulse, 0.005, 0.03, 0.08);
                for (int c = 0; c < 4; c++)
                    for (int pulse = 0; pulse < 3; pulse++)
                        Tone(b, 0.21 + c * 0.75 + pulse * 0.034, 0.024, 3620, 3650, 0.3, 0.006, 0.03, 0.08);
                return b;
            }
            case Layer.Wind:
            {
                int n = Rate * 5;
                var b = Bed(n, 180, 620);
                var high = Bed(n, 700, 2200);
                for (int i = 0; i < n; i++)
                {
                    double p = (double)i / n;
                    b[i] = b[i] * (float)(0.7 + 0.3 * Math.Sin(Tau * p + 0.8))
                         + high[i] * (float)(0.2 + 0.12 * Math.Sin(Tau * 2 * p) + 0.06 * Math.Sin(Tau * 3 * p + 2.0));
                }
                return b;
            }
            default:
            {
                // Flowing band of noise that laps three times per loop, with a few quiet rising droplets.
                int n = Rate * 4;
                var b = Bed(n, 500, 1900);
                var fizz = Bed(n, 2500, 5000);
                for (int i = 0; i < n; i++)
                {
                    double p = (double)i / n;
                    b[i] = b[i] * (float)(0.62 + 0.26 * Math.Sin(Tau * 3 * p) + 0.12 * Math.Sin(Tau * 7 * p + 1.1))
                         + fizz[i] * (float)(0.1 + 0.06 * Math.Sin(Tau * 3 * p - 0.9));
                }
                float peak = Peak(b);
                for (int d = 0; d < 9; d++)
                {
                    double f = Rnd(480, 1000);
                    Tone(b, Rnd(0, 4), Rnd(0.04, 0.07), f, f * Rnd(1.4, 1.8), peak * Rnd(0.12, 0.3), 0.008, 0.03);
                }
                return b;
            }
        }
    }

    // ---- sirens ----------------------------------------------------------------------------------

    private static float[] BuildSiren(byte kind) => kind switch
    {
        // quick yelps
        SimWorld.KindPolice => Wail(1.2, t => 620 + 640 * Math.Pow(0.5 - 0.5 * Math.Cos(Tau * t * 4), 0.8), 0.32),
        // two notes in turn, sliding a little from one to the other
        SimWorld.KindAmbulance => Wail(1.4, t => 745 + 185 * Math.Tanh(9 * Math.Sin(Tau * t)), 0.24),
        // one long, deep wail
        _ => Wail(5.0, t => 290 + 430 * Math.Pow(0.5 - 0.5 * Math.Cos(Tau * t), 0.7), 0.42),
    };

    /// <summary>A note that follows a pitch over one loop (t = 0..1) and comes out where it began, so the seam is not heard.</summary>
    /// <param name="edge">How reedy it is: the strength of its odd partials.</param>
    private static float[] Wail(double seconds, Func<double, double> pitch, double edge)
    {
        var b = Buf(seconds);
        double turns = 0;
        for (int i = 0; i < b.Length; i++) turns += pitch((double)i / b.Length) / Rate;
        double tune = Math.Round(turns) / turns, phase = 0;
        for (int i = 0; i < b.Length; i++)
        {
            b[i] = (float)(Math.Sin(phase) + edge * Math.Sin(3 * phase) + 0.35 * edge * Math.Sin(5 * phase) + 0.2 * edge * Math.Sin(2 * phase));
            phase += Tau * pitch((double)i / b.Length) * tune / Rate;
        }
        return b;
    }

    // ---- one-shots ------------------------------------------------------------------------------

    private float[] BuildSfx(Sfx sfx)
    {
        float[] b;
        switch (sfx)
        {
            case Sfx.Click:
                b = Buf(0.07);
                Noise(b, 0, 0.03, 1400, 5000, 0.6, 0.001, 0.005);
                Tone(b, 0, 0.06, 1180, 1100, 0.45, 0.002, 0.012, 0.2);
                break;
            case Sfx.Build:
                b = Buf(0.55);
                Tone(b, 0, 0.16, 165, 92, 0.9, 0.003, 0.045);
                Noise(b, 0, 0.04, 300, 2200, 0.25, 0.001, 0.008);
                Mallet(b, 0.012, 0.5, 659.3, 0.42, 0.14);
                Mallet(b, 0.012, 0.4, 987.8, 0.16, 0.09);
                break;
            case Sfx.Zone:
                b = Buf(0.3);
                Noise(b, 0, 0.26, 600, 3200, 0.55, 0.022, 0.05);
                Tone(b, 0.01, 0.14, 410, 540, 0.5, 0.008, 0.04);
                break;
            case Sfx.Bulldoze:
                b = Buf(0.7);
                Tone(b, 0, 0.3, 88, 48, 0.8, 0.006, 0.09);
                for (int i = 0; i < 16; i++)
                {
                    double at = Rnd(0, 0.42);
                    Noise(b, at, Rnd(0.04, 0.12), 60, Rnd(260, 700), 0.75 * Math.Exp(-at / 0.22), 0.004, Rnd(0.015, 0.04));
                }
                break;
            case Sfx.Invalid:
                b = Buf(0.34);
                for (int i = 0; i < 2; i++)
                {
                    double at = i * 0.115;
                    Tone(b, at, 0.12, 233, 208, 0.7 - 0.12 * i, 0.004, 0.03, 0.15);
                    Noise(b, at, 0.05, 150, 900, 0.3, 0.002, 0.012);
                }
                break;
            case Sfx.NoMoney:
                b = Buf(0.75);
                Mallet(b, 0, 0.4, 392.0, 0.6, 0.13);
                Mallet(b, 0.19, 0.55, 311.1, 0.55, 0.17);
                break;
            case Sfx.Cash:
                b = Buf(0.65);
                double[] sparkle = { 1568.0, 2093.0, 2637.0, 3136.0 };
                for (int i = 0; i < sparkle.Length; i++)
                {
                    Tone(b, i * 0.047, 0.4, sparkle[i], sparkle[i], 0.42, 0.002, 0.085);
                    // An inharmonic partial gives the metallic, coin-like edge.
                    Tone(b, i * 0.047, 0.2, sparkle[i] * 2.76, sparkle[i] * 2.76, 0.09, 0.001, 0.03);
                }
                Noise(b, 0, 0.03, 4000, 9000, 0.1, 0.001, 0.006);
                break;
            case Sfx.Loan:
                b = Buf(0.5);
                Noise(b, 0, 0.17, 1800, 6500, 0.3, 0.07, 0.05);
                Tone(b, 0.17, 0.2, 118, 66, 0.9, 0.003, 0.04);
                Noise(b, 0.17, 0.07, 120, 1300, 0.55, 0.002, 0.014);
                break;
            case Sfx.Bankrupt:
                b = Buf(2.6);
                double[] fall = { 440.0, 349.2, 329.6, 293.7 };
                for (int i = 0; i < fall.Length; i++)
                    Mallet(b, i * 0.4, i == 3 ? 1.35 : 0.9, fall[i], 0.55, i == 3 ? 0.42 : 0.3);
                Mallet(b, 1.2, 1.35, 146.8, 0.3, 0.45);
                break;
            case Sfx.Milestone:
                b = Buf(2.2);
                double[] rise = { 523.3, 659.3, 784.0, 1046.5 };
                for (int i = 0; i < rise.Length; i++)
                    Mallet(b, i * 0.13, i == 3 ? 1.6 : 0.9, rise[i], 0.45, i == 3 ? 0.5 : 0.24);
                Mallet(b, 0.39, 1.6, 261.6, 0.3, 0.5);
                break;
            default:
                b = Buf(1.1);
                Mallet(b, 0, 0.7, 587.3, 0.5, 0.2);
                Mallet(b, 0.17, 0.9, 880.0, 0.46, 0.26);
                Tone(b, 0.17, 0.4, 2640, 2640, 0.05, 0.002, 0.07);
                break;
        }
        return b;
    }

    // ---- synthesis helpers ----------------------------------------------------------------------

    private static float[] Buf(double seconds) => new float[(int)(seconds * Rate)];

    private double Rnd(double lo, double hi) => lo + _rng.NextDouble() * (hi - lo);

    private static double Pole(double hz) => 1 - Math.Exp(-Tau * hz / Rate);

    private static float Peak(float[] b)
    {
        float peak = 0f;
        foreach (float s in b) peak = Math.Max(peak, Math.Abs(s));
        return peak;
    }

    /// <summary>Band-limited noise that loops seamlessly: the filters run twice around the buffer so their state at the seam is continuous.</summary>
    private float[] Bed(int n, double lo, double hi)
    {
        var white = new float[n];
        for (int i = 0; i < n; i++) white[i] = (float)(_rng.NextDouble() * 2 - 1);
        var b = new float[n];
        double aLo = Pole(lo), aHi = Pole(hi), low = 0, y1 = 0, y2 = 0;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                low += aLo * (white[i] - low);
                y1 += aHi * (white[i] - low - y1);
                y2 += aHi * (y1 - y2);
                b[i] = (float)y2;
            }
        float peak = Peak(b);
        if (peak > 0f) for (int i = 0; i < n; i++) b[i] /= peak;
        return b;
    }

    /// <summary>Enveloped sine gliding f0→f1 with an optional octave partial. Writes wrap around the buffer, which keeps loops seamless.</summary>
    private static void Tone(float[] b, double at, double dur, double f0, double f1, double amp, double attack, double decay, double octave = 0)
    {
        int start = (int)(at * Rate), len = (int)(dur * Rate);
        double phase = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            phase += Tau * (f0 + (f1 - f0) * i / len) / Rate;
            double env = Math.Min(1, t / attack) * Math.Exp(-t / decay) * Math.Min(1, (dur - t) / 0.006);
            b[(start + i) % b.Length] += (float)(amp * env * (Math.Sin(phase) + octave * Math.Sin(2 * phase)));
        }
    }

    /// <summary>Soft struck-bar note: fundamental, a slightly sharp twin for a slow beat, and a short-lived upper partial.</summary>
    private static void Mallet(float[] b, double at, double dur, double freq, double amp, double decay)
    {
        Tone(b, at, dur, freq, freq, amp, 0.004, decay, 0.18);
        Tone(b, at, dur, freq * 1.006, freq * 1.006, amp * 0.45, 0.006, decay * 0.9);
        Tone(b, at, Math.Min(dur, 0.25), freq * 3.01, freq * 3.01, amp * 0.1, 0.002, decay * 0.25);
    }

    /// <summary>Enveloped burst of band-limited noise.</summary>
    private void Noise(float[] b, double at, double dur, double lo, double hi, double amp, double attack, double decay)
    {
        int start = (int)(at * Rate), len = (int)(dur * Rate);
        double aLo = Pole(lo), aHi = Pole(hi), low = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate, x = _rng.NextDouble() * 2 - 1;
            low += aLo * (x - low);
            y1 += aHi * (x - low - y1);
            y2 += aHi * (y1 - y2);
            double env = Math.Min(1, t / attack) * Math.Exp(-t / decay) * Math.Min(1, (dur - t) / 0.006);
            b[(start + i) % b.Length] += (float)(amp * env * y2 * 2.5);
        }
    }

    /// <summary>Peak-normalises to -3 dBFS and packs as 16-bit mono PCM; one-shots get a short fade so they end on silence.</summary>
    private static AudioStreamWav Wav(float[] b, bool loop)
    {
        int n = b.Length, fade = Rate / 100;
        float peak = Peak(b), scale = peak > 0f ? 0.7f / peak : 0f;
        var data = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            float s = b[i] * scale;
            if (!loop && i >= n - fade) s *= (float)(n - 1 - i) / fade;
            short v = (short)Math.Round(s * 32767f);
            data[i * 2] = (byte)v;
            data[i * 2 + 1] = (byte)(v >> 8);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = false,
            Data = data,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = 0,
            // the engine plays this sample too: n would be one past the end, which crashes on Android
            LoopEnd = loop ? n - 1 : 0,
        };
    }
}
