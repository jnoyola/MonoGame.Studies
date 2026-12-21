using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Spells;
using Study2.Game.Vfx;

namespace Study2.Game;

/// <summary>
/// The testbed's effects: places in the scene, each playing one kind of effect on the shared cycle. The
/// showcase is ten places laid out by hand; the crowd is a grid of up to 1000 more, packed tightly and
/// filled from the centre (R), as the load for performance work, as Study 1 packed 1000 animated
/// characters. Any one kind of effect can play alone everywhere (E) to single out its cost. Changing
/// either spawns the effects of the places that start playing and stops those of the places that end
/// (<see cref="EffectLifecycleSystem"/>): what a stopped effect has in flight plays out. Each pooled
/// instance's behaviour is an <see cref="EffectSlot"/>, at the instance's index in the pools.
/// </summary>
public partial class Game
{
    /// <summary>The kinds of effect, in the order E cycles through them after <see cref="All"/>.</summary>
    private enum ShowcaseEffect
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

    private const int EffectKindCount = 10;

    // R cycles through these: the showcase alone, then the crowd at each size.
    private static readonly int[] CrowdSizes = [0, 100, 250, 500, 1000];

    // The crowd's grid, as Study 1's (40 by 25, 1000 places). Neighbours are 4 u apart, so the larger
    // effects (a slam's rocks, a nova's ring, a campfire's smoke) overlap at their edges, as in a crowd.
    private const int CrowdColumns = 40;
    private const int CrowdRows = 25;
    private const int CrowdCapacity = CrowdColumns * CrowdRows;
    private const float CrowdSpacing = 4f;

    // The crowd's travelling effects fly a short way across their own place instead of the showcase's
    // long lanes, so they stay among their neighbours.
    private const float CrowdFireballLane = 8f;
    private static readonly Vector3 CrowdMissileStart = new(0f, 1.2f, -2.5f);
    private static readonly Vector3[] CrowdMissileTargets = [new(-2f, 1.2f, 2.5f), new(0f, 1.2f, 3f), new(2f, 1.2f, 2.5f)];
    private static readonly Vector3 CrowdLightningStart = new(0f, 1.5f, -3f);
    private static readonly Vector3[] CrowdLightningTargets = [new(1.5f, 1.2f, -0.5f), new(-1.5f, 1.2f, 1f), new(1f, 1.2f, 2.5f)];


    // Each pooled instance's behaviour, by its index in the pools (EffectStore).
    private EffectSlot[] _slots = [];

    // The places: the showcase's, then the crowd's (nearest the centre first); each one's playing
    // effect (its instance in the pool), or -1.
    private EffectPlace[] _places = [];
    private int[] _placeSlot = [];
    private int _showcasePlaceCount;
    private int _crowdSizeIndex;
    private ShowcaseEffect _soloEffect = ShowcaseEffect.All;
    private Vector3 _crowdCameraPosition;
    private Vector3 _crowdCameraTarget;

    private int CrowdSize => CrowdSizes[_crowdSizeIndex];
    private bool CrowdShown => CrowdSize > 0;

    /// <summary>Effects shown, for the HUD.</summary>
    public int EffectCount => CrowdShown ? CrowdSize : _showcasePlaceCount;

    /// <summary>The kind playing alone (1 to 10, in <see cref="ShowcaseEffect"/> order), or 0 for all, for the HUD.</summary>
    public int SoloEffect => (int)_soloEffect;

    private void CreateEffects()
    {
        EffectPlace[] showcase =
        [
            new() { Kind = ShowcaseEffect.ToonCampfire, Ground = ToonCampfirePosition, LightSeed = 3f },
            new() { Kind = ShowcaseEffect.PyroCampfire, Ground = PyroCampfirePosition, LightSeed = 7f },
            ProjectilePlace(ShowcaseEffect.ToonFireball, ToonFireballStart, ToonFireballTarget, 0f),
            ProjectilePlace(ShowcaseEffect.PyroFireball, PyroFireballStart, PyroFireballTarget, 0f),
            new() { Kind = ShowcaseEffect.WaterGeyser, Ground = GeyserPosition },
            new() { Kind = ShowcaseEffect.ArcaneBlink, Ground = BlinkPosition },
            new() { Kind = ShowcaseEffect.EarthSlam, Ground = EarthSlamPosition },
            new() { Kind = ShowcaseEffect.FrostNova, Ground = FrostNovaPosition },
            CasterPlace(ShowcaseEffect.MagicMissile, MagicMissileStart, MagicMissileTargets, 0f, seed: 0),
            CasterPlace(ShowcaseEffect.ChainLightning, ChainLightningStart, ChainLightningTargets, 0f, seed: 0),
        ];
        _showcasePlaceCount = showcase.Length;
        _places = new EffectPlace[showcase.Length + CrowdCapacity];
        showcase.CopyTo(_places, 0);
        var crowd = CrowdPlaces();
        for (int i = 0; i < crowd.Length; ++i)
            _places[showcase.Length + i] = CrowdPlace(crowd[i], i);
        _placeSlot = new int[_places.Length];
        Array.Fill(_placeSlot, -1);

        // Each kind's pool holds as many as the testbed plays at once: the showcase and the crowd never
        // play together, so the larger of the two.
        var showcaseCount = new int[EffectKindCount + 1];
        var crowdCount = new int[EffectKindCount + 1];
        for (int p = 0; p < _places.Length; ++p)
            ++(p < showcase.Length ? showcaseCount : crowdCount)[(int)_places[p].Kind];
        var capacity = new int[EffectKindCount + 1];   // none of All, kind 0
        for (int kind = 1; kind <= EffectKindCount; ++kind)
            capacity[kind] = Math.Max(showcaseCount[kind], crowdCount[kind]);
        _slots = new EffectSlot[capacity.Sum()];
        _effectStore.Build(capacity, _particleStore, _batchStore, (kind, slot) => _slots[slot] = CreateSlot((ShowcaseEffect)kind));
        _effectLifecycleSystem.Initialize();
        ApplyEffectSettings();
    }

    /// <summary>An instance of <paramref name="kind"/> for its pool, registering its emitters at the origin (load time).</summary>
    private EffectSlot CreateSlot(ShowcaseEffect kind) => kind switch
    {
        ShowcaseEffect.ToonCampfire or ShowcaseEffect.PyroCampfire => new CampfireSlot(this, kind),
        ShowcaseEffect.ToonFireball => new ProjectileSlot(this, kind, SpellDefinitions.Fireball()),
        ShowcaseEffect.PyroFireball => new ProjectileSlot(this, kind, SpellDefinitions.FireballPyro()),
        ShowcaseEffect.WaterGeyser => new BurstSlot(this, kind, WaterDefinitions.WaterGeyser(), GeyserTriggerTime),
        ShowcaseEffect.ArcaneBlink => new BurstSlot(this, kind, ArcaneDefinitions.ArcaneBlink(), BlinkTriggerTime),
        ShowcaseEffect.EarthSlam => new BurstSlot(this, kind, EarthDefinitions.EarthSlam(), EarthSlamTriggerTime),
        ShowcaseEffect.FrostNova => new BurstSlot(this, kind, FrostDefinitions.FrostNova(), FrostNovaTriggerTime),
        ShowcaseEffect.MagicMissile => new VolleySlot(this),
        ShowcaseEffect.ChainLightning => new ChainSlot(this),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static EffectPlace ProjectilePlace(ShowcaseEffect kind, Vector3 start, Vector3 target, float phase) =>
        new() { Kind = kind, Ground = target - Vector3.Up, Start = start, Targets = [target], Phase = phase };

    private static EffectPlace CasterPlace(ShowcaseEffect kind, Vector3 start, Vector3[] targets, float phase, int seed) =>
        new() { Kind = kind, Ground = new Vector3(start.X, 0f, start.Z), Start = start, Targets = targets, Phase = phase, Seed = seed };

    /// <summary>
    /// The crowd's places, nearest the centre first (the R sizes take a prefix, so each size is a
    /// compact patch), with x for the column, z for the row and w for the kind. Kinds are interleaved:
    /// each grid row is the last shifted by three, so neighbours are of different kinds both ways.
    /// </summary>
    private static Vector4[] CrowdPlaces()
    {
        var places = new Vector4[CrowdCapacity];
        var order = new float[CrowdCapacity];
        for (int row = 0; row < CrowdRows; ++row)
        {
            for (int column = 0; column < CrowdColumns; ++column)
            {
                var i = row * CrowdColumns + column;
                var x = (column - (CrowdColumns - 1) * 0.5f) * CrowdSpacing;
                var z = (row - (CrowdRows - 1) * 0.5f) * CrowdSpacing;
                places[i] = new Vector4(x, 0f, z, (column + 3 * row) % EffectKindCount);
                // Rows count more than columns, so each patch is wider than deep, like the screen.
                order[i] = x * x + 2.56f * z * z + i * 1e-3f;
            }
        }
        Array.Sort(order, places);
        return places;
    }

    private static EffectPlace CrowdPlace(Vector4 place, int index)
    {
        var ground = new Vector3(place.X, 0f, place.Z);
        // Spread over the cycle by the golden ratio (even for any count), so the crowd's peaks don't all
        // land on one frame: a steadier load, as a crowd of casters gives.
        var phase = index * 0.618034f % 1f * CycleLength;
        var fireballTarget = ground + Vector3.Up;
        var fireballStart = fireballTarget - Vector3.Normalize(FlightPath) * CrowdFireballLane;
        var kind = (ShowcaseEffect)(place.W + 1);
        return kind switch
        {
            ShowcaseEffect.ToonCampfire or ShowcaseEffect.PyroCampfire => new() { Kind = kind, Ground = ground, Phase = phase, LightSeed = 11f + index },
            ShowcaseEffect.ToonFireball or ShowcaseEffect.PyroFireball => ProjectilePlace(kind, fireballStart, fireballTarget, phase),
            ShowcaseEffect.MagicMissile => CasterPlace(kind, ground + CrowdMissileStart, Offset(CrowdMissileTargets, ground), phase, seed: 1000 * (index + 1)),
            ShowcaseEffect.ChainLightning => CasterPlace(kind, ground + CrowdLightningStart, Offset(CrowdLightningTargets, ground), phase, seed: 1000 * (index + 1)),
            _ => new() { Kind = kind, Ground = ground, Phase = phase },
        };
    }

    private void NextCrowdSize()
    {
        _crowdSizeIndex = (_crowdSizeIndex + 1) % CrowdSizes.Length;
        ApplyEffectSettings();
    }

    private void NextSoloEffect()
    {
        _soloEffect = (ShowcaseEffect)(((int)_soloEffect + 1) % (EffectKindCount + 1));
        ApplyEffectSettings();
    }

    /// <summary>
    /// Plays the showcase or the crowd at the chosen size, of the chosen kinds; on a key press only. Places
    /// that stop playing stop their effects, then places that start playing spawn theirs, in place order;
    /// places that play on keep theirs.
    /// </summary>
    private void ApplyEffectSettings()
    {
        var crowd = CrowdSize;
        for (int p = 0; p < _places.Length; ++p)
        {
            if (_placeSlot[p] >= 0 && !Plays(p, crowd))
            {
                _effectLifecycleSystem.Stop(_placeSlot[p]);
                _placeSlot[p] = -1;
            }
        }
        for (int p = 0; p < _places.Length; ++p)
        {
            if (_placeSlot[p] >= 0 || !Plays(p, crowd))
                continue;
            var slot = _effectLifecycleSystem.Spawn((int)_places[p].Kind);
            _slots[slot].Spawn(in _places[p]);
            _placeSlot[p] = slot;
        }
        _targetMarkerCount = crowd == 0 ? _targetMarkers.Capacity : 0;   // the crowd's strikes hit open ground
        if (crowd > 0)
            FrameCrowd();
    }

    /// <summary>Whether place <paramref name="p"/> plays: the showcase's with no crowd, else the crowd's first <paramref name="crowd"/>; of the chosen kinds.</summary>
    private bool Plays(int p, int crowd) =>
        (p < _showcasePlaceCount ? crowd == 0 : p - _showcasePlaceCount < crowd)
        && (_soloEffect == ShowcaseEffect.All || _soloEffect == _places[p].Kind);

    /// <summary>A showcase fireball, while its place plays (the chase cameras follow it).</summary>
    private ProjectileEffect? ShowcaseFireball(ShowcaseEffect kind)
    {
        for (int p = 0; p < _showcasePlaceCount; ++p)
            if (_places[p].Kind == kind && _placeSlot[p] >= 0)
                return ((ProjectileSlot)_slots[_placeSlot[p]]).Effect;
        return null;
    }

    /// <summary>
    /// Frames the whole crowd grid, the same view at every crowd size (smaller crowds fill its centre), so
    /// sizes compare like for like. From the front, about 37 degrees down (steeper than Study 1's 25, so
    /// the wide patch fills more of the screen's height): the closest view that fits the patch's corner
    /// cells, with room for the effects above them, inside the screen, centred. Under perspective
    /// the near corners spread widest, so the fit projects the patch's bounding box through the real
    /// camera rather than sizing by the patch's width (a zoom-to-fit, as editors frame a selection:
    /// Unity's Frame Selected, Unreal's Focus).
    /// </summary>
    private void FrameCrowd()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (int i = 0; i < CrowdCapacity; ++i)
        {
            var ground = _places[_showcasePlaceCount + i].Ground;
            min = Vector3.Min(min, ground);
            max = Vector3.Max(max, ground);
        }
        // Each place's cell, and the height its effects mostly stay under.
        var half = new Vector3(CrowdSpacing * 0.5f, 0f, CrowdSpacing * 0.5f);
        min -= half;
        max += half;
        Span<Vector3> corners = stackalloc Vector3[8];
        for (int c = 0; c < 8; ++c)
            corners[c] = new Vector3((c & 1) == 0 ? min.X : max.X, (c & 2) == 0 ? 0f : CrowdEffectHeight, (c & 4) == 0 ? min.Z : max.Z);

        var direction = Vector3.Normalize(new Vector3(0f, 30f, -40f));   // about 37 degrees down
        var target = (min + max) * 0.5f;
        var distance = 0f;
        // The closest distance that fits, then a pan along the screen's vertical to centre the box; the pan
        // changes the fit slightly, so a few rounds.
        for (int round = 0; round < 4; ++round)
        {
            float near = 1f, far = 2000f;
            for (int step = 0; step < 32; ++step)
            {
                var mid = 0.5f * (near + far);
                if (ScreenExtent(corners, target, direction, mid, out _, out _))
                    far = mid;
                else
                    near = mid;
            }
            distance = far;
            ScreenExtent(corners, target, direction, distance, out var yMin, out var yMax);
            var view = Matrix.CreateLookAt(target + direction * distance, target, Vector3.Up);
            target += Matrix.Invert(view).Up * (0.5f * (yMin + yMax) * distance * MathF.Tan(FieldOfView * 0.5f));
        }
        _crowdCameraTarget = target;
        _crowdCameraPosition = target + direction * distance;
    }

    /// <summary>Height above the ground the crowd's framing leaves room for: most effects stay under it.</summary>
    private const float CrowdEffectHeight = 4f;

    /// <summary>Fraction of the screen's half-width and half-height the crowd's framing may use.</summary>
    private const float CrowdScreenFill = 0.94f;

    /// <summary>
    /// Whether <paramref name="points"/> fit the screen, seen from <paramref name="distance"/> along
    /// <paramref name="direction"/> from <paramref name="target"/>: within the fill across, and no taller
    /// than it (a vertical pan centres them); with their vertical extent in normalized device coordinates.
    /// </summary>
    private bool ScreenExtent(ReadOnlySpan<Vector3> points, Vector3 target, Vector3 direction, float distance, out float yMin, out float yMax)
    {
        var viewProjection = Matrix.CreateLookAt(target + direction * distance, target, Vector3.Up) * _cameraProjection;
        var x = 0f;
        yMin = float.MaxValue;
        yMax = float.MinValue;
        foreach (var p in points)
        {
            var clip = Vector4.Transform(new Vector4(p, 1f), viewProjection);
            if (clip.W <= NearPlane)
                return false;
            x = MathF.Max(x, MathF.Abs(clip.X / clip.W));
            yMin = MathF.Min(yMin, clip.Y / clip.W);
            yMax = MathF.Max(yMax, clip.Y / clip.W);
        }
        return x <= CrowdScreenFill && yMax - yMin <= 2f * CrowdScreenFill;
    }

    private static Vector3[] Offset(Vector3[] points, Vector3 offset)
    {
        var moved = new Vector3[points.Length];
        for (int i = 0; i < points.Length; ++i)
            moved[i] = points[i] + offset;
        return moved;
    }

    /// <summary>
    /// Where and how a place plays its effect: the ground under it; for travelling effects, where they set
    /// out from and their targets (a fireball has one); its phase in the cycle; and seeds for its variations.
    /// </summary>
    private readonly struct EffectPlace
    {
        public ShowcaseEffect Kind { get; init; }
        public Vector3 Ground { get; init; }
        public Vector3 Start { get; init; }
        public Vector3[] Targets { get; init; }
        public float Phase { get; init; }
        public int Seed { get; init; }
        public float LightSeed { get; init; }
    }

    /// <summary>
    /// What a pooled instance of one kind of effect does (its emitters, its entity and its place in the live
    /// lists are <see cref="EffectStore"/>'s): fired on the shared cycle at its place's phase. Built once at
    /// load, registering its emitters; each spawn resets and places it. The phases run in a fixed order each
    /// frame (fire, update; after the particles, late update, lights, decals, flames).
    /// </summary>
    private abstract class EffectSlot(ShowcaseEffect kind)
    {
        private float _cycleTime;

        public ShowcaseEffect Kind { get; } = kind;

        /// <summary>Where the effect stands, at ground level.</summary>
        public Vector3 Ground { get; private set; }

        /// <summary>When it fires in the cycle; NaN for effects that run continuously.</summary>
        protected virtual float TriggerTime => float.NaN;

        public virtual bool HasLogs => false;

        /// <summary>Resets it to play at <paramref name="place"/> from the start of its cycle (its emitters are already reset).</summary>
        public void Spawn(in EffectPlace place)
        {
            Ground = place.Ground;
            _cycleTime = -FirstCycleDelay - place.Phase;
            OnSpawn(in place);
        }

        /// <summary>Fires the effect if its moment in the cycle came this frame.</summary>
        public void Fire(float deltaTime)
        {
            var previous = _cycleTime;
            _cycleTime += deltaTime;
            if (Reached(previous, _cycleTime, TriggerTime))
                Trigger();
            if (_cycleTime >= CycleLength)
                _cycleTime -= CycleLength;
        }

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
    private sealed class CampfireSlot : EffectSlot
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

        public CampfireSlot(Game game, ShowcaseEffect kind) : base(kind)
        {
            _host = game;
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
                _emitters[i] = game.AddEmitter(in emitters[i]);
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
    private sealed class ProjectileSlot(Game game, ShowcaseEffect kind, ProjectileDefinition definition) : EffectSlot(kind)
    {
        private Vector3 _start, _target;

        public ProjectileEffect Effect { get; } = new(definition, game);

        protected override float TriggerTime => FireballLaunchTime;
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
    private sealed class BurstSlot(Game game, ShowcaseEffect kind, BurstEffectDefinition definition, float triggerTime) : EffectSlot(kind)
    {
        private readonly BurstEffect _effect = new(definition, game);

        protected override float TriggerTime => triggerTime;
        protected override void OnSpawn(in EffectPlace place) => _effect.Reset();
        protected override void Trigger() => _effect.Trigger(Ground, Vector3.Forward, Vector3.Zero);
        public override void Update(float deltaTime) => _effect.Update(deltaTime);
        public override void AddDecals(DecalList decals) => _effect.AddDecals(decals);
    }

    /// <summary>A volley of seeking missiles from the caster, shared among its targets.</summary>
    private sealed class VolleySlot(Game game) : EffectSlot(ShowcaseEffect.MagicMissile)
    {
        private readonly VolleyEffect _effect = new(MagicMissileDefinitions.MagicMissile(), game);
        private readonly Vector3[] _targets = new Vector3[VolleyEffect.MaxTargets];
        private int _targetCount;
        private Vector3 _start;
        private int _seed;   // each cast hunts differently, as in play; replays stay identical

        protected override float TriggerTime => MagicMissileFireTime;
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
    private sealed class ChainSlot(Game game) : EffectSlot(ShowcaseEffect.ChainLightning)
    {
        private readonly ChainLightningEffect _effect = new(LightningDefinitions.ChainLightning(), game);
        private readonly Vector3[] _targets = new Vector3[ChainLightningEffect.MaxTargets];
        private int _targetCount;
        private Vector3 _start;
        private int _seed;   // each cast strikes differently; replays stay identical

        protected override float TriggerTime => ChainLightningFireTime;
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
}
