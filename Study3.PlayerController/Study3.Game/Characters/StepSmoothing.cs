using Study3.Game.Cameras;

namespace Study3.Game.Characters;

/// <summary>Step smoothing tuning. Data only.</summary>
public sealed class StepSmoothingSettings
{
    public bool Enabled = true;
    /// <summary>How long the mesh takes to catch the capsule up after a step, seconds.</summary>
    public float Time = 0.05f;
    /// <summary>The furthest the mesh may trail the capsule, metres: a long run of stairs never leaves it behind.</summary>
    public float MaxOffset = 0.5f;
}

/// <summary>How far the drawn character trails its capsule's height after steps: the value at the last two fixed steps.</summary>
public struct StepSmoothingState
{
    public float Previous, Current, Velocity;

    /// <summary>The offset to draw with, between the last two steps as the body's position is.</summary>
    public readonly float At(float alpha) => Previous + (Current - Previous) * alpha;
}

/// <summary>
/// The capsule steps up and down stairs in a single fixed step; drawn as it is, the character pops by the
/// step's height. The mesh is offset to cancel each step's pop and eased back onto the capsule, so it climbs
/// stairs as a smooth rise (Unreal smooths its character mesh toward the capsule after network corrections
/// the same way, an offset decayed over NetworkSimulatedSmoothLocationTime; the Source engine smooths the
/// first-person view up stairs, C_BasePlayer's stair smoothing). Runs in the fixed step, so it is
/// deterministic and interpolated like the body.
/// </summary>
public static class StepSmoothingSystem
{
    public static void Step(ref StepSmoothingState state, float stepOffset, StepSmoothingSettings settings, float dt)
    {
        state.Previous = state.Current;
        if (!settings.Enabled)
        {
            state.Current = 0f;
            state.Velocity = 0f;
            return;
        }
        var offset = Math.Clamp(state.Current - stepOffset, -settings.MaxOffset, settings.MaxOffset);
        state.Current = FollowCameraSystem.SmoothDamp(offset, 0f, ref state.Velocity, settings.Time, dt);
    }
}
