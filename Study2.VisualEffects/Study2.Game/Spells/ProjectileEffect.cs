using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Study2.Game.Effects;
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

    public ProjectileEffect(ProjectileDefinition definition, IParticleHost host, QuadMesh quad)
    {
        Definition = definition;
        _host = host;

        if (definition.Flame is { } flame)
            Flame = new BillboardFlameComponent2(quad)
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

        _impact = new BurstEffect(definition.Impact, host);
        if (definition.FlightLight is { } flightLight)
            _flightLight = new EffectLight(flightLight, seed: 11f);
        if (definition.ImpactLight is { } impactLight)
            _impactLight = new EffectLight(impactLight, seed: 23f);
    }

    public ProjectileDefinition Definition { get; }
    /// <summary>The billboard head, or null when the definition builds its head from particles.</summary>
    public BillboardFlameComponent2? Flame { get; }

    /// <summary>Where the head is: in flight, the eased position; after impact, the target.</summary>
    public Vector3 HeadPosition { get; private set; }

    public Vector3 Start { get; private set; }
    public Vector3 Target { get; private set; }
    public Vector3 Velocity { get; private set; }
    public bool InFlight { get; private set; }
    public float Elapsed { get; private set; }
    public Vector3 Direction => Vector3.Normalize(Target - Start);

    public void Initialize(ContentManager content, FireEffect2 effect) => Flame?.Initialize(content, effect);

    public void Launch(Vector3 start, Vector3 target)
    {
        Start = start;
        Target = target;
        Elapsed = 0f;
        InFlight = true;
        SetFlight(0f);
        if (_flightLight.Definition is not null)
            _flightLight.Start(HeadPosition);

        for (int i = 0; i < _trailIds.Length; ++i)
        {
            ref var emitter = ref _host.Emitter(_trailIds[i]);
            emitter.HasLastPosition = false;    // teleport: don't interpolate from the last flight's end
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
        if (Elapsed < Definition.FlightTime)
        {
            SetFlight(Elapsed / Definition.FlightTime);
            return;
        }

        HeadPosition = Target;
        if (Flame is not null)
            Flame.Position = Target;
        _impact.Trigger(Target, Direction, Velocity);
        _flightLight.Stop();
        if (_impactLight.Definition is not null)
            _impactLight.Start(Target);
        foreach (var id in _trailIds)
        {
            ref var emitter = ref _host.Emitter(id);
            emitter.EmissionRate = 0f;
            emitter.Velocity = Vector3.Zero;
        }
        InFlight = false;
    }

    /// <summary>Adds the effect's lit lights to this frame's lights.</summary>
    public void AddLights(PointLightList lights)
    {
        _flightLight.AddTo(lights);
        _impactLight.AddTo(lights);
    }

    public void Draw(Vector3 cameraPosition, Matrix view, Matrix projection)
    {
        if (InFlight)
            Flame?.Draw(cameraPosition, view, projection);
    }

    /// <summary>Places the head and trail emitters at normalized flight time t (0..1).</summary>
    private void SetFlight(float t)
    {
        var ease = Definition.EaseExponent;
        var delta = Target - Start;
        var headPos = Start + delta * MathF.Pow(t, ease);
        Velocity = delta * (ease * MathF.Pow(t, ease - 1f) / Definition.FlightTime); // exact derivative
        var back = -Vector3.Normalize(delta);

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
