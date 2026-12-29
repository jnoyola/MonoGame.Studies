using Microsoft.Xna.Framework;
using Study6.Game.Physics;

namespace Study6.Game.Characters;

/// <summary>
/// Moves kinematic characters through the <see cref="CollisionWorld"/>, one fixed step at a time:
/// velocity from the command (accelerate, brake, turn), jumping, gravity, then collide-and-slide along
/// what the capsule meets, stepping up ledges and staying stuck to the ground while walking. This is the
/// model of Unreal's CharacterMovementComponent and Unity's CharacterController (a capsule swept and
/// slid, not simulated as a rigid body), with the slide's plane handling from Quake's PM_SlideMove.
/// Keeps nothing between steps; all state is the <see cref="CharacterBody"/>.
/// </summary>
public sealed class CharacterMovementSystem(CollisionWorld world)
{
    private const int MaxSlides = 4;
    // A contact counts as floor only if its normal is at least this upward too: the rounded bottom on a
    // ledge's edge stands until the edge is almost at its side (cf. Unreal's edge tolerance).
    private const float MinFloorContactNormalY = 0.2f;

    public void Step(ref CharacterBody body, in CharacterCommand command, CharacterSettings settings, float dt)
    {
        body.Landed = false;
        body.StepOffset = 0f;
        ResolvePenetration(ref body, settings);

        if (command.JumpPressed)
            body.JumpBufferTimer = settings.JumpBufferTime + dt;   // at least this step, even with no buffering

        // Velocity on the ground plane.
        var wish = new Vector3(command.Move.X, 0f, command.Move.Y);
        var wishAmount = MathF.Min(1f, wish.Length());
        var wishDirection = wishAmount > 1e-4f ? wish / wish.Length() : Vector3.Zero;
        var maxSpeed = command.Sprint ? settings.SprintSpeed : command.Walk ? settings.WalkSpeed : settings.RunSpeed;
        var horizontal = new Vector3(body.Velocity.X, 0f, body.Velocity.Z);
        if (body.IsGrounded)
            GroundVelocity(ref horizontal, wishDirection, maxSpeed * wishAmount, settings, dt);
        else
            AirVelocity(ref horizontal, wishDirection, maxSpeed * wishAmount, settings, dt);

        // Jump: pressed recently (buffered), and on the ground or just off it (coyote time).
        var vertical = body.IsGrounded ? 0f : body.Velocity.Y;
        if (body.JumpBufferTimer > 0f && (body.IsGrounded || body.CoyoteTimer > 0f) && !body.IsJumping)
        {
            vertical = settings.JumpSpeed;
            body.IsGrounded = false;
            body.IsJumping = true;
            body.CoyoteTimer = 0f;
            body.JumpBufferTimer = 0f;
        }

        // Gravity: the jump's own on the way up, heavier with the button released, heavier still falling.
        if (!body.IsGrounded)
        {
            var gravity = settings.Gravity;
            if (vertical > 0f && body.IsJumping && !command.JumpHeld)
                gravity *= settings.JumpReleaseGravityMultiplier;
            else if (vertical <= 0f)
            {
                gravity *= settings.FallGravityMultiplier;
                body.IsJumping = false;
            }
            vertical = MathF.Max(vertical - gravity * dt, -settings.TerminalFallSpeed);
        }
        // Ledges are measured from the ground below, however high a jump is: slopes that can be walked can be
        // jumped down. One already past an edge, thrown or put there, is left to fall.
        const float farBelow = 100f;
        var start = body.Position;
        var lowest = 0f;
        var guarded = !settings.CanWalkOffLedges && GroundUnder(start, start.Y - farBelow, settings, out var under)
            && IsSafe(start, lowest = under.Point.Y - settings.MaxLedgeDrop, settings);
        if (guarded)
            horizontal = KeepFromLedge(start, horizontal, lowest, settings, dt);
        body.Velocity = horizontal + Vector3.Up * vertical;

        // Move: along the ground while walking (same horizontal speed up and down slopes), freely in the air.
        var delta = body.IsGrounded ? AlongGround(horizontal * dt, body.GroundNormal) : body.Velocity * dt;
        SlideMove(ref body, delta, settings);
        var perched = false;
        if (guarded && !IsSafe(body.Position, lowest, settings))
        {
            // Something it slid along turned it over the edge: straight up or down, then, and at rest on what it
            // meets there, even if too steep to stand on.
            body.Position = start;
            var fall = Vector3.Up * (body.IsGrounded ? 0f : vertical * dt);
            var met = Sweep(start, fall, settings, out var hit);
            body.Position += met ? fall * hit.Fraction : fall;
            body.Velocity = met ? Vector3.Zero : Vector3.Up * vertical;
            perched = body.IsGrounded || (met && vertical <= 0f);
        }
        UpdateGround(ref body, settings);
        if (perched && !body.IsGrounded)
            Land(ref body, Vector3.Up);
        UpdateFacing(ref body, wishDirection, settings, dt);

        if (body.IsGrounded)
        {
            body.CoyoteTimer = settings.CoyoteTime;
            body.LastGroundHeight = body.Position.Y;
        }
        else
            body.CoyoteTimer -= dt;
        body.JumpBufferTimer -= dt;
    }

    /// <summary>
    /// A step afloat: steers with a swimmer's slow start and stop, and bobs to where the body floats, its
    /// weight carried by the water it displaces (Unreal's Swimming mode with Buoyancy near 1). Land under
    /// the feet ends it: the caller goes back to <see cref="Step"/> where it is shallow enough to stand.
    /// </summary>
    /// <param name="floatHeight">Height of the feet when floating at rest.</param>
    /// <param name="rise">How fast the water under it is rising, metres per second.</param>
    public void Swim(ref CharacterBody body, in CharacterCommand command, CharacterSettings settings, float floatHeight, float rise, float dt)
    {
        body.Landed = false;
        body.StepOffset = 0f;
        ResolvePenetration(ref body, settings);
        var wish = new Vector3(command.Move.X, 0f, command.Move.Y);
        var amount = MathF.Min(1f, wish.Length());
        var direction = amount > 1e-4f ? Vector3.Normalize(wish) : Vector3.Zero;
        var speed = (command.Sprint ? settings.SwimSpeed * 1.5f : settings.SwimSpeed) * amount;

        var drag = 1f - MathF.Exp(-settings.WaterDrag * dt);
        var velocity = body.Velocity;
        velocity.X += (direction.X * speed - velocity.X) * drag;
        velocity.Z += (direction.Z * speed - velocity.Z) * drag;
        // A damped spring toward floating, carried by the wave; from a dive it takes a moment to come back up.
        velocity.Y += ((floatHeight - body.Position.Y) * settings.Buoyancy - (velocity.Y - rise) * 5f) * dt;
        velocity.Y = Math.Clamp(velocity.Y, -9f, 4f);
        body.IsGrounded = false;
        body.IsJumping = false;
        body.CoyoteTimer = 0f;
        body.JumpBufferTimer = 0f;
        if (command.JumpPressed && body.Position.Y > floatHeight - 0.4f)
        {
            velocity.Y = settings.JumpSpeed * 0.85f;   // up and out, onto a bank
            body.IsJumping = true;
        }
        body.Velocity = velocity;
        body.LastGroundHeight = floatHeight;
        SlideMove(ref body, velocity * dt, settings);
        UpdateFacing(ref body, direction, settings, dt);
    }

    /// <summary>
    /// Unreal's CalcVelocity: friction turns the velocity toward the input without losing speed, then it
    /// accelerates to the target speed, or brakes when there is no input or it is over speed.
    /// </summary>
    private static void GroundVelocity(ref Vector3 velocity, Vector3 direction, float targetSpeed, CharacterSettings settings, float dt)
    {
        var speed = velocity.Length();
        if (targetSpeed <= 0f)
        {
            velocity = speed > 0f ? velocity * (MathF.Max(0f, speed - settings.GroundBraking * dt) / speed) : Vector3.Zero;
            return;
        }
        velocity -= (velocity - direction * speed) * MathF.Min(dt * settings.GroundFriction, 1f);
        speed = velocity.Length();
        if (speed < targetSpeed)
        {
            velocity += direction * (settings.GroundAcceleration * dt);
            var newSpeed = velocity.Length();
            if (newSpeed > targetSpeed)
                velocity *= targetSpeed / newSpeed;
        }
        else if (speed > 0f)
        {
            velocity *= MathF.Max(targetSpeed, speed - settings.GroundBraking * dt) / speed;
        }
    }

    /// <summary>
    /// In the air the input steers with a fraction of the ground acceleration and never adds speed past the
    /// greater of the target and the take-off speed, so a sprint jump keeps its momentum.
    /// </summary>
    private static void AirVelocity(ref Vector3 velocity, Vector3 direction, float targetSpeed, CharacterSettings settings, float dt)
    {
        var speed = velocity.Length();
        if (targetSpeed <= 0f)
        {
            velocity = speed > 0f ? velocity * (MathF.Max(0f, speed - settings.AirBraking * dt) / speed) : Vector3.Zero;
            return;
        }
        velocity += direction * (settings.GroundAcceleration * settings.AirControl * dt);
        var limit = MathF.Max(speed, targetSpeed);
        var newSpeed = velocity.Length();
        if (newSpeed > limit)
            velocity *= limit / newSpeed;
    }

    /// <summary>A horizontal move tilted onto the ground plane, keeping its horizontal length.</summary>
    private static Vector3 AlongGround(Vector3 horizontal, Vector3 groundNormal)
    {
        if (groundNormal.Y <= 1e-3f)
            return horizontal;
        horizontal.Y = -(groundNormal.X * horizontal.X + groundNormal.Z * horizontal.Z) / groundNormal.Y;
        return horizontal;
    }

    /// <summary>
    /// The velocity that stays on safe ground: as asked, or turned along the edge by the least it takes, or
    /// none. Works in the air too, so an edge can't be jumped off.
    /// </summary>
    /// <param name="lowest">The lowest ground that is safe from here.</param>
    private Vector3 KeepFromLedge(Vector3 position, Vector3 velocity, float lowest, CharacterSettings settings, float dt)
    {
        var speed = velocity.Length();
        if (speed < 1e-3f)
            return velocity;
        var direction = velocity / speed;
        // Looks a little ahead, for time to turn along the edge.
        var ahead = MathF.Max(speed * dt, 0.05f);
        if (IsSafe(position + direction * ahead, lowest, settings))
            return velocity;
        const float step = MathF.PI / 8f;
        for (int i = 1; i <= 4; ++i)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float safe = i * step, fails = safe - step;
                if (!IsSafe(position + Turned(direction, safe * side) * ahead, lowest, settings))
                    continue;
                // Between the last angle that failed and this one, or it would zigzag along the edge.
                for (int k = 0; k < 5; ++k)
                {
                    var middle = (safe + fails) * 0.5f;
                    if (IsSafe(position + Turned(direction, middle * side) * ahead, lowest, settings))
                        safe = middle;
                    else
                        fails = middle;
                }
                return Turned(direction, safe * side) * (speed * MathF.Max(0f, MathF.Cos(safe)));
            }
        }
        return Vector3.Zero;
    }

    private static Vector3 Turned(Vector3 direction, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector3(direction.X * cos - direction.Z * sin, 0f, direction.X * sin + direction.Z * cos);
    }

    private bool GroundUnder(Vector3 at, float lowest, CharacterSettings settings, out RayHit ground)
    {
        var from = at + Vector3.Up * (settings.Radius + settings.StepHeight);
        return world.Raycast(from, Vector3.Down, MathF.Max(0.1f, from.Y - lowest), out ground);
    }

    /// <summary>
    /// Whether the ground under a place is safe: floor to stand on, or a bank so low that sliding down it ends
    /// on floor still above <paramref name="lowest"/>.
    /// </summary>
    private bool IsSafe(Vector3 at, float lowest, CharacterSettings settings)
    {
        for (int i = 0; i < 5; ++i)
        {
            if (!GroundUnder(at, lowest, settings, out var ground))
                return false;
            if (ground.Normal.Y >= settings.MinFloorNormalY)
                return true;
            // Too steep to stand on: down it, as a body on it would slide, and no further than is safe from its top.
            if (i == 0)
                lowest = MathF.Max(lowest, ground.Point.Y - settings.MaxLedgeDrop);
            var down = new Vector3(ground.Normal.X, 0f, ground.Normal.Z);
            if (down.LengthSquared() < 1e-6f)
                return false;
            at += Vector3.Normalize(down) * 0.4f;
        }
        return false;
    }

    private void SlideMove(ref CharacterBody body, Vector3 delta, CharacterSettings settings)
    {
        var previousNormal = Vector3.Zero;
        var minFloor = settings.MinFloorNormalY;
        for (int slide = 0; slide < MaxSlides; ++slide)
        {
            if (delta.LengthSquared() < 1e-10f)
                return;
            if (!Sweep(body.Position, delta, settings, out var hit))
            {
                body.Position += delta;
                return;
            }
            body.Position += delta * hit.Fraction;
            var remaining = delta * (1f - hit.Fraction);
            var isFloor = IsFloor(in hit, minFloor);

            if (!body.IsGrounded && isFloor && delta.Y < 0f)
            {
                // Landed: carry on along the ground with what's left of the horizontal move.
                Land(ref body, hit.FaceNormal);
                delta = AlongGround(new Vector3(remaining.X, 0f, remaining.Z), hit.FaceNormal);
                previousNormal = Vector3.Zero;
                continue;
            }

            var normal = hit.Normal;
            if (body.IsGrounded && !isFloor)
            {
                // A low enough edge is stepped onto. The step up always moves across a minimum distance, so
                // failing means a wall (or no floor beyond), and the velocity into it is cut below.
                var low = hit.Point.Y - body.Position.Y <= settings.StepHeight;
                if (low && TryStepUp(ref body, remaining, hit.Normal, settings))
                    return;
                // A wall while walking: slide along it horizontally, never up it.
                var flat = new Vector3(normal.X, 0f, normal.Z);
                if (flat.LengthSquared() > 1e-6f)
                    normal = Vector3.Normalize(flat);
            }

            if (normal.Y < -0.3f && body.Velocity.Y > 0f)
            {
                body.Velocity.Y = 0f;   // head hit a ceiling
                body.IsJumping = false;
            }

            var projected = remaining - normal * Vector3.Dot(remaining, normal);
            var steepInAir = !body.IsGrounded && !isFloor;
            if (steepInAir)
                projected = LimitRise(projected, remaining.Y);
            if (previousNormal != Vector3.Zero && Vector3.Dot(projected, previousNormal) < 0f)
            {
                // Into the first plane again: slide along the crease between the two.
                var crease = Vector3.Cross(previousNormal, normal);
                // The velocity too (Quake's PM_SlideMove): cut by each wall alone it still pushes into the other,
                // and a character wedged in a corner would keep running on the spot.
                if (crease.LengthSquared() > 1e-8f)
                {
                    crease.Normalize();
                    projected = crease * Vector3.Dot(remaining, crease);
                    if (!(body.IsGrounded && isFloor))
                        body.Velocity = crease * Vector3.Dot(body.Velocity, crease);
                }
                else
                {
                    projected = Vector3.Zero;
                    if (!(body.IsGrounded && isFloor))
                        body.Velocity = Vector3.Zero;
                }
            }
            // Walking on a floor keeps the velocity; anything else blocking the move cuts the velocity into it.
            if (!(body.IsGrounded && isFloor))
            {
                var before = body.Velocity;
                body.Velocity -= normal * MathF.Min(Vector3.Dot(body.Velocity, normal), 0f);
                if (steepInAir)
                    body.Velocity = LimitRise(body.Velocity, before.Y);
            }
            previousNormal = normal;
            delta = projected;
        }
    }

    /// <summary>
    /// Unreal's HandleSlopeBoosting: sliding along a steep surface in the air may not rise more than the
    /// move itself did, or a jump into a steep slope would run up it. Scales the whole vector when it was
    /// rising (keeping its direction), flattens it when it wasn't.
    /// </summary>
    private static Vector3 LimitRise(Vector3 slid, float intendedRise)
    {
        if (slid.Y <= MathF.Max(intendedRise, 0f) + 1e-6f)
            return slid;
        if (intendedRise > 0f)
            return slid * (intendedRise / slid.Y);
        slid.Y = 0f;
        return slid;
    }

    /// <summary>
    /// Unreal's StepUp: up by the step height, across, then down; kept only if it lands on floor higher than
    /// it started. Otherwise the ledge was a wall. The move across is at least a few centimetres, so the
    /// rounded bottom gets over the edge far enough to stand on it even when little of the step's move
    /// was left (Philippe St-Amand's Kinematic Character Controller probes steps the same way).
    /// </summary>
    private bool TryStepUp(ref CharacterBody body, Vector3 remaining, Vector3 wallNormal, CharacterSettings settings)
    {
        const float minAcross = 0.04f;
        var across = new Vector3(remaining.X, 0f, remaining.Z);
        var length = across.Length();
        if (length < 1e-5f)
        {
            across = -new Vector3(wallNormal.X, 0f, wallNormal.Z);
            if (across.LengthSquared() < 1e-8f)
                return false;
            across.Normalize();
            length = 0f;
        }
        else
            across /= length;
        across *= MathF.Max(length, minAcross);
        var start = body.Position;
        var position = start;

        var up = Vector3.Up * settings.StepHeight;
        position += Sweep(position, up, settings, out var upHit) ? up * upHit.Fraction : up;
        var climbed = position.Y - start.Y;
        if (climbed < settings.Skin)
            return false;

        if (Sweep(position, across, settings, out var acrossHit))
        {
            if (acrossHit.Fraction < 1e-3f)
                return false;
            position += across * acrossHit.Fraction;
        }
        else
            position += across;

        var down = Vector3.Down * (climbed + settings.Skin * 2f);
        if (!Sweep(position, down, settings, out var downHit) || !IsFloor(in downHit, settings.MinFloorNormalY))
            return false;
        position += down * downHit.Fraction;
        if (position.Y <= start.Y + settings.Skin)
            return false;

        body.StepOffset += position.Y - start.Y;
        body.Position = position;
        body.GroundNormal = downHit.FaceNormal;
        return true;
    }

    /// <summary>
    /// Walking: stays on the ground within the snap distance (down stairs and slopes), or walks off it.
    /// In the air: lands on floor the capsule rests on.
    /// </summary>
    private void UpdateGround(ref CharacterBody body, CharacterSettings settings)
    {
        if (body.IsJumping && body.Velocity.Y > 0f)
        {
            body.IsGrounded = false;
            return;
        }
        var reach = body.IsGrounded ? settings.GroundSnapDistance : settings.Skin * 2f;
        var down = Vector3.Down * reach;
        if (Sweep(body.Position, down, settings, out var hit) && IsFloor(in hit, settings.MinFloorNormalY))
        {
            var walking = body.IsGrounded;
            var before = body.Position.Y;
            body.Position += down * hit.Fraction;
            if (!body.IsGrounded)
                Land(ref body, hit.FaceNormal);
            body.GroundNormal = hit.FaceNormal;
            SettleOnFloor(ref body, settings);
            // Snapping down a step or settling onto an edge while walking is stepping, not falling.
            if (walking)
                body.StepOffset += body.Position.Y - before;
            return;
        }
        if (!body.IsGrounded && Touching(body.Position, settings, out var below) && IsFloor(in below, settings.MinFloorNormalY) && body.Velocity.Y <= 0f)
        {
            Land(ref body, below.FaceNormal);
            SettleOnFloor(ref body, settings);
            return;
        }
        body.IsGrounded = false;
    }

    /// <summary>
    /// Standing on an edge, the rounded bottom rests on the corner with the feet below the floor's top. If
    /// the floor is under the capsule's centre, lift the feet onto it (Unreal's FindFloor follows its
    /// capsule sweep with a line trace from the centre for the same reason); if only the edge is, the
    /// character is perched over the drop and stays as it is.
    /// </summary>
    private void SettleOnFloor(ref CharacterBody body, CharacterSettings settings)
    {
        var centre = body.Position + Vector3.Up * settings.Radius;
        if (!world.Raycast(centre, Vector3.Down, settings.Radius + settings.Skin * 2f, out var floor)
            || floor.Normal.Y < settings.MinFloorNormalY)
            return;
        var rise = floor.Point.Y + settings.Skin - body.Position.Y;
        // On a slope the capsule's lowest point is downhill of the centre, so the floor under the centre is
        // below the feet: only edges give a rise.
        if (rise <= 1e-4f)
            return;
        var up = Vector3.Up * rise;
        body.Position += Sweep(body.Position, up, settings, out var ceiling) ? up * ceiling.Fraction : up;
        body.GroundNormal = floor.Normal;
    }

    private static void Land(ref CharacterBody body, Vector3 groundNormal)
    {
        body.Landed = true;
        body.LandingSpeed = MathF.Max(0f, -body.Velocity.Y);
        body.IsGrounded = true;
        body.IsJumping = false;
        body.GroundNormal = groundNormal;
        body.Velocity.Y = 0f;
    }

    /// <summary>
    /// Faces the input direction (Unreal's bOrientRotationToMovement turns toward acceleration), or the
    /// velocity when there is no input, at the turn rate.
    /// </summary>
    private static void UpdateFacing(ref CharacterBody body, Vector3 wishDirection, CharacterSettings settings, float dt)
    {
        var direction = wishDirection;
        if (direction == Vector3.Zero)
        {
            var horizontal = new Vector3(body.Velocity.X, 0f, body.Velocity.Z);
            if (horizontal.LengthSquared() < 0.09f)
                return;
            direction = horizontal;
        }
        var target = MathF.Atan2(direction.X, direction.Z);
        var difference = MathHelper.WrapAngle(target - body.Yaw);
        var maxTurn = MathHelper.ToRadians(settings.TurnRateDegrees) * dt;
        var turn = Math.Clamp(difference, -maxTurn, maxTurn);
        body.Yaw = MathHelper.WrapAngle(body.Yaw + turn);
    }

    private void ResolvePenetration(ref CharacterBody body, CharacterSettings settings)
    {
        Capsule(body.Position, settings, out var bottom, out var top);
        if (world.ComputePenetration(bottom, top, settings.Radius, settings.Skin, out var push))
            body.Position += push;
    }

    private static bool IsFloor(in SweepHit hit, float minFloorNormalY)
        => hit.FaceNormal.Y >= minFloorNormalY && hit.Normal.Y >= MinFloorContactNormalY;

    private bool Sweep(Vector3 position, Vector3 delta, CharacterSettings settings, out SweepHit hit)
    {
        Capsule(position, settings, out var bottom, out var top);
        return world.SweepCapsule(bottom, top, settings.Radius, delta, settings.Skin, out hit);
    }

    /// <summary>Whether the capsule rests on something just below it (a sweep that starts touching doesn't report it).</summary>
    private bool Touching(Vector3 position, CharacterSettings settings, out SweepHit hit)
    {
        // Lift by the skin and sweep back down: a surface within the skin is then met.
        var lift = Vector3.Up * settings.Skin;
        if (Sweep(position + lift, Vector3.Down * (settings.Skin * 3f), settings, out hit))
            return hit.Fraction * settings.Skin * 3f <= settings.Skin * 2f;
        return false;
    }

    private static void Capsule(Vector3 position, CharacterSettings settings, out Vector3 bottom, out Vector3 top)
    {
        bottom = position + Vector3.Up * settings.Radius;
        top = position + Vector3.Up * (settings.Height - settings.Radius);
    }
}
