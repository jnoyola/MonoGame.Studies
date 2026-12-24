using Microsoft.Xna.Framework;
using Study3.Game.Physics;

namespace Study3.Game.Cameras;

/// <summary>
/// Updates follow cameras once a rendered frame, at the display's rate: the player's look first, applied
/// directly (no smoothing between the hand and the view), then the pivot following the character, the
/// arm against walls, and the view. Keeps nothing between frames; all state is the <see cref="FollowCamera"/>.
/// </summary>
public sealed class FollowCameraSystem(CollisionWorld world)
{
    /// <summary>
    /// Turns the camera by the player's look: a stick's deflection (-1..1, scaled by the stick speeds in
    /// degrees per second, with ramp-up at the edge) plus the mouse's movement (degrees, applied as is).
    /// </summary>
    public void Look(ref FollowCamera camera, Vector2 stick, Vector2 mouseDegrees, FollowCameraSettings settings, float dt)
    {
        var looking = stick != Vector2.Zero || mouseDegrees != Vector2.Zero;
        camera.TimeSinceLook = looking ? 0f : camera.TimeSinceLook + dt;
        camera.StickEdgeTime = stick.Length() >= settings.StickEdge ? camera.StickEdgeTime + dt : 0f;
        var ramp = 1f + (settings.StickRampMultiplier - 1f)
            * MathHelper.Clamp((camera.StickEdgeTime - settings.StickRampDelay) / settings.StickRampTime, 0f, 1f);

        var yawDegrees = stick.X * settings.StickYawSpeed * ramp * dt + mouseDegrees.X;
        var pitchDegrees = stick.Y * settings.StickYawSpeed * settings.StickPitchRatio * dt + mouseDegrees.Y;
        // Right turns clockwise seen from above (yaw down); up looks up (pitch down).
        camera.Yaw = MathHelper.WrapAngle(camera.Yaw - MathHelper.ToRadians(yawDegrees));
        camera.Pitch = MathHelper.Clamp(camera.Pitch - MathHelper.ToRadians(pitchDegrees),
            MathHelper.ToRadians(settings.MinPitchDegrees), MathHelper.ToRadians(settings.MaxPitchDegrees));
    }

    public void Follow(ref FollowCamera camera, in FollowTarget target, FollowCameraSettings settings, float dt)
    {
        var desired = target.Position + Vector3.Up * settings.PivotHeight;
        if (!camera.Placed)
        {
            camera.Pivot = desired;
            camera.Arm = settings.ArmLength;
            camera.Placed = true;
        }

        // Lead the motion a little.
        var horizontalVelocity = new Vector3(target.Velocity.X, 0f, target.Velocity.Z);
        var ahead = horizontalVelocity * settings.LookAheadTime;
        if (ahead.LengthSquared() > settings.LookAheadMax * settings.LookAheadMax)
            ahead = Vector3.Normalize(ahead) * settings.LookAheadMax;
        camera.LookAhead = SmoothDamp(camera.LookAhead, ahead, ref camera.LookAheadVelocity, settings.LookAheadDamping, dt);

        // Across the ground: tight.
        var goal = desired + camera.LookAhead;
        camera.Pivot.X = SmoothDamp(camera.Pivot.X, goal.X, ref camera.PivotVelocity.X, settings.HorizontalDamping, dt);
        camera.Pivot.Z = SmoothDamp(camera.Pivot.Z, goal.Z, ref camera.PivotVelocity.Z, settings.HorizontalDamping, dt);

        // Height: smoothed on the ground; in the air held at the take-off height unless the character rises
        // well above it or drops below it.
        var goalY = desired.Y;
        var damping = settings.GroundVerticalDamping;
        if (settings.HoldHeightInAir && !target.IsGrounded)
        {
            var takeOff = target.LastGroundHeight + settings.PivotHeight;
            if (goalY > takeOff + settings.AirRiseWindow)
                goalY -= settings.AirRiseWindow;
            else if (goalY >= takeOff)
                goalY = takeOff;
            damping = settings.AirVerticalDamping;
        }
        camera.Pivot.Y = SmoothDamp(camera.Pivot.Y, goalY, ref camera.PivotVelocity.Y, damping, dt);
        camera.Pivot.Y = MathHelper.Clamp(camera.Pivot.Y, goalY - settings.MaxVerticalLag, goalY + settings.MaxVerticalLag);

        // Turn toward behind a character moving sideways, once the player has left the look alone: in
        // proportion to the rate the character circles the camera, so it eases off as the camera comes round.
        if (settings.AutoFollow && camera.TimeSinceLook > settings.AutoFollowDelay)
        {
            var forward = new Vector3(MathF.Sin(camera.Yaw), 0f, MathF.Cos(camera.Yaw));
            var right = Vector3.Cross(forward, Vector3.Up);
            var sideways = Vector3.Dot(horizontalVelocity, right);
            camera.Yaw = MathHelper.WrapAngle(camera.Yaw - sideways / settings.ArmLength * settings.AutoFollowStrength * dt);
        }

        // The smoothed pivot lags and leads the character's own, and that offset can reach into a wall the
        // character slides along: it is collided first, from the character's pivot (Cinemachine's
        // ThirdPersonFollow resolves its rig the same way, root to shoulder to hand to camera).
        var origin = desired;
        var lookAt = camera.Pivot;
        var offset = camera.Pivot - origin;
        if (offset.LengthSquared() > 1e-8f && world.SweepSphere(origin, settings.ProbeRadius, offset, 0.01f, out var offsetHit))
            lookAt = origin + offset * offsetHit.Fraction;

        // The arm: from the pivot back along the view. Walls are probed from the character's own pivot, not
        // the smoothed one, which can lag into geometry (Unreal's spring arm probes from its unlagged
        // origin): a hit shortens the arm at once, and it lengthens again smoothly.
        var cosPitch = MathF.Cos(camera.Pitch);
        var back = new Vector3(-MathF.Sin(camera.Yaw) * cosPitch, MathF.Sin(camera.Pitch), -MathF.Cos(camera.Yaw) * cosPitch);
        var probe = lookAt + back * settings.ArmLength - origin;
        var reach = probe.Length();
        var direction = reach > 1e-4f ? probe / reach : back;
        var allowed = reach;
        if (world.SweepSphere(origin, settings.ProbeRadius, probe, 0.01f, out var hit))
            allowed = MathF.Max(settings.MinArmLength, hit.Fraction * reach);
        if (allowed < camera.Arm)
        {
            camera.Arm = allowed;
            camera.ArmVelocity = 0f;
        }
        else
            camera.Arm = SmoothDamp(camera.Arm, allowed, ref camera.ArmVelocity, settings.ArmReturnTime, dt);

        camera.Target = lookAt;
        camera.Position = origin + direction * camera.Arm;
        camera.View = Matrix.CreateLookAt(camera.Position, camera.Target, Vector3.Up);
    }

    /// <summary>
    /// Critically damped smoothing toward a moving goal, framerate independent (Lowe, "Critically Damped
    /// Ease-In/Ease-Out Smoothing", Game Programming Gems 4; Unity's SmoothDamp).
    /// </summary>
    public static float SmoothDamp(float current, float goal, ref float velocity, float smoothTime, float dt)
    {
        smoothTime = MathF.Max(1e-4f, smoothTime);
        var omega = 2f / smoothTime;
        var x = omega * dt;
        var decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = current - goal;
        var temp = (velocity + omega * change) * dt;
        velocity = (velocity - omega * temp) * decay;
        return goal + (change + temp) * decay;
    }

    public static Vector3 SmoothDamp(Vector3 current, Vector3 goal, ref Vector3 velocity, float smoothTime, float dt) => new(
        SmoothDamp(current.X, goal.X, ref velocity.X, smoothTime, dt),
        SmoothDamp(current.Y, goal.Y, ref velocity.Y, smoothTime, dt),
        SmoothDamp(current.Z, goal.Z, ref velocity.Z, smoothTime, dt));
}
