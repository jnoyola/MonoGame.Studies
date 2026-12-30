using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Vfx;

namespace Study2.Game.Spells;

/// <summary>
/// Runtime instance of a <see cref="ProjectileDefinition"/>: flies a flame head from start to
/// target, drives its trail emitters, and spawns its impact layers on arrival.
/// </summary>
public sealed class ProjectileEffect
{
    private readonly IParticleHost _host;
    private readonly short[] _trailIds;
    private readonly BurstEffect _impact;
    private EffectLight _flightLight;
    private EffectLight _impactLight;

    public ProjectileEffect(ProjectileDefinition definition, IParticleHost host)
    {
        Definition = definition;
        _host = host;

        if (definition.Flame is { } flame)
            Flame = new BillboardFlameComponent2()
            {
                MaskAsset = flame.Mask,
                Scale = flame.Scale,
                ColorBase = flame.ColorBase,
                ColorScale = flame.ColorScale,
                TimeScale = flame.TimeScale,
                BillboardMode = FlameBillboardMode.CameraFacing,
                HeatTurbulence = flame.HeatTurbulence,
                WarpStrength = flame.WarpStrength,
                WarpScale = flame.WarpScale,
                WarpSpeed = flame.WarpSpeed,
            };

        _trailIds = new short[definition.Trail.Length];
        for (int i = 0; i < _trailIds.Length; ++i)
        {
            var emitter = definition.Trail[i].Emitter;
            emitter.IsPositionDriven = true;
            emitter.EmissionRate = 0f;
            _trailIds[i] = host.AddEmitter(in emitter);
        }

        _impact = new BurstEffect(definition.Impact, definition.ImpactDecals, host);
        if (definition.FlightLight is { } flightLight)
            _flightLight = new EffectLight(flightLight, seed: 11f);
        if (definition.ImpactLight is { } impactLight)
            _impactLight = new EffectLight(impactLight, seed: 23f);
        _seekStepTime = definition.FlightTime / SeekStepsPerFlight;
    }

    public ProjectileDefinition Definition { get; }
    /// <summary>The billboard head, or null when the definition builds its head from particles.</summary>
    public BillboardFlameComponent2? Flame { get; }

    /// <summary>Where the head is: in flight, the eased position; after impact, the target.</summary>
    public Vector3 HeadPosition { get; private set; }

    public Vector3 Start { get; private set; }

    /// <summary>
    /// Where the projectile is going. It may move during the flight: a seeking flight steers toward
    /// wherever it is now, and a straight one flies its line to wherever it is now.
    /// </summary>
    public Vector3 Target { get; set; }

    public Vector3 Velocity { get; private set; }
    public bool InFlight { get; private set; }
    public float Elapsed { get; private set; }
    /// <summary>Whether it has landed (or never flew) and its lights, impact bursts and decals are over (particles may still be alive).</summary>
    public bool HasPlayedOut => !InFlight && !_flightLight.IsLit && !_impactLight.IsLit && _impact.HasPlayedOut;
    /// <summary>The direction the head arrives from (along the line for a straight flight).</summary>
    public Vector3 Direction { get; private set; }

    // A seeking flight (ProjectileDefinition.Seek) steers live at a fixed step, independent of the frame
    // rate, so the same launch and target motion always fly the same way. The simulation runs up to one
    // step ahead of the clock and the head is placed between the last two steps (no lag behind the
    // simulation; cf. Fiedler, "Fix Your Timestep!").
    private const int SeekStepsPerFlight = 128;
    private const int SeekGiveUpSteps = 3 * SeekStepsPerFlight;   // then it flies straight at the target
    private readonly float _seekStepTime;
    private int _seekStep;               // steps simulated since launch
    private bool _seekArrived;           // the last step reached the target
    private Vector3 _seekFrom, _seekTo;  // the head before and after the last step
    private Vector3 _seekHeading;
    private float _seekNoiseRow;         // the variant's row in the wander noise

    public void Initialize(ContentManager content) => Flame?.Initialize(content);

    /// <summary>Back to as built: not launched, lights out, no impact (for reuse from a pool; the emitters are reset by their owner).</summary>
    public void Reset()
    {
        InFlight = false;
        Elapsed = 0f;
        Start = Target = HeadPosition = Velocity = Direction = default;
        _flightLight.Stop();
        _impactLight.Stop();
        _impact.Reset();
    }

    /// <param name="launchSide">
    /// With a <see cref="ProjectileDefinition.Seek"/>: the unit direction, perpendicular to the line to the
    /// target, that the head sets off toward. Ignored by a straight flight.
    /// </param>
    /// <param name="variant">Picks a seeking flight's wander, so the projectiles of a volley differ.</param>
    public void Launch(Vector3 start, Vector3 target, Vector3 launchSide = default, int variant = 0)
    {
        Start = start;
        Target = target;
        var line = Vector3.Normalize(target - start);
        Direction = line;
        if (Definition.Seek is { } seek)
        {
            _seekHeading = Vector3.Normalize(line * MathF.Cos(seek.LaunchAngle) + launchSide * MathF.Sin(seek.LaunchAngle));
            _seekFrom = _seekTo = start;
            _seekStep = 0;
            _seekArrived = false;
            _seekNoiseRow = variant * 17.31f + 3.7f;
        }

        Elapsed = 0f;
        InFlight = true;
        if (Definition.Seek is null)
            SetFlight(0f);
        else
            PlaceHead(start, _seekHeading * Definition.Seek.Speed, -_seekHeading);
        if (_flightLight.Definition is not null)
            _flightLight.Start(HeadPosition);

        for (int i = 0; i < _trailIds.Length; ++i)
        {
            ref var emitter = ref _host.Emitter(_trailIds[i]);
            if (emitter.Ribbon is not null)
            {
                // A ribbon starts exactly at the launch point, even when the head flies on before the
                // emitters next update (launched part-way through a frame).
                emitter.LastPosition = emitter.Position;
                emitter.HasLastPosition = true;
                emitter.Restarted = true;
            }
            else
            {
                emitter.HasLastPosition = false;    // teleport: don't interpolate from the last flight's end
            }
            emitter.AccumulatedEmissionTime = 0f;
            emitter.EmissionRate = Definition.Trail[i].EmissionRate;
        }
    }

    public void Update(float deltaTime)
    {
        Flame?.Update(deltaTime);
        _flightLight.Update(deltaTime);
        _impactLight.Update(deltaTime);
        _impact.Update(deltaTime);
        if (!InFlight)
            return;

        Elapsed += deltaTime;
        Vector3 hit;
        if (Definition.Seek is { } seek)
        {
            while (!_seekArrived && _seekStep * _seekStepTime < Elapsed)
                StepSeek(seek);
            var stepEnd = _seekStep * _seekStepTime;
            if (Elapsed < stepEnd)
            {
                var segment = _seekTo - _seekFrom;
                var f = 1f - (stepEnd - Elapsed) / _seekStepTime;
                PlaceHead(_seekFrom + segment * f, segment / _seekStepTime,
                    segment.LengthSquared() > 1e-10f ? -Vector3.Normalize(segment) : -Direction);
                return;
            }
            hit = _seekTo;   // where it struck the target, even if the target has moved on since
        }
        else
        {
            if (Elapsed < Definition.FlightTime)
            {
                SetFlight(Elapsed / Definition.FlightTime);
                return;
            }
            hit = Target;
        }

        HeadPosition = hit;
        if (Flame is not null)
            Flame.Position = hit;
        _impact.Trigger(hit, Direction, Velocity);
        _flightLight.Stop();
        if (_impactLight.Definition is not null)
            _impactLight.Start(hit);
        foreach (var id in _trailIds)
        {
            ref var emitter = ref _host.Emitter(id);
            emitter.Velocity = Vector3.Zero;
            if (Definition.HoldTrailsAfterImpact && emitter.Ribbon is not null)
                emitter.Position = hit;   // stays attached, its head where the bolt struck
            else
                emitter.EmissionRate = 0f;
        }
        InFlight = false;
    }

    /// <summary>Detaches ribbon trails held after the impact (<see cref="ProjectileDefinition.HoldTrailsAfterImpact"/>).</summary>
    public void ReleaseTrails()
    {
        foreach (var id in _trailIds)
            _host.Emitter(id).EmissionRate = 0f;
    }

    /// <summary>Adds the impact's live decals to the list.</summary>
    public void AddDecals(DecalList decals) => _impact.AddDecals(decals);

    /// <summary>Adds the effect's lit lights to this frame's lights.</summary>
    public void AddLights(PointLightList lights)
    {
        _flightLight.AddTo(lights);
        _impactLight.AddTo(lights);
    }

    /// <summary>Records the head's flame while in flight, for the render thread.</summary>
    public void AddFlames(FlameList flames, Vector3 cameraPosition, Matrix view)
    {
        if (InFlight)
            Flame?.Record(flames, cameraPosition, view);
    }

    /// <summary>
    /// One fixed step of a seeking flight: at steady speed, the heading turned by a wander from smooth
    /// noise (picked by the variant) and, growing over the flight, by a pull toward where the target is
    /// now. The step that reaches the target ends on it.
    /// </summary>
    private void StepSeek(SeekingPath seek)
    {
        var dt = _seekStepTime;
        var step = seek.Speed * dt;
        var position = _seekTo;
        var heading = _seekHeading;
        ++_seekStep;
        _seekFrom = position;
        var toTarget = Target - position;
        var distance = toTarget.Length();
        if (distance <= step)
        {
            _seekTo = Target;
            _seekArrived = true;
            if (distance > 1e-5f)
                _seekHeading = toTarget / distance;
            Direction = _seekHeading;
            return;
        }

        if (_seekStep > SeekGiveUpSteps)
        {
            heading = toTarget / distance;   // never caught it: fly straight in
        }
        else
        {
            var time = (_seekStep - 0.5f) * dt;
            // A frame around the heading, for the wander's two turning directions.
            var right = Vector3.Cross(heading, Vector3.Up);
            right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.Right;
            var up = Vector3.Cross(right, heading);
            var wanderX = Noise.Value(new Vector3(time * seek.TurnFrequency, _seekNoiseRow, 0.5f));
            var wanderY = Noise.Value(new Vector3(time * seek.TurnFrequency, _seekNoiseRow, 9.5f)) * seek.VerticalWander;
            // Wander gives way to homing over the flight; the homing grows from a leash to its full pull,
            // and tightens close to the target.
            var ramp = MathHelper.Clamp((time / Definition.FlightTime - seek.HomingStart) / (1f - seek.HomingStart), 0f, 1f);
            ramp *= ramp;
            var wander = seek.TurnRate * (1f - (1f - seek.WanderPersistence) * ramp);
            var homing = seek.HomingRate * (seek.HomingBase + (1f - seek.HomingBase) * ramp) * (1f + seek.HomingCloseRange / distance);
            var steer = (right * wanderX + up * wanderY) * wander + (toTarget / distance - heading) * homing;
            // Out of the height band: turn to level off, climbing or diving (toward a level heading, not
            // straight up or down, which can't turn a head flying straight down or up).
            var low = position.Y < seek.MinHeight;
            if (low || position.Y > seek.MaxHeight)
            {
                var outside = low ? (seek.MinHeight - position.Y) / seek.MinHeight : position.Y - seek.MaxHeight;
                var level = new Vector3(heading.X, 0f, heading.Z);
                level = level.LengthSquared() > 1e-6f ? Vector3.Normalize(level) : Vector3.Normalize(new Vector3(toTarget.X, 0f, toTarget.Z) + Vector3.Forward * 1e-3f);
                var want = Vector3.Normalize(level + Vector3.Up * (low ? 0.7f : -0.7f));
                steer += (want - heading) * (2f * seek.TurnRate * MathF.Min(outside, 1f));
            }
            heading = Vector3.Normalize(heading + steer * dt);
        }
        _seekHeading = heading;
        _seekTo = position + heading * step;
        Direction = heading;
    }

    /// <summary>Places a straight flight's head and trail emitters at normalized flight time t (0..1).</summary>
    private void SetFlight(float t)
    {
        var ease = Definition.EaseExponent;
        var s = MathF.Pow(t, ease);
        var dsdt = ease * MathF.Pow(t, ease - 1f) / Definition.FlightTime;
        var delta = Target - Start;
        Direction = Vector3.Normalize(delta);
        PlaceHead(Start + delta * s, delta * dsdt, -Direction);   // exact derivative
    }

    /// <summary>Places the head and trail emitters; <paramref name="back"/> points from the head along its tail.</summary>
    private void PlaceHead(Vector3 headPos, Vector3 velocity, Vector3 back)
    {
        Velocity = velocity;
        HeadPosition = headPos;
        _flightLight.Position = headPos;
        if (Flame is not null)
        {
            Flame.Position = headPos;   // quad base = head; the quad extends along Up (back)
            Flame.Up = back;
        }
        var length = Flame?.Scale.Y ?? 1f;

        for (int i = 0; i < _trailIds.Length; ++i)
        {
            ref var emitter = ref _host.Emitter(_trailIds[i]);
            emitter.Position = headPos + back * (Definition.Trail[i].OffsetBehindHead * length);
            emitter.Direction = back;
            emitter.Velocity = Velocity;
        }
    }
}
