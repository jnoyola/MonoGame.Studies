using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace Study5.Game.Presentation;

public enum Sound : byte { Swing, HeavySwing, Boom, Dodge, Charged }

/// <summary>
/// The moves' sounds, made from noise and sines at load rather than recorded: placeholders. A game would
/// layer recordings.
/// </summary>
public sealed class SoundBank : IDisposable
{
    private const int Rate = 44100;
    private readonly SoundEffect?[] _sounds = new SoundEffect?[Enum.GetValues<Sound>().Length];
    private XorShiftRandom _random = new(5);

    public bool Enabled = true;

    public SoundBank()
    {
        try
        {
            Make(Sound.Swing, 0.2f, (t, n) => Band(n, 900f + 2600f * Bell(t, 0.07f, 0.05f), 0.5f) * Bell(t, 0.08f, 0.045f) * 1.5f);
            Make(Sound.HeavySwing, 0.34f, (t, n) => Band(n, 380f + 1300f * Bell(t, 0.13f, 0.08f), 0.45f) * Bell(t, 0.14f, 0.075f) * 2f);
            Make(Sound.Boom, 1.2f, (t, n) => Sine(t, 80f, 24f, 0.2f) * Decay(t, 0.34f) * 1.6f + Low(n, 260f) * Decay(t, 0.3f) * 3f + Band(n, 1000f, 0.5f) * Decay(t, 0.05f) * 0.8f);
            Make(Sound.Dodge, 0.26f, (t, n) => Band(n, 520f + 1100f * Bell(t, 0.06f, 0.06f), 0.6f) * Bell(t, 0.07f, 0.055f) * 1.4f);
            Make(Sound.Charged, 0.5f, (t, _) => (Sine(t, 1320f) + Sine(t, 1980f) * 0.6f + Sine(t, 2640f) * 0.3f) * Decay(t, 0.14f) * 0.4f);
        }
        catch (NoAudioHardwareException)
        {
            // A machine with no sound device plays silently.
        }
    }

    /// <summary>
    /// Plays a sound at a place, as heard from the camera, never twice alike: repeated samples are what makes
    /// a flurry sound like a machine.
    /// </summary>
    public void Play(Sound sound, Vector3 at, Vector3 ear, Matrix view, float volume = 1f, float pitch = 0f)
    {
        var index = (int)sound;
        if (!Enabled || _sounds[index] is not { } effect)
            return;
        var seen = Vector3.Transform(at, view);
        var pan = MathHelper.Clamp(seen.X / 12f, -0.8f, 0.8f);
        var near = 1f / (1f + MathF.Max(0f, Vector3.Distance(at, ear) - 5f) * 0.09f);
        effect.Play(MathHelper.Clamp(volume * near * 0.7f, 0f, 1f), MathHelper.Clamp(pitch + (_random.NextSingle() - 0.5f) * 0.22f, -1f, 1f), pan);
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
        _sounds[(int)sound] = new SoundEffect(bytes, Rate, AudioChannels.Mono);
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

    private static float Decay(float t, float time) => MathF.Exp(-t / time);
    private static float Bell(float t, float centre, float width) => MathF.Exp(-(t - centre) * (t - centre) / (2f * width * width));

    public void Dispose()
    {
        foreach (var sound in _sounds)
            sound?.Dispose();
    }
}
