using Microsoft.Xna.Framework;
using Study2.Game.Effects;
using Study2.Game.Particles;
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
internal sealed class Testbed
{
    // Two staggered rows (a block a stress test can repeat) that extend stage 2.1's line. The front row
    // is the 2.1 line at its 8 u spacing, now holding the stage's incandescent fireball and campfire in
    // 2.1's places, then the blink. Each back-row effect sits behind and to the right of its partner:
    // the toon fireball and campfire behind their incandescent versions, the larger geyser behind the
    // blink. The overview camera looks along +Z, so screen-left is +X. The fireball lanes run diagonally
    // toward the back-right, so two parallel lanes are (depth - shift) / sqrt(2) apart: 9 u back and
    // 3 u right keeps the back lane ~4.2 u behind the front target, clear of the front explosion
    // (radius ~2.5). Later stages continue both rows to the right.
    private static readonly Vector3 BackRowOffset = new(-3f, 0f, 9f);
    private static readonly Vector3 FlightPath = new(-17, 0, 17);           // start to target, diagonal across the view
    public static readonly Vector3 PyroFireballTarget = new(4f, 1f, 0f);
    public static readonly Vector3 PyroFireballStart = PyroFireballTarget - FlightPath;
    public static readonly Vector3 ToonFireballTarget = PyroFireballTarget + BackRowOffset;
    public static readonly Vector3 ToonFireballStart = ToonFireballTarget - FlightPath;
    public static readonly Vector3 PyroCampfirePosition = new(-4f, 0f, 0f);
    public static readonly Vector3 ToonCampfirePosition = PyroCampfirePosition + BackRowOffset;
    // The blink's arrival sits 0.5 u left (on screen) of its grid point, x -12, and it departs 2 u further
    // left: placed by eye, since the arrival's glow and shockwaves read as the effect's centre.
    private static readonly Vector3 BlinkGridPoint = new(-12f, 0f, 0f);
    public static readonly Vector3 BlinkPosition = BlinkGridPoint + new Vector3(0.5f, 0f, 0f);
    public static readonly Vector3 GeyserPosition = BlinkGridPoint + BackRowOffset;
    // Earth Slam and Frost Nova are placed by eye around the -20 grid point, for even spacing on screen.
    public static readonly Vector3 EarthSlamPosition = new(-18.5f, 0f, 0f);
    public static readonly Vector3 FrostNovaPosition = new(-25f, 0f, 9f);
    // Magic Missile extends the back row to the right, cast from the foreground away from the overview
    // camera so its fan opens across the screen; its volley is shared among three targets spread across
    // the lane's end.
    public static readonly Vector3 MagicMissileStart = new(-33.5f, 1.2f, -3f);
    public static readonly Vector3 MagicMissileTarget = new(-33.5f, 1.2f, 9f);   // the middle target (camera framing)
    private static readonly Vector3[] MagicMissileTargets =
        [new(-31f, 1.2f, 8f), new(-33.5f, 1.2f, 9.5f), new(-36f, 1.2f, 8f)];
    // Chain Lightning extends the front row to the right: cast from the foreground, it leaps through three
    // targets zigzagging away from the caster.
    public static readonly Vector3 ChainLightningStart = new(-26.5f, 1.5f, -9f);
    public static readonly Vector3[] ChainLightningTargets =
        [new(-25f, 1.2f, -3.5f), new(-28.5f, 1.2f, -0.5f), new(-25.5f, 1.2f, 2.5f)];

    /// <summary>What the showcase's strikes hit, marked by posts while the showcase plays.</summary>
    public static readonly Vector3[] StrikeTargets = [.. MagicMissileTargets, .. ChainLightningTargets];

    // The one-shot effects replay on one shared cycle, each offset so its peak lands on the same beat
    // (0.8 s into the cycle): the explosions at their fullest, the geyser's column at full height with
    // its crest spraying outward, and the blink's arrival with both shockwaves out.
    public const float CycleLength = 3f;
    public const float FirstCycleDelay = 1f;
    private const float GeyserTriggerTime = 0f;     // its crest blooms ~0.7 s after the trigger
    public const float FireballLaunchTime = 0.2f;  // the explosions peak ~0.6 s after launch
    private const float BlinkTriggerTime = 0.5f;    // its arrival peaks ~0.3 s after the trigger
    private const float FrostNovaTriggerTime = 0.5f;  // its spikes are up and its mist wave out on the beat
    public const float MagicMissileFireTime = CycleLength - 0.3f;  // ~1 s flights: fired late in the cycle before
    public const float ChainLightningFireTime = 0.8f;  // instant: the first target is struck on the beat
    private const float EarthSlamTriggerTime = 0.05f; // erupts 0.42 s after the trigger, so its rocks are spread near the top of their arc on the beat

    public const int EffectKindCount = 10;

    // R cycles through these: the showcase alone, then the crowd at each size.
    private static readonly int[] CrowdSizes = [0, 100, 250, 500, 1000];

    // The crowd's grid, as Study 1's (40 by 25, 1000 places). Neighbours are 4 u apart, so the larger
    // effects (a slam's rocks, a nova's ring, a campfire's smoke) overlap at their edges, as in a crowd.
    public const int CrowdColumns = 40;
    public const int CrowdRows = 25;
    private const int CrowdCapacity = CrowdColumns * CrowdRows;
    public const float CrowdSpacing = 4f;

    // The crowd's travelling effects fly a short way across their own place instead of the showcase's
    // long lanes, so they stay among their neighbours.
    private const float CrowdFireballLane = 8f;
    private static readonly Vector3 CrowdMissileStart = new(0f, 1.2f, -2.5f);
    private static readonly Vector3[] CrowdMissileTargets = [new(-2f, 1.2f, 2.5f), new(0f, 1.2f, 3f), new(2f, 1.2f, 2.5f)];
    private static readonly Vector3 CrowdLightningStart = new(0f, 1.5f, -3f);
    private static readonly Vector3[] CrowdLightningTargets = [new(1.5f, 1.2f, -0.5f), new(-1.5f, 1.2f, 1f), new(1f, 1.2f, 2.5f)];

    private readonly IParticleHost _host;
    private readonly EffectLifecycleSystem _effectLifecycleSystem;

    // The places: the showcase's, then the crowd's (nearest the centre first); each one's playing
    // effect (its instance in the pool), or -1.
    private readonly EffectPlace[] _places;
    private readonly int[] _placeSlot;
    private readonly int _showcasePlaceCount;
    private int _crowdSizeIndex;
    private ShowcaseEffect _soloEffect = ShowcaseEffect.All;

    /// <summary>
    /// Lays out the places, builds each kind's pool with an <see cref="EffectSlot"/> per instance (each
    /// registering its emitters through <paramref name="host"/>), and plays the showcase.
    /// </summary>
    public Testbed(IParticleHost host, EffectStore effectStore, ParticleStore particleStore, BatchStore batchStore, EffectLifecycleSystem effectLifecycleSystem)
    {
        _host = host;
        _effectLifecycleSystem = effectLifecycleSystem;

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
        var slots = new EffectSlot[capacity.Sum()];
        effectStore.Build(capacity, particleStore, batchStore, (kind, slot) => slots[slot] = CreateSlot((ShowcaseEffect)kind));
        Slots = slots;
        _effectLifecycleSystem.Initialize();
        ApplySettings();
    }

    /// <summary>Each pooled instance's behaviour, by its index in the pools (<see cref="EffectStore"/>).</summary>
    public EffectSlot[] Slots { get; }

    private int CrowdSize => CrowdSizes[_crowdSizeIndex];

    /// <summary>Whether the crowd plays (at any size) rather than the showcase.</summary>
    public bool CrowdShown => CrowdSize > 0;

    /// <summary>Effects shown, for the HUD.</summary>
    public int EffectCount => CrowdShown ? CrowdSize : _showcasePlaceCount;

    /// <summary>The kind playing alone (1 to 10, in <see cref="ShowcaseEffect"/> order), or 0 for all, for the HUD.</summary>
    public int SoloEffect => (int)_soloEffect;

    /// <summary>How many strike targets are marked: all with the showcase; none with the crowd, whose strikes hit open ground.</summary>
    public int TargetMarkerCount => CrowdShown ? 0 : StrikeTargets.Length;

    /// <summary>An instance of <paramref name="kind"/> for its pool, registering its emitters at the origin (load time).</summary>
    private EffectSlot CreateSlot(ShowcaseEffect kind) => kind switch
    {
        ShowcaseEffect.ToonCampfire or ShowcaseEffect.PyroCampfire => new CampfireSlot(_host, kind),
        ShowcaseEffect.ToonFireball => new ProjectileSlot(_host, kind, SpellDefinitions.Fireball()),
        ShowcaseEffect.PyroFireball => new ProjectileSlot(_host, kind, SpellDefinitions.FireballPyro()),
        ShowcaseEffect.WaterGeyser => new BurstSlot(_host, kind, WaterDefinitions.WaterGeyser(), GeyserTriggerTime),
        ShowcaseEffect.ArcaneBlink => new BurstSlot(_host, kind, ArcaneDefinitions.ArcaneBlink(), BlinkTriggerTime),
        ShowcaseEffect.EarthSlam => new BurstSlot(_host, kind, EarthDefinitions.EarthSlam(), EarthSlamTriggerTime),
        ShowcaseEffect.FrostNova => new BurstSlot(_host, kind, FrostDefinitions.FrostNova(), FrostNovaTriggerTime),
        ShowcaseEffect.MagicMissile => new VolleySlot(_host),
        ShowcaseEffect.ChainLightning => new ChainSlot(_host),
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

    /// <summary>The next crowd size (R): the showcase alone, then the crowd at each size.</summary>
    public void NextCrowdSize()
    {
        _crowdSizeIndex = (_crowdSizeIndex + 1) % CrowdSizes.Length;
        ApplySettings();
    }

    /// <summary>The next kind to play alone (E), or all.</summary>
    public void NextSoloEffect()
    {
        _soloEffect = (ShowcaseEffect)(((int)_soloEffect + 1) % (EffectKindCount + 1));
        ApplySettings();
    }

    /// <summary>
    /// Plays the showcase or the crowd at the chosen size, of the chosen kinds; on a key press only. Places
    /// that stop playing stop their effects, then places that start playing spawn theirs, in place order;
    /// places that play on keep theirs.
    /// </summary>
    private void ApplySettings()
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
            Slots[slot].Spawn(in _places[p]);
            _placeSlot[p] = slot;
        }
    }

    /// <summary>Whether place <paramref name="p"/> plays: the showcase's with no crowd, else the crowd's first <paramref name="crowd"/>; of the chosen kinds.</summary>
    private bool Plays(int p, int crowd) =>
        (p < _showcasePlaceCount ? crowd == 0 : p - _showcasePlaceCount < crowd)
        && (_soloEffect == ShowcaseEffect.All || _soloEffect == _places[p].Kind);

    /// <summary>A showcase fireball, while its place plays (the chase cameras follow it).</summary>
    public ProjectileEffect? ShowcaseFireball(ShowcaseEffect kind)
    {
        for (int p = 0; p < _showcasePlaceCount; ++p)
            if (_places[p].Kind == kind && _placeSlot[p] >= 0)
                return ((ProjectileSlot)Slots[_placeSlot[p]]).Effect;
        return null;
    }

    /// <summary>The ground the whole crowd grid covers, every place's cell included, at any crowd size.</summary>
    public void CrowdBounds(out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        for (int i = 0; i < CrowdCapacity; ++i)
        {
            var ground = _places[_showcasePlaceCount + i].Ground;
            min = Vector3.Min(min, ground);
            max = Vector3.Max(max, ground);
        }
        var half = new Vector3(CrowdSpacing * 0.5f, 0f, CrowdSpacing * 0.5f);
        min -= half;
        max += half;
    }

    private static Vector3[] Offset(Vector3[] points, Vector3 offset)
    {
        var moved = new Vector3[points.Length];
        for (int i = 0; i < points.Length; ++i)
            moved[i] = points[i] + offset;
        return moved;
    }
}
