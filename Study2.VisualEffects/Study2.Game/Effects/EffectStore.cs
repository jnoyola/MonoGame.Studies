using Arch.Core;
using Study2.Game.Particles;

namespace Study2.Game.Effects;

/// <summary>A live effect: its instance's index in the pools.</summary>
public struct EffectInstance
{
    public int Slot;
}

/// <summary>Tag: stopped; emits nothing more, and goes back to its pool once its particles have died.</summary>
public struct Stopping;

/// <summary>
/// The effect pools and the live effects. Each kind of effect (a number; what the kinds are is the game's)
/// has a pool of instances built at load, each with its emitters registered; a live instance is an Arch
/// entity, tagged <see cref="Stopping"/> once stopped. The per-frame loops read flat lists of the live
/// effects and their emitters, kept up to date by <see cref="EffectLifecycleSystem"/> as effects spawn,
/// stop and are released. Data only, beyond building the pools at load.
/// </summary>
public sealed class EffectStore(int kindCount) : IDisposable
{
    private const int MaxEmitters = ParticleStore.MaxEmitters;

    public readonly World World = World.Create();
    public readonly QueryDescription PlayingQuery = new QueryDescription().WithAll<EffectInstance>().WithNone<Stopping>();
    public readonly QueryDescription StoppingQuery = new QueryDescription().WithAll<EffectInstance, Stopping>();

    /// <summary>The kinds are 0 to KindCount - 1.</summary>
    public int KindCount { get; } = kindCount;

    // Every instance, of every kind, built at load: its kind, its emitters (registered together, so
    // consecutive ids), its draw-order instance (BatchStore), and its entity while live.
    public int SlotCount { get; private set; }
    public int[] SlotKind = [];
    public short[] SlotFirstEmitter = [];
    public int[] SlotEmitterCount = [];
    public int[] SlotInstance = [];
    public Entity[] SlotEntity = [];

    // Which use of each instance is current (EffectHandle), counted up as each one ends; from 1, so a default
    // handle matches none.
    public int[] SlotGeneration = [];

    // Each kind's free instances, as a stack (the lowest index on top, so first spawns take the first built).
    public readonly int[][] FreeSlots = new int[kindCount][];
    public readonly int[] FreeSlotCount = new int[kindCount];

    // Each kind's emitters as registered (they are the same for every instance of a kind, built at the
    // origin): what a spawn resets its instance's emitters to.
    public ParticleEmitter[] TemplateEmitters = [];
    public readonly int[] KindTemplateStart = new int[kindCount + 1];

    // The live effects: the playing ones first, then the stopping ones; each one's place in the list (-1:
    // not live). And all their emitters, each one's place in that list.
    public int[] LiveSlots = [];
    public int[] SlotLivePosition = [];
    public int LiveSlotCount;
    public int PlayingSlotCount;
    public readonly short[] LiveEmitters = new short[MaxEmitters];
    public readonly int[] EmitterLivePosition = new int[MaxEmitters];
    public int LiveEmitterCount;

    // The live emitters of each order-independent batch (opaque meshes, distortion), for the draw order:
    // batch b's are BucketEmitters[BucketStart[b] .. + BucketCount[b]], each range as large as the batch's
    // registered emitters. Built once the batches' passes are known (load).
    public readonly int[] BucketStart = new int[MaxEmitters + 1];
    public readonly int[] BucketCount = new int[MaxEmitters];
    public readonly short[] BucketEmitters = new short[MaxEmitters];
    public readonly int[] EmitterBucketPosition = new int[MaxEmitters];
    public bool BucketsBuilt;

    /// <summary>
    /// Builds every kind's pool (load time): <paramref name="capacity"/>[kind] instances each, registered by
    /// <paramref name="register"/>(kind, slot) as instances of the kind's templates, a round of one of each
    /// kind at a time (so the first of each kind come first, in kind order). Then sizes the world's chunks
    /// and recycled ids for every entity the pools can have, so spawning, stopping and releasing allocate
    /// nothing later.
    /// </summary>
    public void Build(int[] capacity, ParticleStore particles, BatchStore batches, Action<int, int> register)
    {
        var total = 0;
        for (int kind = 0; kind < KindCount; ++kind)
            total += capacity[kind];
        SlotCount = total;
        SlotKind = new int[total];
        SlotFirstEmitter = new short[total];
        SlotEmitterCount = new int[total];
        SlotInstance = new int[total];
        SlotEntity = new Entity[total];
        SlotGeneration = new int[total];
        Array.Fill(SlotGeneration, 1);
        LiveSlots = new int[total];
        SlotLivePosition = new int[total];
        Array.Fill(SlotLivePosition, -1);
        var count = 0;
        var rounds = capacity.Max();
        for (int i = 0; i < rounds; ++i)
        {
            for (int kind = 0; kind < KindCount; ++kind)
            {
                if (i >= capacity[kind])
                    continue;
                var first = particles.EmitterCount;
                SlotInstance[count] = batches.BeginTemplate(kind);
                register(kind, count);
                batches.EndTemplate();
                SlotKind[count] = kind;
                SlotFirstEmitter[count] = first;
                SlotEmitterCount[count] = particles.EmitterCount - first;
                ++count;
            }
        }

        // Each kind's emitters as its first instance registered them, and its free list.
        var templates = new List<ParticleEmitter>();
        for (int kind = 0; kind < KindCount; ++kind)
        {
            FreeSlots[kind] = new int[capacity[kind]];
            FreeSlotCount[kind] = 0;
        }
        for (int s = total - 1; s >= 0; --s)
        {
            var kind = SlotKind[s];
            FreeSlots[kind][FreeSlotCount[kind]++] = s;
        }
        for (int kind = 0; kind < KindCount; ++kind)
        {
            KindTemplateStart[kind] = templates.Count;
            if (capacity[kind] == 0)
                continue;
            var first = FreeSlots[kind][FreeSlotCount[kind] - 1];
            for (int k = 0; k < SlotEmitterCount[first]; ++k)
                templates.Add(particles.Emitters[SlotFirstEmitter[first] + k]);
        }
        KindTemplateStart[KindCount] = templates.Count;
        TemplateEmitters = [.. templates];

        for (int s = 0; s < total; ++s)
            SlotEntity[s] = World.Create(new EffectInstance { Slot = s });
        for (int s = 0; s < total; ++s)
            World.Add<Stopping>(SlotEntity[s]);
        for (int s = 0; s < total; ++s)
            World.Destroy(SlotEntity[s]);
        for (int s = 0; s < total; ++s)
        {
            var kind = SlotKind[s];
            if (SlotEmitterCount[s] != SlotEmitterCount[FreeSlots[kind][FreeSlotCount[kind] - 1]])
                throw new InvalidOperationException($"Instances of kind {kind} registered different emitters: a pooled kind must register the same ones every time.");
        }
    }

    public void Dispose() => World.Destroy(World);
}
