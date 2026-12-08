using System.Collections.Generic;
using Godot;

namespace FadedLion;

public enum Sfx { Bang, Pickup, Click, Swing, Hit, Hurt, Shriek, Blink, Beam, Clank, Death, Alarm, Hum, Sting, Gunshot, HeavyShot, Empty, Reload, Plasma, LaserCharge, LaserFire, Static }

/// <summary>
/// All sound is synthesised at runtime: an ambient drone that tightens with tension, a heartbeat that
/// follows your panic, and short effects. Swap in real samples later if you like.
/// </summary>
public partial class ProceduralAudio : Node
{
    private const int MixRate = 22050;
    private AudioStreamPlayer _player;
    private AudioStreamGeneratorPlayback _playback;

    /// <summary>0..1 - how close/active the threat is.</summary>
    public float Tension;
    /// <summary>0..1 - player's panic.</summary>
    public float Panic;

    private double _time;
    private double _droneA, _droneB, _eerie, _heart;
    private uint _noiseSeed = 1234567;
    private float _smoothTension;
    private readonly List<Voice> _voices = new();

    private sealed class Voice
    {
        public Sfx Type;
        public float T;
        public float Duration;
        public float Volume;
        public double Phase, Phase2;
        public float Lp;
    }

    public override void _Ready()
    {
        _player = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.12f },
            VolumeDb = -4f,
        };
        AddChild(_player);
        _player.Play();
        _playback = (AudioStreamGeneratorPlayback)_player.GetStreamPlayback();
    }

    public void Play(Sfx type, Vector3? at = null)
    {
        float volume = 1f;
        var player = Main.Instance?.Player;
        if (at is Vector3 p && player != null)
        {
            float d = p.DistanceTo(player.GlobalPosition);
            volume = Mathf.Clamp(1f - d / 45f, 0f, 1f);
            if (volume <= 0.02f) return;
        }
        if (_voices.Count > 24) return;
        float duration = type switch
        {
            Sfx.Bang => 0.4f, Sfx.Pickup => 0.12f, Sfx.Click => 0.04f, Sfx.Swing => 0.2f, Sfx.Hit => 0.18f,
            Sfx.Hurt => 0.3f, Sfx.Shriek => 1.3f, Sfx.Blink => 0.35f, Sfx.Beam => 0.6f, Sfx.Clank => 0.4f,
            Sfx.Death => 1.6f, Sfx.Alarm => 0.5f, Sfx.Hum => 5f, Sfx.Sting => 2.5f,
            Sfx.Gunshot => 0.45f, Sfx.HeavyShot => 0.8f, Sfx.Empty => 0.05f, Sfx.Reload => 0.5f,
            Sfx.Plasma => 0.6f, Sfx.LaserCharge => 1.15f, Sfx.LaserFire => 0.3f, Sfx.Static => 1.6f, _ => 0.2f,
        };
        _voices.Add(new Voice { Type = type, Duration = duration, Volume = volume });
    }

    public override void _Process(double delta)
    {
        if (_playback == null) return;
        int frames = _playback.GetFramesAvailable();
        const float dt = 1f / MixRate;
        for (int i = 0; i < frames; i++)
        {
            float s = Sample(dt);
            s = Mathf.Clamp(s, -1f, 1f);
            s = s / (1f + Mathf.Abs(s) * 0.5f); // soft clip
            _playback.PushFrame(new Vector2(s, s));
        }
        _voices.RemoveAll(v => v.T >= v.Duration);
    }

    private float Noise()
    {
        _noiseSeed = _noiseSeed * 1664525u + 1013904223u;
        return (_noiseSeed >> 8) / 8388608f - 1f;
    }

    private static float Sin(double phase) => (float)System.Math.Sin(phase * System.Math.Tau);

    private float Sample(float dt)
    {
        _time += dt;
        _smoothTension += (Tension - _smoothTension) * 0.00005f;
        float tension = _smoothTension;

        // Ambient drone: two detuned low tones that beat faster as tension rises.
        _droneA += 55.0 * dt;
        _droneB += (55.4 + tension * 2.5) * dt;
        float lfo = 0.75f + 0.25f * Sin(_time * 0.07);
        float s = (Sin(_droneA) + Sin(_droneB)) * 0.5f * (0.05f + tension * 0.09f) * lfo;

        // A thin, wavering high tone when things get bad.
        if (tension > 0.3f)
        {
            _eerie += (740.0 + 25.0 * Sin(_time * 0.31)) * dt;
            s += Sin(_eerie) * 0.012f * (tension - 0.3f);
        }

        // Heartbeat.
        if (Panic > 0.3f)
        {
            double bpm = 60 + Panic * 90;
            double period = 60.0 / bpm;
            double ph = _time % period;
            float beat = 0f;
            if (ph < 0.12) beat = Sin(ph * 48) * Mathf.Exp((float)(-ph * 30));
            else if (ph > 0.18 && ph < 0.3) beat = 0.7f * Sin((ph - 0.18) * 42) * Mathf.Exp((float)(-(ph - 0.18) * 30));
            s += beat * 0.35f * Mathf.Clamp((Panic - 0.3f) * 2f, 0f, 1f);
        }

        foreach (var v in _voices)
        {
            if (v.T >= v.Duration) continue;
            s += VoiceSample(v, dt) * v.Volume;
            v.T += dt;
        }
        return s;
    }

    private float VoiceSample(Voice v, float dt)
    {
        float t = v.T;
        float k = t / v.Duration;
        switch (v.Type)
        {
            case Sfx.Bang:
                v.Phase += 55 * dt;
                return Sin(v.Phase) * Mathf.Exp(-t * 10f) * 0.8f + Noise() * Mathf.Exp(-t * 25f) * 0.5f;
            case Sfx.Pickup:
                v.Phase += (880 + 700 * k) * dt;
                return Sin(v.Phase) * (1 - k) * 0.18f;
            case Sfx.Click:
                return Noise() * (1 - k) * 0.25f;
            case Sfx.Swing:
                v.Lp += (Noise() - v.Lp) * 0.15f;
                return v.Lp * Mathf.Sin(k * Mathf.Pi) * 0.5f;
            case Sfx.Hit:
                v.Phase += 110 * dt;
                return Noise() * Mathf.Exp(-t * 30f) * 0.6f + Sin(v.Phase) * Mathf.Exp(-t * 18f) * 0.5f;
            case Sfx.Hurt:
                v.Phase += (140 - 60 * k) * dt;
                return (Sin(v.Phase) > 0 ? 1f : -1f) * Mathf.Exp(-t * 7f) * 0.18f;
            case Sfx.Shriek:
            {
                float env = Mathf.Min(1f, t * 20f) * (1 - k);
                v.Phase += (1000 + 450 * Mathf.Sin(t * 44f) + 300 * k) * dt;
                v.Phase2 += (1510 + 300 * Mathf.Sin(t * 31f)) * dt;
                return (Sin(v.Phase) + 0.6f * Sin(v.Phase2) + Noise() * 0.2f) * env * 0.22f;
            }
            case Sfx.Blink:
                v.Phase += (200 + 2600 * k * k) * dt;
                return Sin(v.Phase) * Mathf.Sin(k * Mathf.Pi) * 0.25f;
            case Sfx.Beam:
                v.Phase += 320 * dt;
                v.Phase2 += 323 * dt;
                return ((float)(v.Phase % 1.0) * 2f - 1f + Sin(v.Phase2)) * 0.12f * (0.6f + 0.4f * Mathf.Sin(t * 60f)) * (1 - k);
            case Sfx.Clank:
                return (Sin(t * 523) + Sin(t * 1187) * 0.6f + Sin(t * 1951) * 0.4f) * Mathf.Exp(-t * 9f) * 0.2f;
            case Sfx.Death:
                v.Phase += (180 - 150 * k) * dt;
                return (Sin(v.Phase) * 0.6f + Noise() * 0.2f) * (1 - k) * 0.35f;
            case Sfx.Alarm:
                v.Phase += 1700 * dt;
                return (Sin(v.Phase) > 0 ? 1f : -1f) * (Mathf.Sin(t * 120f) > 0 ? 1f : 0f) * (1 - k) * 0.08f;
            case Sfx.Hum:
            {
                float env = Mathf.Sin(k * Mathf.Pi);
                v.Phase += 70 * dt;
                v.Phase2 += 72.5 * dt;
                return (Sin(v.Phase) + Sin(v.Phase2) + 0.3f * Sin(v.Phase * 3)) * env * 0.18f;
            }
            case Sfx.Gunshot:
            case Sfx.HeavyShot:
            {
                bool heavy = v.Type == Sfx.HeavyShot;
                v.Phase += (heavy ? 48 : 70) * dt;
                v.Lp += (Noise() - v.Lp) * (heavy ? 0.25f : 0.45f);
                float crack = Noise() * Mathf.Exp(-t * 60f);
                float body = v.Lp * Mathf.Exp(-t * (heavy ? 6f : 11f));
                float thump = Sin(v.Phase) * Mathf.Exp(-t * 14f);
                return (crack * 0.9f + body * 1.4f + thump * 0.7f) * (heavy ? 0.9f : 0.7f);
            }
            case Sfx.Empty:
                return (Sin(t * 2400) > 0 ? 1f : -1f) * (1 - k) * 0.12f;
            case Sfx.Reload:
            {
                float c1 = t < 0.04f ? Noise() * (1 - t / 0.04f) : 0f;
                float c2 = t > 0.32f && t < 0.38f ? Noise() * (1 - (t - 0.32f) / 0.06f) : 0f;
                return (c1 + c2) * 0.35f;
            }
            case Sfx.Plasma:
            {
                v.Phase += (520 - 380 * k) * dt;
                v.Lp += (Noise() - v.Lp) * 0.08f;
                return (Sin(v.Phase) * 0.6f + v.Lp * 1.2f) * Mathf.Sin(k * Mathf.Pi) * 0.3f;
            }
            case Sfx.LaserCharge:
                v.Phase += (300 + 2200 * k * k) * dt;
                return Sin(v.Phase) * k * 0.14f;
            case Sfx.LaserFire:
                v.Phase += (3200 - 2000 * k) * dt;
                return (Sin(v.Phase) + Noise() * 0.4f) * (1 - k) * 0.3f;
            case Sfx.Static:
                v.Lp += (Noise() - v.Lp) * 0.6f;
                return (Noise() - v.Lp) * 0.12f * (0.7f + 0.3f * Mathf.Sin(t * 37f));
            case Sfx.Sting:
            {
                float env = Mathf.Min(1f, t * 3f) * (1 - k);
                return (Sin(t * 311.1) + Sin(t * 329.6) + Sin(t * 466.2) + Sin(t * 155.5)) * env * 0.08f;
            }
        }
        return 0f;
    }
}
