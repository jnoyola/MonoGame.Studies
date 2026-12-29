using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace Study5.Game.Presentation;

public enum Sound : byte { Swing, HeavySwing, Hit, HeavyHit, Block, Parry, Kill, Boom, Dodge, Slow, Warn, WarnHeavy, Charged, Cast, BoltHit, Spawn, Clear, Empty }

/// <summary>
/// The fight's sounds, made from noise and sines at load rather than recorded: placeholders, but a blow
/// without its sound can't be judged. A game would layer recordings of each part a blow has (the swing, the
/// contact, the body, the metal's ring) as these do in miniature.
/// </summary>
public sealed class SoundBank : IDisposable
{
    private const int Rate = 44100;
    /// <summary>How many of one sound can ring at once; the oldest gives way.</summary>
    private const int Voices = 4;
    private readonly SoundEffect?[] _sounds = new SoundEffect?[Enum.GetValues<Sound>().Length];
    // Made once: SoundEffect.Play allocates a little every time.
    private readonly SoundEffectInstance?[] _voices = new SoundEffectInstance?[Enum.GetValues<Sound>().Length * Voices];
    private readonly int[] _nextVoice = new int[Enum.GetValues<Sound>().Length];
    private readonly float[] _lastPlayed = new float[Enum.GetValues<Sound>().Length];
    private XorShiftRandom _random = new(5);
    private float _time;

    public bool Enabled = true;

    public SoundBank()
    {
        try
        {
            Make(Sound.Swing, 0.2f, (t, n) => Band(n, 900f + 2600f * Bell(t, 0.07f, 0.05f), 0.5f) * Bell(t, 0.08f, 0.045f) * 1.5f);
            Make(Sound.HeavySwing, 0.34f, (t, n) => Band(n, 380f + 1300f * Bell(t, 0.13f, 0.08f), 0.45f) * Bell(t, 0.14f, 0.075f) * 2f);
            Make(Sound.Hit, 0.26f, (t, n) => Sine(t, 150f, 55f, 0.05f) * Decay(t, 0.055f) + Band(n, 2400f, 0.7f) * Decay(t, 0.018f) * 1.3f + Low(n, 700f) * Decay(t, 0.05f) * 1.4f);
            Make(Sound.HeavyHit, 0.6f, (t, n) => Sine(t, 130f, 34f, 0.09f) * Decay(t, 0.15f) * 1.3f + Band(n, 1700f, 0.6f) * Decay(t, 0.03f) * 1.5f + Low(n, 420f) * Decay(t, 0.11f) * 2.2f);
            Make(Sound.Block, 0.35f, (t, n) => Metal(t, 640f, 0.09f) * 0.7f + Band(n, 3200f, 0.6f) * Decay(t, 0.015f) + Sine(t, 180f, 90f, 0.04f) * Decay(t, 0.04f) * 0.6f);
            Make(Sound.Parry, 1.1f, (t, n) => Metal(t, 1180f, 0.32f) * 0.8f + Metal(t, 1770f, 0.2f) * 0.35f + Band(n, 5200f, 0.6f) * Decay(t, 0.012f) * 1.3f + Sine(t, 220f, 60f, 0.05f) * Decay(t, 0.06f) * 0.8f);
            Make(Sound.Kill, 0.8f, (t, n) => Sine(t, 110f, 28f, 0.14f) * Decay(t, 0.24f) * 1.4f + Low(n, 900f) * Decay(t, 0.09f) * 1.9f + Band(n, 1400f, 0.5f) * Decay(t, 0.05f));
            Make(Sound.Boom, 1.2f, (t, n) => Sine(t, 80f, 24f, 0.2f) * Decay(t, 0.34f) * 1.6f + Low(n, 260f) * Decay(t, 0.3f) * 3f + Band(n, 1000f, 0.5f) * Decay(t, 0.05f) * 0.8f);
            Make(Sound.Dodge, 0.26f, (t, n) => Band(n, 520f + 1100f * Bell(t, 0.06f, 0.06f), 0.6f) * Bell(t, 0.07f, 0.055f) * 1.4f);
            Make(Sound.Slow, 1.2f, (t, n) => Sine(t, 720f, 90f, 0.3f) * Decay(t, 0.4f) * 0.5f + Low(n, 320f) * Bell(t, 0.15f, 0.2f) * 1.6f);
            Make(Sound.Warn, 0.4f, (t, _) => (Sine(t, 1980f) + Sine(t, 2970f) * 0.5f) * Decay(t, 0.09f) * Rise(t, 0.004f) * 0.4f);
            Make(Sound.WarnHeavy, 0.6f, (t, _) => (Sine(t, 392f) + Sine(t, 415f) * 0.8f + Sine(t, 1180f) * 0.3f) * Decay(t, 0.2f) * Rise(t, 0.01f) * 0.5f);
            Make(Sound.Charged, 0.5f, (t, _) => (Sine(t, 1320f) + Sine(t, 1980f) * 0.6f + Sine(t, 2640f) * 0.3f) * Decay(t, 0.14f) * 0.4f);
            Make(Sound.Cast, 0.5f, (t, n) => Sine(t, 300f, 1500f, 0.12f) * Decay(t, 0.1f) * 0.5f + Band(n, 2600f, 0.5f) * Bell(t, 0.05f, 0.05f) * 0.9f);
            Make(Sound.BoltHit, 0.6f, (t, n) => Sine(t, 900f, 80f, 0.06f) * Decay(t, 0.11f) * 0.8f + Low(n, 1500f) * Decay(t, 0.08f) * 1.6f);
            Make(Sound.Spawn, 0.7f, (t, n) => Sine(t, 90f, 260f, 0.4f) * Bell(t, 0.3f, 0.16f) * 0.5f + Low(n, 500f) * Bell(t, 0.3f, 0.14f));
            Make(Sound.Clear, 1.6f, (t, _) => (Chime(t, 0f, 523f) + Chime(t, 0.11f, 659f) + Chime(t, 0.22f, 784f) + Chime(t, 0.36f, 1047f)) * 0.3f);
            Make(Sound.Empty, 0.18f, (t, _) => (Sine(t, 210f) + Sine(t, 157f)) * Decay(t, 0.05f) * 0.4f);
        }
        catch (NoAudioHardwareException)
        {
            // A machine with no sound device plays silently.
        }
    }

    public void Update(float dt) => _time += dt;

    /// <summary>
    /// Plays a sound at a place, as heard from the camera, never twice alike: repeated samples are what makes
    /// a flurry sound like a machine.
    /// </summary>
    public void Play(Sound sound, Vector3 at, Vector3 ear, Matrix view, float volume = 1f, float pitch = 0f)
    {
        var index = (int)sound;
        // Several victims of one swing sound once, not stacked into a crack.
        if (!Enabled || _voices[index * Voices + _nextVoice[index]] is not { } voice || _time - _lastPlayed[index] < 0.035f)
            return;
        _lastPlayed[index] = _time;
        var seen = Vector3.Transform(at, view);
        var pan = MathHelper.Clamp(seen.X / 12f, -0.8f, 0.8f);
        var near = 1f / (1f + MathF.Max(0f, Vector3.Distance(at, ear) - 5f) * 0.09f);
        _nextVoice[index] = (_nextVoice[index] + 1) % Voices;
        voice.Stop();
        voice.Volume = MathHelper.Clamp(volume * near * 0.7f, 0f, 1f);
        voice.Pitch = MathHelper.Clamp(pitch + (_random.NextSingle() - 0.5f) * 0.22f, -1f, 1f);
        voice.Pan = pan;
        voice.Play();
    }

    // ------------------------------------------------------------ Synthesis

    private float _low, _band, _bandLow;

    private void Make(Sound sound, float seconds, Func<float, float, float> wave)
    {
        var count = (int)(seconds * Rate);
        var samples = new float[count];
        var noise = new XorShiftRandom((int)sound + 1);
        _low = _band = _bandLow = 0f;
        var peak = 0f;
        for (int i = 0; i < count; ++i)
        {
            var t = i / (float)Rate;
            var ending = MathF.Min(1f, (count - i) / (0.01f * Rate));
            // Soft clipping: rounds the peaks and thickens the body, as tape does.
            samples[i] = MathF.Tanh(wave(t, noise.NextSingle() * 2f - 1f) * 1.6f) * ending;
            peak = MathF.Max(peak, MathF.Abs(samples[i]));
        }
        var bytes = new byte[count * 2];
        for (int i = 0; i < count; ++i)
        {
            var value = (short)(samples[i] / MathF.Max(peak, 0.2f) * 30000f);
            bytes[i * 2] = (byte)value;
            bytes[i * 2 + 1] = (byte)(value >> 8);
        }
        var effect = new SoundEffect(bytes, Rate, AudioChannels.Mono);
        _sounds[(int)sound] = effect;
        for (int i = 0; i < Voices; ++i)
            _voices[(int)sound * Voices + i] = effect.CreateInstance();
    }

    /// <summary>A state variable filter's band output (Chamberlin). One per sound, with <see cref="Low"/> kept apart.</summary>
    private float Band(float noise, float frequency, float width)
    {
        var f = 2f * MathF.Sin(MathF.PI * MathF.Min(frequency, Rate / 7f) / Rate);
        _bandLow += f * _band;
        _band += f * (noise - _bandLow - width * _band);
        return _band;
    }

    private float Low(float noise, float frequency) => _low += (noise - _low) * (1f - MathF.Exp(-MathHelper.TwoPi * frequency / Rate));

    private static float Sine(float t, float frequency) => MathF.Sin(MathHelper.TwoPi * frequency * t);

    /// <summary>A tone gliding from one pitch to another: the drop is what makes a thump.</summary>
    private static float Sine(float t, float from, float to, float glide)
        => MathF.Sin(MathHelper.TwoPi * (to * t + (from - to) * glide * (1f - MathF.Exp(-t / glide))));

    /// <summary>Struck metal: partials that share no common pitch, the high ones dying first.</summary>
    private static float Metal(float t, float pitch, float ring)
        => Sine(t, pitch) * Decay(t, ring) + Sine(t, pitch * 1.51f) * Decay(t, ring * 0.8f) * 0.7f + Sine(t, pitch * 2.37f) * Decay(t, ring * 0.6f) * 0.6f
            + Sine(t, pitch * 3.76f) * Decay(t, ring * 0.35f) * 0.5f;

    private static float Chime(float t, float start, float pitch) => t < start ? 0f : (Sine(t - start, pitch) + Sine(t - start, pitch * 2f) * 0.3f) * Decay(t - start, 0.35f);
    private static float Decay(float t, float time) => MathF.Exp(-t / time);
    private static float Rise(float t, float time) => MathF.Min(1f, t / time);
    private static float Bell(float t, float centre, float width) => MathF.Exp(-(t - centre) * (t - centre) / (2f * width * width));

    public void Dispose()
    {
        foreach (var voice in _voices)
            voice?.Dispose();
        foreach (var sound in _sounds)
            sound?.Dispose();
    }
}
