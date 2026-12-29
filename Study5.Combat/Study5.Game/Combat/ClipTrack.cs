using Microsoft.Xna.Framework;

namespace Study5.Game.Combat;

/// <summary>
/// An animation clip fitted to an action: which moment of the clip belongs to which moment of the action.
/// The action's timing is tuned for how it plays, and the clip is sped up, slowed or cut to meet it, so its
/// strike lands on the frames that hit (what Unreal's montages do with sections and play rates).
/// </summary>
public sealed class ClipTrack(string name, params (float Action, float Clip)[] marks)
{
    public readonly string Name = name;
    private readonly (float Action, float Clip)[] _marks = marks;

    /// <summary>The first and last moments of the action the clip was fitted to; past them it blends out.</summary>
    public float Start => _marks[0].Action;
    public float End => _marks[^1].Action;

    /// <summary>The clip's time at the action's.</summary>
    public float At(float time)
    {
        if (time <= _marks[0].Action)
            return _marks[0].Clip;
        for (int i = 1; i < _marks.Length; ++i)
        {
            if (time < _marks[i].Action)
                return MathHelper.Lerp(_marks[i - 1].Clip, _marks[i].Clip, (time - _marks[i - 1].Action) / (_marks[i].Action - _marks[i - 1].Action));
        }
        return _marks[^1].Clip;
    }

    /// <summary>How much of the body is the clip's: all of it up to the last mark, then less, and none by the action's end.</summary>
    public float WeightAt(float time, float duration)
        => 1f - WeaponPath.Apply(Ease.InOut, MathHelper.Clamp((time - End) / MathF.Max(duration - End, 1e-4f), 0f, 1f));
}
