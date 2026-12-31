using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Study2.Game.Effects;
using Study2.Game.Rendering;
using Study2.Game.Spells;
using Study2.Game.Vfx;

namespace Study2.Game;

/// <summary>The testbed's kinds of effect, in the order E cycles through them after <see cref="All"/>.</summary>
internal enum ShowcaseEffect
{
    All,
    ToonCampfire,
    PyroCampfire,
    ToonFireball,
    PyroFireball,
    WaterGeyser,
    ArcaneBlink,
    EarthSlam,
    FrostNova,
    MagicMissile,
    ChainLightning,
}

/// <summary>
/// Where and how a place plays its effect: the ground under it; for travelling effects, where they set
/// out from and their targets (a fireball has one); its phase in the cycle; and seeds for its variations.
/// </summary>
internal readonly struct EffectPlace
{
    public ShowcaseEffect Kind { get; init; }
    public Vector3 Ground { get; init; }
    public Vector3 Start { get; init; }
    public Vector3[] Targets { get; init; }
    public float Phase { get; init; }
    public int Seed { get; init; }
    public float LightSeed { get; init; }

    /// <summary>Fires at once and only once, instead of on the cycle, and is released when it has played out.</summary>
    public bool Once { get; init; }
}

/// <summary>
/// What a pooled instance of one kind of effect does (its emitters, its entity and its place in the live
/// lists are <see cref="EffectStore"/>'s): fired on the testbed's shared cycle at its place's phase. Built
/// once at load, registering its emitters; each spawn resets and places it. The phases run in a fixed order
/// each frame (fire, update; after the particles, late update, lights, decals, flames).
/// </summary>
internal abstract class EffectSlot(ShowcaseEffect kind) : IPooledEffect
{
    private float _cycleTime;
    private bool _once;
    private bool _fired;

    public ShowcaseEffect Kind { get; } = kind;

    /// <summary>Where the effect stands, at ground level.</summary>
    public Vector3 Ground { get; private set; }

    /// <summary>When it fires in the cycle; NaN for effects that run continuously.</summary>
    protected virtual float TriggerTime => float.NaN;

    public virtual bool HasLogs => false;

    public bool HasFinished => _once && _fired && HasPlayedOut;

    /// <summary>Whether everything fired so far is over but its particles; never, for effects that run continuously.</summary>
    protected virtual bool HasPlayedOut => false;

    /// <summary>Resets it to play at <paramref name="place"/> from the start of its cycle (its emitters are already reset).</summary>
    public void Spawn(in EffectPlace place)
    {
        Ground = place.Ground;
        _cycleTime = -Testbed.FirstCycleDelay - place.Phase;
        _once = place.Once;
        _fired = false;
        OnSpawn(in place);
    }

    /// <summary>Fires the effect if its moment in the cycle came this frame, or if it plays once and hasn't yet.</summary>
    public void Fire(float deltaTime)
    {
        if (_once)
        {
            if (!_fired)
                Trigger();
            _fired = true;
            return;
        }
        var previous = _cycleTime;
        _cycleTime += deltaTime;
        if (Reached(previous, _cycleTime, TriggerTime))
            Trigger();
        if (_cycleTime >= Testbed.CycleLength)
            _cycleTime -= Testbed.CycleLength;
    }

    /// <summary>Whether the cycle clock passed <paramref name="at"/> this frame, including across the wrap.</summary>
    private static bool Reached(float previous, float now, float at) =>
        (previous < at && now >= at) || (now >= Testbed.CycleLength && at < now - Testbed.CycleLength);

    protected abstract void OnSpawn(in EffectPlace place);
    protected virtual void Trigger() { }
    public virtual void Initialize(ContentManager content) { }
    public virtual void Update(float deltaTime) { }
    public virtual void LateUpdate(float deltaTime) { }
    public virtual void AddLights(PointLightList lights) { }
    public virtual void AddDecals(DecalList decals) { }
    /// <summary>Records this frame's flame-shader quads for the render thread.</summary>
    public virtual void AddFlames(FlameList flames, Vector3 cameraPosition, Matrix view) { }
}

/// <summary>A campfire on its logs: the toon flame shader with embers and smoke, or the incandescent particle fire.</summary>
internal sealed class CampfireSlot : EffectSlot
{
    // The fire's light on its logs and the ground: a warm, slowly flickering point light in the flame.
    private static readonly EffectLightDefinition LightDefinition = new()
    {
        Color = new Vector3(1.0f, 0.4f, 0.12f) * 1.2f,
        Radius = 7f,
        Flicker = 0.25f,
        FlickerFrequency = 5f,
    };

    private readonly IParticleHost _host;
    private readonly BillboardFlameComponent2? _flame;
    private readonly short[] _emitters;
    private EffectLight _light;

    public CampfireSlot(IParticleHost host, ShowcaseEffect kind) : base(kind)
    {
        _host = host;
        if (kind == ShowcaseEffect.ToonCampfire)
        {
            // The flame is the mask-driven flame shader, like the fireball's head. The packed mask is
            // the original grayscale mask inverted into R (G = B = 0), and HeatTurbulence 1 with no
            // warp gives exactly the original banding.
            _flame = new BillboardFlameComponent2()
            {
                MaskAsset = "Masks/campfire_mask",
                Scale = new Vector2(1.75f, 2.5f),
                BillboardMode = FlameBillboardMode.ViewAligned,
                HeatTurbulence = 1f,
            };
        }
        var emitters = kind == ShowcaseEffect.ToonCampfire ? CampfireDefinitions.Toon(Vector3.Zero) : CampfireDefinitions.Pyro(Vector3.Zero);
        _emitters = new short[emitters.Length];
        for (int i = 0; i < emitters.Length; ++i)
            _emitters[i] = host.AddEmitter(in emitters[i]);
    }

    public override bool HasLogs => true;

    protected override void OnSpawn(in EffectPlace place)
    {
        // The emitters were registered around the origin.
        foreach (var id in _emitters)
        {
            ref var emitter = ref _host.Emitter(id);
            emitter.Position += place.Ground;
        }
        if (_flame is not null)
            _flame.Position = place.Ground + new Vector3(0, 0.15f, 0);
        _light = new EffectLight(LightDefinition, place.LightSeed);
        _light.Start(place.Ground + new Vector3(0f, 0.9f, 0f));
    }

    public override void Initialize(ContentManager content) => _flame?.Initialize(content);

    public override void LateUpdate(float deltaTime)
    {
        _flame?.Update(deltaTime);
        _light.Update(deltaTime);
    }

    public override void AddLights(PointLightList lights) => _light.AddTo(lights);

    public override void AddFlames(FlameList flames, Vector3 cameraPosition, Matrix view) => _flame?.Record(flames, cameraPosition, view);
}

/// <summary>A fireball launched down its lane, exploding at the target.</summary>
internal sealed class ProjectileSlot(IParticleHost host, ShowcaseEffect kind, ProjectileDefinition definition) : EffectSlot(kind)
{
    private Vector3 _start, _target;

    public ProjectileEffect Effect { get; } = new(definition, host);

    protected override float TriggerTime => Testbed.FireballLaunchTime;
    protected override bool HasPlayedOut => Effect.HasPlayedOut;
    protected override void OnSpawn(in EffectPlace place)
    {
        Effect.Reset();
        _start = place.Start;
        _target = place.Targets[0];
    }
    protected override void Trigger() => Effect.Launch(_start, _target);
    public override void Initialize(ContentManager content) => Effect.Initialize(content);
    public override void Update(float deltaTime) => Effect.Update(deltaTime);
    public override void AddLights(PointLightList lights) => Effect.AddLights(lights);
    public override void AddDecals(DecalList decals) => Effect.AddDecals(decals);
    public override void AddFlames(FlameList flames, Vector3 cameraPosition, Matrix view) => Effect.AddFlames(flames, cameraPosition, view);
}

/// <summary>A one-shot burst in place: the geyser, the blink, the slam and the nova.</summary>
internal sealed class BurstSlot(IParticleHost host, ShowcaseEffect kind, BurstEffectDefinition definition, float triggerTime) : EffectSlot(kind)
{
    private readonly BurstEffect _effect = new(definition, host);

    protected override float TriggerTime => triggerTime;
    protected override bool HasPlayedOut => _effect.HasPlayedOut;
    protected override void OnSpawn(in EffectPlace place) => _effect.Reset();
    protected override void Trigger() => _effect.Trigger(Ground, Vector3.Forward, Vector3.Zero);
    public override void Update(float deltaTime) => _effect.Update(deltaTime);
    public override void AddDecals(DecalList decals) => _effect.AddDecals(decals);
}

/// <summary>A volley of seeking missiles from the caster, shared among its targets.</summary>
internal sealed class VolleySlot(IParticleHost host) : EffectSlot(ShowcaseEffect.MagicMissile)
{
    private readonly VolleyEffect _effect = new(MagicMissileDefinitions.MagicMissile(), host);
    private readonly Vector3[] _targets = new Vector3[VolleyEffect.MaxTargets];
    private int _targetCount;
    private Vector3 _start;
    private int _seed;   // each cast hunts differently, as in play; replays stay identical

    protected override float TriggerTime => Testbed.MagicMissileFireTime;
    protected override bool HasPlayedOut => _effect.HasPlayedOut;
    protected override void OnSpawn(in EffectPlace place)
    {
        _effect.Reset();
        _start = place.Start;
        place.Targets.CopyTo(_targets, 0);
        _targetCount = place.Targets.Length;
        _seed = place.Seed;
    }
    protected override void Trigger() => _effect.Fire(_start, _targets.AsSpan(0, _targetCount), _seed++);
    public override void Initialize(ContentManager content) => _effect.Initialize(content);
    public override void Update(float deltaTime) => _effect.Update(deltaTime);
    public override void AddLights(PointLightList lights) => _effect.AddLights(lights);
}

/// <summary>Chain lightning from the caster, leaping through its targets.</summary>
internal sealed class ChainSlot(IParticleHost host) : EffectSlot(ShowcaseEffect.ChainLightning)
{
    private readonly ChainLightningEffect _effect = new(LightningDefinitions.ChainLightning(), host);
    private readonly Vector3[] _targets = new Vector3[ChainLightningEffect.MaxTargets];
    private int _targetCount;
    private Vector3 _start;
    private int _seed;   // each cast strikes differently; replays stay identical

    protected override float TriggerTime => Testbed.ChainLightningFireTime;
    protected override bool HasPlayedOut => _effect.HasPlayedOut;
    protected override void OnSpawn(in EffectPlace place)
    {
        _effect.Reset();
        _start = place.Start;
        place.Targets.CopyTo(_targets, 0);
        _targetCount = place.Targets.Length;
        _seed = place.Seed;
    }
    protected override void Trigger() => _effect.Fire(_start, _targets.AsSpan(0, _targetCount), _seed++);
    public override void Update(float deltaTime) => _effect.Update(deltaTime);
    public override void AddLights(PointLightList lights) => _effect.AddLights(lights);
}
