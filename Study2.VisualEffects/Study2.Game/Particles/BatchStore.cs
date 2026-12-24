namespace Study2.Game.Particles;

/// <summary>
/// Draw batches and draw-order instances, set up as emitters register (load time).
/// <para>
/// Every emitter belongs to a batch: the emitters registered from the same template (the same emitter of
/// the same kind of effect, in every place that effect stands) share one, so a crowd of a hundred
/// fireballs can draw each of its emitters once, not a hundred times. Where translucent instances must
/// keep their back-to-front order, a batch draws in several runs (<see cref="DrawOrderSystem"/>), each
/// with its particles back to front. One effect alone has one emitter per batch, so it draws exactly as
/// unbatched. Batching by material and render state is how every engine cuts draw calls (Unity's dynamic
/// and SRP batching, Unreal's instanced draws; Niagara draws each emitter's renderer once for all its
/// particles).
/// </para>
/// <para>
/// Instances are the emitters registered together as one effect, each instance's emitters in draw order
/// (SortOrder, then registration), as ranges of one array: translucent draws are ordered by instance.
/// </para>
/// Data only, beyond the setup at load: the systems read it every frame.
/// </summary>
public sealed class BatchStore(ParticleStore particles)
{
    private const int MaxEmitters = ParticleStore.MaxEmitters;

    public readonly short[] EmitterBatch = new short[MaxEmitters];
    /// <summary>Whose settings each batch draws with.</summary>
    public readonly short[] BatchFirstEmitter = new short[MaxEmitters];
    /// <summary>The batches by SortOrder (stable: registration order among equals).</summary>
    public readonly short[] BatchDrawOrder = new short[MaxEmitters];
    public short BatchCount;

    /// <summary>
    /// Each batch's render settings: its first emitter as registered, copied once all are registered, so the
    /// render thread draws from these and never reads the live emitters the game thread is changing (the
    /// fields <see cref="SameRendering"/> compares are fixed at registration). The per-frame part, the volume
    /// normal's centre, goes through the render packet.
    /// </summary>
    public readonly ParticleEmitter[] RenderSettings = new ParticleEmitter[MaxEmitters];

    // What each batch is, once registration is done (Complete).
    public readonly RunPass[] BatchPass = new RunPass[MaxEmitters];
    public readonly ParticleMeshSet?[] BatchMesh = new ParticleMeshSet?[MaxEmitters];
    public readonly bool[] BatchIsSprite = new bool[MaxEmitters];
    /// <summary>Plain sprites (not single-layer): adjacent runs of these join into one draw.</summary>
    public readonly bool[] BatchIsPlainSprite = new bool[MaxEmitters];
    /// <summary>Each sprite batch's outlines (SpriteCutouts): the first one's number, and how many (one per mask cell).</summary>
    public readonly Microsoft.Xna.Framework.Vector2[] BatchCutouts = new Microsoft.Xna.Framework.Vector2[MaxEmitters];

    /// <summary>Whether emitters registered since the batches were completed.</summary>
    public bool Stale { get; private set; }

    // Instances.
    public readonly int[] EmitterInstance = new int[MaxEmitters];
    public int InstanceCount;
    public readonly int[] InstanceEmitterStart = new int[MaxEmitters + 1];
    public readonly short[] InstanceEmitters = new short[MaxEmitters];

    // Templates while effects register (load time only): the kind of effect being registered, how many
    // emitters it has registered so far (so the n-th emitter of every effect of a kind shares a batch), and
    // the instance they belong to.
    private readonly Dictionary<int, short> _templateBatches = [];
    private int _templateKind = -1;
    private int _templateOrdinal;
    private int _templateInstance = -1;

    /// <summary>Starts registering one effect of <paramref name="kind"/>, as an instance of the kind's templates; returns its instance.</summary>
    public int BeginTemplate(int kind)
    {
        _templateKind = kind;
        _templateOrdinal = 0;
        _templateInstance = InstanceCount++;   // everything it registers is one effect instance
        return _templateInstance;
    }

    public void EndTemplate()
    {
        _templateKind = -1;
        _templateInstance = -1;
    }

    /// <summary>A newly registered emitter into its batch and its instance.</summary>
    public void Assign(short id, in ParticleEmitter emitter)
    {
        AssignBatch(id, in emitter);
        EmitterInstance[id] = _templateInstance >= 0 ? _templateInstance : InstanceCount++;
    }

    /// <summary>
    /// Puts a newly registered emitter into its template's batch, else into any batch that renders the
    /// same (so emitters that differ only in how they spawn and move, such as the rings of one effect,
    /// share draws), else a new batch.
    /// </summary>
    private void AssignBatch(short id, in ParticleEmitter emitter)
    {
        var emitters = particles.Emitters;
        var key = _templateKind < 0 ? -1 : _templateKind * 4096 + _templateOrdinal++;
        var existing = (short)-1;
        if (key >= 0
            && _templateBatches.TryGetValue(key, out var templateBatch)
            && SameRendering(in emitters[BatchFirstEmitter[templateBatch]], in emitter))
        {
            existing = templateBatch;
        }
        else
        {
            existing = FindBatchRenderingAs(in emitter);
            if (existing >= 0 && key >= 0)
                _templateBatches.TryAdd(key, existing);
        }
        if (existing >= 0)
        {
            EmitterBatch[id] = existing;
        }
        else
        {
            var batch = BatchCount++;
            BatchFirstEmitter[batch] = id;
            EmitterBatch[id] = batch;
            if (key >= 0)
                _templateBatches.TryAdd(key, batch);
            // Into the draw order after every batch that sorts the same or lower (a stable insertion).
            var at = (int)batch;
            while (at > 0 && emitters[BatchFirstEmitter[BatchDrawOrder[at - 1]]].SortOrder > emitter.SortOrder)
            {
                BatchDrawOrder[at] = BatchDrawOrder[at - 1];
                --at;
            }
            BatchDrawOrder[at] = batch;
        }
        Stale = true;
    }

    /// <summary>
    /// A batch whose emitters render exactly as <paramref name="emitter"/> does, or -1 (load time; O(batches)).
    /// Single-layer emitters keep their own batches: each single-layer draw blends once as one layer, so
    /// merging two would flatten layers that the effect stacks.
    /// </summary>
    private short FindBatchRenderingAs(in ParticleEmitter emitter)
    {
        if (emitter.SingleLayer)
            return -1;
        for (short b = 0; b < BatchCount; ++b)
        {
            ref readonly var first = ref particles.Emitters[BatchFirstEmitter[b]];
            if (!first.SingleLayer && SameRendering(in first, in emitter))
                return b;
        }
        return -1;
    }

    /// <summary>
    /// Whether two emitters draw with the same settings, so one draw serves both: everything the draw
    /// reads from the emitter rather than the particle. A template's instances always do; this guards
    /// against a definition that varies them.
    /// </summary>
    private static bool SameRendering(in ParticleEmitter a, in ParticleEmitter b) =>
        a.OrientationMode == b.OrientationMode
        && a.TextureAsset == b.TextureAsset && a.TextureVariants == b.TextureVariants
        && a.MeshAsset == b.MeshAsset && a.MeshOrientation == b.MeshOrientation && a.MeshPivot == b.MeshPivot
        && a.TranslucentMesh == b.TranslucentMesh
        && Equals(a.Ribbon, b.Ribbon)
        && a.Emissive == b.Emissive && a.EmissiveOpacity == b.EmissiveOpacity && a.Distortion == b.Distortion
        && a.Lit == b.Lit && a.MaskBump == b.MaskBump && a.Specular == b.Specular && a.Smoothness == b.Smoothness
        && a.Transmission == b.Transmission && a.TransmissionAmbient == b.TransmissionAmbient && a.Reflectivity == b.Reflectivity
        && a.VolumeNormalShape == b.VolumeNormalShape && a.VolumeNormalRadius == b.VolumeNormalRadius && a.VolumeNormalAmount == b.VolumeNormalAmount
        && a.SoftDistance == b.SoftDistance && a.SingleLayer == b.SingleLayer && a.SortOrder == b.SortOrder
        && a.HeatBands == b.HeatBands && a.Incandescence == b.Incandescence && a.HeatPalette.Equals(b.HeatPalette)
        && a.EdgeHardness == b.EdgeHardness && a.NoiseStrength == b.NoiseStrength && a.NoiseScale == b.NoiseScale
        && a.Erosion.Equals(b.Erosion) && a.Heat.Equals(b.Heat);

    /// <summary>
    /// Once registration is done and the meshes are loaded (load time): copies each batch's render
    /// settings, works out what each batch is and lists each instance's emitters. False if nothing changed.
    /// </summary>
    /// <param name="emitterMeshes">Each emitter's mesh set, null for sprites and ribbons.</param>
    public bool Complete(ParticleMeshSet?[] emitterMeshes)
    {
        if (!Stale)
            return false;
        Stale = false;
        var emitters = particles.Emitters;
        for (int b = 0; b < BatchCount; ++b)
        {
            var first = BatchFirstEmitter[b];
            RenderSettings[b] = emitters[first];
            ref readonly var e = ref RenderSettings[b];
            BatchMesh[b] = emitterMeshes[first];
            BatchIsSprite[b] = emitters[first].Ribbon is null && emitterMeshes[first] is null;
            BatchIsPlainSprite[b] = e.Ribbon is null && e.MeshAsset is null && !e.SingleLayer;
            // Solid meshes draw in the opaque pass, writing depth; distortion in its own pass.
            var opaqueMesh = emitterMeshes[first] is not null
                && !emitters[first].SingleLayer
                && !emitters[first].TranslucentMesh
                && emitters[first].Emissive <= 0f;
            BatchPass[b] = opaqueMesh ? RunPass.OpaqueMesh
                : e.Distortion != 0f ? RunPass.Distortion
                : RunPass.Translucent;
        }
        UpdateInstanceLists();
        return true;
    }

    /// <summary>Lists each instance's emitters in draw order (load time).</summary>
    private void UpdateInstanceLists()
    {
        var emitters = particles.Emitters;
        var emitterCount = particles.EmitterCount;
        Array.Clear(InstanceEmitterStart, 0, InstanceCount + 1);
        for (int id = 0; id < emitterCount; ++id)
            ++InstanceEmitterStart[EmitterInstance[id] + 1];
        for (int i = 0; i < InstanceCount; ++i)
            InstanceEmitterStart[i + 1] += InstanceEmitterStart[i];
        var fill = new int[InstanceCount];   // each instance's next place
        Array.Copy(InstanceEmitterStart, fill, InstanceCount);
        for (short id = 0; id < emitterCount; ++id)
            InstanceEmitters[fill[EmitterInstance[id]]++] = id;
        // Within each instance, by SortOrder (stable: registration order among equals).
        for (int i = 0; i < InstanceCount; ++i)
        {
            for (int k = InstanceEmitterStart[i] + 1; k < InstanceEmitterStart[i + 1]; ++k)
            {
                var id = InstanceEmitters[k];
                var order = emitters[id].SortOrder;
                var at = k;
                while (at > InstanceEmitterStart[i] && emitters[InstanceEmitters[at - 1]].SortOrder > order)
                {
                    InstanceEmitters[at] = InstanceEmitters[at - 1];
                    --at;
                }
                InstanceEmitters[at] = id;
            }
        }
    }
}
