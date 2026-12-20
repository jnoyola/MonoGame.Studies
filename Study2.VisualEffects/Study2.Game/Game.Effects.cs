using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Spells;
using Study2.Game.Vfx;

namespace Study2.Game;

/// <summary>
/// The effects in the scene, each in a slot that places it and plays it on the shared cycle. The
/// showcase is ten slots laid out by hand; the crowd is a grid of up to 1000 more, packed tightly and
/// filled from the centre (R), as the load for performance work, as Study 1 packed 1000 animated
/// characters. Any one kind of effect can play alone everywhere (E) to single out its cost. Every slot
/// is registered at load (emitters are never registered per frame); a slot that isn't shown fires
/// nothing more, and what it already has in flight plays out.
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


    private EffectSlot[] _slots = [];
    // The shown slots, for the per-frame loops (UpdateShownLists).
    private EffectSlot[] _shownSlots = [];
    private int _shownSlotCount;
    private int _showcaseSlotCount;
    private ProjectileEffect _showcaseToonFireball = null!;
    private ProjectileEffect _showcasePyroFireball = null!;
    private int _crowdSizeIndex;
    private ShowcaseEffect _soloEffect = ShowcaseEffect.All;
    private Vector3 _crowdCameraPosition;
    private Vector3 _crowdCameraTarget;

    private int CrowdSize => CrowdSizes[_crowdSizeIndex];
    private bool CrowdShown => CrowdSize > 0;

    /// <summary>Effects shown, for the HUD.</summary>
    public int EffectCount => CrowdShown ? CrowdSize : _showcaseSlotCount;

    /// <summary>The kind playing alone (1 to 10, in <see cref="ShowcaseEffect"/> order), or 0 for all, for the HUD.</summary>
    public int SoloEffect => (int)_soloEffect;

    private void CreateEffects()
    {
        // The showcase first, in its original order, so its emitters register exactly as before.
        EffectSlot[] showcase =
        [
            AsTemplate(ShowcaseEffect.ToonCampfire, () => new CampfireSlot(this, ShowcaseEffect.ToonCampfire, ToonCampfirePosition, 0f, lightSeed: 3f)),
            AsTemplate(ShowcaseEffect.PyroCampfire, () => new CampfireSlot(this, ShowcaseEffect.PyroCampfire, PyroCampfirePosition, 0f, lightSeed: 7f)),
            AsTemplate(ShowcaseEffect.ToonFireball, () => new ProjectileSlot(this, ShowcaseEffect.ToonFireball, SpellDefinitions.Fireball(), ToonFireballStart, ToonFireballTarget, 0f)),
            AsTemplate(ShowcaseEffect.PyroFireball, () => new ProjectileSlot(this, ShowcaseEffect.PyroFireball, SpellDefinitions.FireballPyro(), PyroFireballStart, PyroFireballTarget, 0f)),
            AsTemplate(ShowcaseEffect.WaterGeyser, () => new BurstSlot(this, ShowcaseEffect.WaterGeyser, WaterDefinitions.WaterGeyser(), GeyserPosition, GeyserTriggerTime, 0f)),
            AsTemplate(ShowcaseEffect.ArcaneBlink, () => new BurstSlot(this, ShowcaseEffect.ArcaneBlink, ArcaneDefinitions.ArcaneBlink(), BlinkPosition, BlinkTriggerTime, 0f)),
            AsTemplate(ShowcaseEffect.EarthSlam, () => new BurstSlot(this, ShowcaseEffect.EarthSlam, EarthDefinitions.EarthSlam(), EarthSlamPosition, EarthSlamTriggerTime, 0f)),
            AsTemplate(ShowcaseEffect.FrostNova, () => new BurstSlot(this, ShowcaseEffect.FrostNova, FrostDefinitions.FrostNova(), FrostNovaPosition, FrostNovaTriggerTime, 0f)),
            AsTemplate(ShowcaseEffect.MagicMissile, () => new VolleySlot(this, MagicMissileStart, MagicMissileTargets, 0f, seed: 0)),
            AsTemplate(ShowcaseEffect.ChainLightning, () => new ChainSlot(this, ChainLightningStart, ChainLightningTargets, 0f, seed: 0)),
        ];
        _showcaseToonFireball = ((ProjectileSlot)showcase[2]).Effect;
        _showcasePyroFireball = ((ProjectileSlot)showcase[3]).Effect;
        _showcaseSlotCount = showcase.Length;

        _slots = new EffectSlot[showcase.Length + CrowdCapacity];
        showcase.CopyTo(_slots, 0);
        var places = CrowdPlaces();
        for (int i = 0; i < places.Length; ++i)
        {
            var place = places[i];
            var index = i;
            _slots[showcase.Length + i] = AsTemplate((ShowcaseEffect)(place.W + 1), () => CreateCrowdSlot(place, index));
        }
        ApplyEffectSettings();
    }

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

    private EffectSlot CreateCrowdSlot(Vector4 place, int index)
    {
        var ground = new Vector3(place.X, 0f, place.Z);
        // Spread over the cycle by the golden ratio (even for any count), so the crowd's peaks don't all
        // land on one frame: a steadier load, as a crowd of casters gives.
        var phase = index * 0.618034f % 1f * CycleLength;
        var fireballTarget = ground + Vector3.Up;
        var fireballStart = fireballTarget - Vector3.Normalize(FlightPath) * CrowdFireballLane;
        return (ShowcaseEffect)(place.W + 1) switch
        {
            ShowcaseEffect.ToonCampfire => new CampfireSlot(this, ShowcaseEffect.ToonCampfire, ground, phase, lightSeed: 11f + index),
            ShowcaseEffect.PyroCampfire => new CampfireSlot(this, ShowcaseEffect.PyroCampfire, ground, phase, lightSeed: 11f + index),
            ShowcaseEffect.ToonFireball => new ProjectileSlot(this, ShowcaseEffect.ToonFireball, SpellDefinitions.Fireball(), fireballStart, fireballTarget, phase),
            ShowcaseEffect.PyroFireball => new ProjectileSlot(this, ShowcaseEffect.PyroFireball, SpellDefinitions.FireballPyro(), fireballStart, fireballTarget, phase),
            ShowcaseEffect.WaterGeyser => new BurstSlot(this, ShowcaseEffect.WaterGeyser, WaterDefinitions.WaterGeyser(), ground, GeyserTriggerTime, phase),
            ShowcaseEffect.ArcaneBlink => new BurstSlot(this, ShowcaseEffect.ArcaneBlink, ArcaneDefinitions.ArcaneBlink(), ground, BlinkTriggerTime, phase),
            ShowcaseEffect.EarthSlam => new BurstSlot(this, ShowcaseEffect.EarthSlam, EarthDefinitions.EarthSlam(), ground, EarthSlamTriggerTime, phase),
            ShowcaseEffect.FrostNova => new BurstSlot(this, ShowcaseEffect.FrostNova, FrostDefinitions.FrostNova(), ground, FrostNovaTriggerTime, phase),
            ShowcaseEffect.MagicMissile => new VolleySlot(this, ground + CrowdMissileStart, Offset(CrowdMissileTargets, ground), phase, seed: 1000 * (index + 1)),
            _ => new ChainSlot(this, ground + CrowdLightningStart, Offset(CrowdLightningTargets, ground), phase, seed: 1000 * (index + 1)),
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
    /// Lists the shown slots and the emitters of shown effects for the per-frame loops, so effects that are
    /// placed but hidden cost no per-frame work, however many there are: as engines tick only active
    /// systems (Niagara doesn't tick inactive systems; Unity doesn't update particle systems that aren't
    /// playing). Hidden effects' particles finish their lives unseen. On a key press only.
    /// <paramref name="everything"/>: every effect, as if all were shown (load-time prewarming).
    /// </summary>
    private void UpdateShownLists(bool everything = false)
    {
        if (_shownSlots.Length != _slots.Length)
            _shownSlots = new EffectSlot[_slots.Length];
        _shownSlotCount = 0;
        Array.Fill(_instanceShown, true, 0, _instanceCount);   // emitters outside any slot always tick
        foreach (var slot in _slots)
        {
            var shown = everything || slot.Shown;
            if (slot.Instance >= 0)
                _instanceShown[slot.Instance] = shown;
            if (shown)
                _shownSlots[_shownSlotCount++] = slot;
        }
        _tickedEmitterCount = 0;
        for (short id = 0; id < _nextEmitterId; ++id)
            if (_instanceShown[_emitterInstance[id]])
                _tickedEmitters[_tickedEmitterCount++] = id;
    }

    /// <summary>Shows the showcase or the crowd at the chosen size, playing the chosen kinds; on a key press only.</summary>
    private void ApplyEffectSettings()
    {
        var crowd = CrowdSize;
        for (int i = 0; i < _slots.Length; ++i)
            _slots[i].Show(i < _showcaseSlotCount ? crowd == 0 : i - _showcaseSlotCount < crowd, _soloEffect);
        UpdateShownLists();
        _targetMarkerCount = crowd == 0 ? _targetMarkers.Capacity : 0;   // the crowd's strikes hit open ground
        if (crowd > 0)
            FrameCrowd();
        Window.Title = $"Study 2: {EffectCount} effects, " + (_soloEffect == ShowcaseEffect.All ? "all kinds" : $"{_soloEffect} alone")
            + (Deferred ? ", deferred lighting" : ", forward lighting")
            + (UseGameThread ? ", game thread" : ", one thread");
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
            var ground = _slots[_showcaseSlotCount + i].Ground;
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
    /// One effect placed in the scene, fired on the shared cycle at its own phase. The phases run in a
    /// fixed order each frame (fire, update; after the particles, late update, lights, decals, flames),
    /// so the showcase plays exactly as it did before slots.
    /// </summary>
    private abstract class EffectSlot(ShowcaseEffect kind, Vector3 ground, float phase)
    {
        private float _cycleTime = -FirstCycleDelay - phase;

        public ShowcaseEffect Kind { get; } = kind;

        /// <summary>Where the effect stands, at ground level.</summary>
        public Vector3 Ground { get; } = ground;

        public bool Shown { get; private set; }

        /// <summary>The effect instance its emitters belong to (Game.DrawOrder.cs); -1 until registered.</summary>
        public int Instance { get; set; } = -1;

        /// <summary>Whether it fires: shown, and its kind is playing.</summary>
        protected bool Plays { get; private set; }

        /// <summary>When it fires in the cycle; NaN for effects that run continuously.</summary>
        protected virtual float TriggerTime => float.NaN;

        public virtual bool HasLogs => false;

        public void Show(bool shown, ShowcaseEffect solo)
        {
            Shown = shown;
            Plays = shown && (solo == ShowcaseEffect.All || solo == Kind);
            OnShow();
        }

        /// <summary>Fires the effect if its moment in the cycle came this frame.</summary>
        public void Fire(float deltaTime)
        {
            var previous = _cycleTime;
            _cycleTime += deltaTime;
            if (Plays && Reached(previous, _cycleTime, TriggerTime))
                Trigger();
            if (_cycleTime >= CycleLength)
                _cycleTime -= CycleLength;
        }

        protected virtual void OnShow() { }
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
        private readonly IParticleHost _host;
        private readonly BillboardFlameComponent2? _flame;
        private readonly short[] _emitters;
        private EffectLight _light;

        public CampfireSlot(Game game, ShowcaseEffect kind, Vector3 ground, float phase, float lightSeed) : base(kind, ground, phase)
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
                    Position = ground + new Vector3(0, 0.15f, 0),
                    Scale = new Vector2(1.75f, 2.5f),
                    BillboardMode = FlameBillboardMode.ViewAligned,
                    HeatTurbulence = 1f,
                };
            }
            _emitters = Register(game, kind == ShowcaseEffect.ToonCampfire ? CampfireDefinitions.Toon(ground) : CampfireDefinitions.Pyro(ground));
            // The fire's light on its logs and the ground: a warm, slowly flickering point light in the flame.
            _light = new EffectLight(new EffectLightDefinition
            {
                Color = new Vector3(1.0f, 0.4f, 0.12f) * 1.2f,
                Radius = 7f,
                Flicker = 0.25f,
                FlickerFrequency = 5f,
            }, lightSeed);
            _light.Start(ground + new Vector3(0f, 0.9f, 0f));
        }

        public override bool HasLogs => true;

        protected override void OnShow()
        {
            foreach (var id in _emitters)
                _host.Emitter(id).IsActive = Plays;
        }

        public override void Initialize(ContentManager content) => _flame?.Initialize(content);

        public override void LateUpdate(float deltaTime)
        {
            _flame?.Update(deltaTime);
            _light.Update(deltaTime);
        }

        public override void AddLights(PointLightList lights)
        {
            if (Plays)
                _light.AddTo(lights);
        }

        public override void AddFlames(FlameList flames, Vector3 cameraPosition, Matrix view)
        {
            if (Plays)
                _flame?.Record(flames, cameraPosition, view);
        }

        private static short[] Register(Game game, ParticleEmitter[] emitters)
        {
            var ids = new short[emitters.Length];
            for (int i = 0; i < emitters.Length; ++i)
                ids[i] = game.AddEmitter(in emitters[i]);
            return ids;
        }
    }

    /// <summary>A fireball launched down its lane, exploding at the target.</summary>
    private sealed class ProjectileSlot(Game game, ShowcaseEffect kind, ProjectileDefinition definition, Vector3 start, Vector3 target, float phase)
        : EffectSlot(kind, target - Vector3.Up, phase)
    {
        public ProjectileEffect Effect { get; } = new(definition, game);

        protected override float TriggerTime => FireballLaunchTime;
        protected override void Trigger() => Effect.Launch(start, target);
        public override void Initialize(ContentManager content) => Effect.Initialize(content);
        public override void Update(float deltaTime) => Effect.Update(deltaTime);
        public override void AddLights(PointLightList lights) => Effect.AddLights(lights);
        public override void AddDecals(DecalList decals) => Effect.AddDecals(decals);
        public override void AddFlames(FlameList flames, Vector3 cameraPosition, Matrix view) => Effect.AddFlames(flames, cameraPosition, view);
    }

    /// <summary>A one-shot burst in place: the geyser, the blink, the slam and the nova.</summary>
    private sealed class BurstSlot(Game game, ShowcaseEffect kind, BurstEffectDefinition definition, Vector3 position, float triggerTime, float phase)
        : EffectSlot(kind, position, phase)
    {
        private readonly BurstEffect _effect = new(definition, game);

        protected override float TriggerTime => triggerTime;
        protected override void Trigger() => _effect.Trigger(Ground, Vector3.Forward, Vector3.Zero);
        public override void Update(float deltaTime) => _effect.Update(deltaTime);
        public override void AddDecals(DecalList decals) => _effect.AddDecals(decals);
    }

    /// <summary>A volley of seeking missiles from the caster, shared among its targets.</summary>
    private sealed class VolleySlot(Game game, Vector3 start, Vector3[] targets, float phase, int seed)
        : EffectSlot(ShowcaseEffect.MagicMissile, new Vector3(start.X, 0f, start.Z), phase)
    {
        private readonly VolleyEffect _effect = new(MagicMissileDefinitions.MagicMissile(), game);
        private int _seed = seed;   // each cast hunts differently, as in play; replays stay identical

        protected override float TriggerTime => MagicMissileFireTime;
        protected override void Trigger() => _effect.Fire(start, targets, _seed++);
        public override void Initialize(ContentManager content) => _effect.Initialize(content);
        public override void Update(float deltaTime) => _effect.Update(deltaTime);
        public override void AddLights(PointLightList lights) => _effect.AddLights(lights);
    }

    /// <summary>Chain lightning from the caster, leaping through its targets.</summary>
    private sealed class ChainSlot(Game game, Vector3 start, Vector3[] targets, float phase, int seed)
        : EffectSlot(ShowcaseEffect.ChainLightning, new Vector3(start.X, 0f, start.Z), phase)
    {
        private readonly ChainLightningEffect _effect = new(LightningDefinitions.ChainLightning(), game);
        private int _seed = seed;   // each cast strikes differently; replays stay identical

        protected override float TriggerTime => ChainLightningFireTime;
        protected override void Trigger() => _effect.Fire(start, targets, _seed++);
        public override void Update(float deltaTime) => _effect.Update(deltaTime);
        public override void AddLights(PointLightList lights) => _effect.AddLights(lights);
    }
}
