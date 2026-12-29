using Microsoft.Xna.Framework;

namespace Study6.Game.Cameras;

/// <summary>A free camera over the world, flown by the player to sculpt.</summary>
public sealed class FlyCamera(TerrainScene scene)
{
    private const float Speed = 22f, FastSpeed = 160f;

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

    private void LookAlong(Vector3 direction) => View = Matrix.CreateLookAt(Eye, Eye + direction, Vector3.Up);
}
