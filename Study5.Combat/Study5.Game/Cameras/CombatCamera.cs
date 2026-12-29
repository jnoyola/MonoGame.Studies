using Microsoft.Xna.Framework;

namespace Study5.Game.Cameras;

/// <summary>
/// What fighting adds to the follow camera: framing a locked target, and the blows. Shake grows with the
/// square of a trauma value that drains steadily, from smooth noise (Squirrel Eiserloh, "Juicing Your
/// Cameras With Math", GDC 2016), so small hits barely stir it and a slam rocks it; a kick knocks the view
/// the way the blade was going, and springs back. Applied to the view only: neither the follow nor the
/// player's aim feels them.
/// </summary>
public sealed class CombatCamera
{
    private const float TraumaDrain = 1.9f;
    private const float MaxAngle = 0.05f, MaxShift = 0.14f;
    private const float MaxKick = 1.3f, MaxZoom = 220f;

    public bool Enabled = true;
    private float _trauma, _time;
    private Vector2 _kick, _kickVelocity;      // yaw, pitch
    private float _zoom, _zoomVelocity;
    private float _punch;
    // A finisher's framing: how far into it, and the turn round the two fighters it settled on.
    private float _stage, _stageTurn;
    private Vector3 _stageCentre;
    private bool _staging;

    /// <summary>For the resolve: how hard the picture is pushed out from its centre.</summary>
    public float Punch => _punch;
    /// <summary>Degrees to take off the field of view.</summary>
    public float Zoom => _zoom;

    public void AddTrauma(float amount)
    {
        if (Enabled)
            _trauma = MathF.Min(1f, _trauma + amount);
    }

    /// <summary>Knocks the view along a direction in the world, as the camera sees it.</summary>
    public void Kick(Vector3 swing, Matrix view, float strength)
    {
        if (!Enabled)
            return;
        var seen = Vector3.TransformNormal(swing, view);
        _kickVelocity += new Vector2(-seen.X, seen.Y) * strength;
        // One blow can land on a whole crowd, and each asks for its own kick: together they get one's worth.
        var speed = _kickVelocity.Length();
        if (speed > MaxKick)
            _kickVelocity *= MaxKick / speed;
    }

    public void PunchIn(float degrees, float punch)
    {
        if (!Enabled)
            return;
        _zoomVelocity = MathHelper.Clamp(_zoomVelocity + degrees * 22f, -MaxZoom, MaxZoom);
        _punch = MathF.Max(_punch, punch);
    }

    /// <summary>Real time: the camera reels while slow motion holds everything else.</summary>
    public void Update(float dt)
    {
        dt = MathF.Min(dt, 1f / 30f);
        _time += dt;
        _trauma = MathF.Max(0f, _trauma - TraumaDrain * dt);
        _kickVelocity += (_kick * -260f - _kickVelocity * 22f) * dt;
        _kick += _kickVelocity * dt;
        _zoomVelocity += (_zoom * -170f - _zoomVelocity * 20f) * dt;
        _zoom += _zoomVelocity * dt;
        _punch *= MathF.Exp(-11f * dt);
    }

    /// <summary>
    /// Frames a finisher: swings round to see the two from the side and comes in close, then lets go. On top
    /// of the follow camera, which never knows, so the player gets back the view they had.
    /// <paramref name="limit"/> is the arena's radius, to stay inside its wall.
    /// </summary>
    public Matrix Stage(Matrix view, bool on, Vector3 attacker, Vector3 victim, float limit, float dt)
    {
        const float side = 1.1f, mostTurn = 1.15f, closer = 0.62f;
        on &= Enabled;
        var eye = Matrix.Invert(view);
        if (on)
        {
            var centre = (attacker + victim) * 0.5f + Vector3.Up * 1.15f;
            if (!_staging)
            {
                // From wherever the camera is, the least turn that shows both from the side.
                var from = eye.Translation - centre;
                var line = victim - attacker;
                var off = MathHelper.WrapAngle(MathF.Atan2(from.X, from.Z) - MathF.Atan2(line.X, line.Z));
                var wanted = MathHelper.Clamp(MathF.Abs(off), side, MathHelper.Pi - side) * (off < 0f ? -1f : 1f);
                _stageTurn = MathHelper.Clamp(wanted - off, -mostTurn, mostTurn);
                _stageCentre = centre;
            }
            _stageCentre += (centre - _stageCentre) * (1f - MathF.Exp(-10f * dt));
        }
        _staging = on;
        _stage += ((on ? 1f : 0f) - _stage) * (1f - MathF.Exp((on ? -9f : -5f) * dt));
        if (_stage < 0.002f)
        {
            _stage = 0f;
            return view;
        }
        var offset = eye.Translation - _stageCentre;
        var seen = eye.Translation + eye.Forward * offset.Length();
        var at = _stageCentre + Vector3.TransformNormal(offset, Matrix.CreateRotationY(_stageTurn * _stage)) * MathHelper.Lerp(1f, closer, _stage);
        var out_ = new Vector2(at.X, at.Z);
        if (out_.Length() > limit)
            (at.X, at.Z) = (out_.X * limit / out_.Length(), out_.Y * limit / out_.Length());
        return Matrix.CreateLookAt(at, Vector3.Lerp(seen, _stageCentre, _stage), Vector3.Up);
    }

    public Matrix Shake(Matrix view)
    {
        var amount = _trauma * _trauma;
        var yaw = _kick.X + MaxAngle * amount * Noise(0);
        var pitch = _kick.Y + MaxAngle * amount * Noise(1);
        var roll = MaxAngle * 1.2f * amount * Noise(2);
        return view * Matrix.CreateTranslation(MaxShift * amount * Noise(3), MaxShift * amount * Noise(4), 0f)
            * Matrix.CreateRotationY(yaw) * Matrix.CreateRotationX(pitch) * Matrix.CreateRotationZ(roll);
    }

    /// <summary>Smooth noise, -1 to 1, about 11 swings a second: sines whose rates never line up.</summary>
    private float Noise(int channel)
    {
        var t = _time * 34f + channel * 17.3f;
        return (MathF.Sin(t * 1.13f) + MathF.Sin(t * 1.93f + 1.7f) * 0.7f + MathF.Sin(t * 3.1f + 4.2f) * 0.4f) / 2.1f;
    }

    /// <summary>
    /// Turns the camera to keep a locked target ahead, a little to the side of the player rather than behind
    /// them. Eases, so a target dodging past doesn't whip the view round.
    /// </summary>
    public static void Frame(ref FollowCamera camera, Vector3 player, Vector3 target, float dt)
    {
        var to = target - player;
        var distance = new Vector2(to.X, to.Z).Length();
        if (distance < 0.3f)
            return;
        var yaw = MathF.Atan2(to.X, to.Z) - MathHelper.Clamp(0.6f / distance, 0f, 0.3f);
        var rate = 1f - MathF.Exp(-7f * MathHelper.Clamp(distance / 2.5f, 0.25f, 1f) * dt);
        camera.Yaw = MathHelper.WrapAngle(camera.Yaw + MathHelper.WrapAngle(yaw - camera.Yaw) * rate);
        var pitch = MathHelper.ToRadians(MathHelper.Lerp(24f, 14f, MathHelper.Clamp(distance / 8f, 0f, 1f)));
        camera.Pitch += (pitch - camera.Pitch) * (1f - MathF.Exp(-4f * dt));
        camera.TimeSinceLook = 0f;
    }
}
