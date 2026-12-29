using Microsoft.Xna.Framework;

namespace Study5.Game.Cameras;

/// <summary>
/// What fighting adds to the follow camera: the shake of a blow. It grows with the square of a trauma value
/// that drains steadily, from smooth noise (Squirrel Eiserloh, "Juicing Your Cameras With Math", GDC 2016).
/// Applied to the view only: neither the follow nor the player's aim feels it.
/// </summary>
public sealed class CombatCamera
{
    private const float TraumaDrain = 1.9f;
    private const float MaxAngle = 0.05f, MaxShift = 0.14f;

    public bool Enabled = true;
    private float _trauma, _time;

    public void AddTrauma(float amount)
    {
        if (Enabled)
            _trauma = MathF.Min(1f, _trauma + amount);
    }

    public void Update(float dt)
    {
        dt = MathF.Min(dt, 1f / 30f);
        _time += dt;
        _trauma = MathF.Max(0f, _trauma - TraumaDrain * dt);
    }

    public Matrix Shake(Matrix view)
    {
        var amount = _trauma * _trauma;
        return view * Matrix.CreateTranslation(MaxShift * amount * Noise(3), MaxShift * amount * Noise(4), 0f)
            * Matrix.CreateRotationY(MaxAngle * amount * Noise(0)) * Matrix.CreateRotationX(MaxAngle * amount * Noise(1))
            * Matrix.CreateRotationZ(MaxAngle * 1.2f * amount * Noise(2));
    }

    /// <summary>Smooth noise, -1 to 1, about 11 swings a second: sines whose rates never line up.</summary>
    private float Noise(int channel)
    {
        var t = _time * 34f + channel * 17.3f;
        return (MathF.Sin(t * 1.13f) + MathF.Sin(t * 1.93f + 1.7f) * 0.7f + MathF.Sin(t * 3.1f + 4.2f) * 0.4f) / 2.1f;
    }
}
