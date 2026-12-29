using Microsoft.Xna.Framework;

namespace Study6.Game.Cameras;

/// <summary>A free camera over the world: flown by the player to sculpt, or by itself on a tour.</summary>
public sealed class FlyCamera(TerrainScene scene)
{
    private const float Speed = 22f, FastSpeed = 160f, TourSpeed = 55f;
    /// <summary>Half the tour's width, as a share of the world's.</summary>
    private const float TourReach = 0.27f;

    private float _tour;

    public Vector3 Eye { get; private set; }
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public Matrix View { get; private set; }
    public Vector3 Forward => new(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), MathF.Cos(Yaw) * MathF.Cos(Pitch));

    public void Place(Vector3 eye, float yaw, float pitch)
    {
        (Eye, Yaw, Pitch) = (eye, yaw, pitch);
        LookAlong(Forward);
    }

    /// <param name="look">Degrees turned right and up.</param>
    /// <param name="move">Right, up and ahead, each -1..1.</param>
    public void Fly(Vector2 look, Vector3 move, bool fast, float dt)
    {
        Yaw = MathHelper.WrapAngle(Yaw - MathHelper.ToRadians(look.X));
        Pitch = MathHelper.Clamp(Pitch + MathHelper.ToRadians(look.Y), -1.55f, 1.55f);
        var forward = Forward;
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));
        var eye = Eye + (forward * move.Z + right * move.X + Vector3.Up * move.Y) * (fast ? FastSpeed : Speed) * dt;
        eye.Y = MathF.Max(eye.Y, scene.Ground.Sample(eye.X, eye.Z).Height + 0.4f);
        Eye = eye;
        LookAlong(forward);
    }

    /// <summary>Starts the tour this many seconds in.</summary>
    public void StartTour(float seconds) => _tour = seconds * TourSpeed / (scene.World.Recipe.WorldSize * TourReach);

    /// <summary>A long loop over the world, low and fast: streams everything the study can draw.</summary>
    public void FlyTour(float dt)
    {
        var map = scene.World.Map;
        var reach = map.WorldSize * TourReach;
        _tour += dt * TourSpeed / reach;
        Vector2 At(float t) => new Vector2(MathF.Cos(t), MathF.Sin(t * 2f) * 0.6f) * reach;
        var here = At(_tour);
        var ahead = At(_tour + 0.05f);
        var ground = MathF.Max(0f, MathF.Max(map.HeightAt(here.X, here.Y), map.HeightAt(ahead.X, ahead.Y)));
        var height = Eye.Y + (ground + 22f - Eye.Y) * MathF.Min(1f, dt * 1.2f);
        Eye = new Vector3(here.X, MathF.Max(height, map.HeightAt(here.X, here.Y) + 6f), here.Y);
        LookAlong(Vector3.Normalize(new Vector3(ahead.X - here.X, -14f, ahead.Y - here.Y)));
    }

    private void LookAlong(Vector3 direction) => View = Matrix.CreateLookAt(Eye, Eye + direction, Vector3.Up);
}
