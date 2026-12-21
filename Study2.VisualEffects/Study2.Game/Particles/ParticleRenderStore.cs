using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Rendering;

namespace Study2.Game.Particles;

/// <summary>
/// The particles' GPU resources, loaded once (render thread): the particle and mesh shaders with their
/// parameters looked up once, the per-frame vertex buffers, each emitter's mask texture and mesh set, and the
/// shared sprite material: every batch's render settings as one row of a float texture (the material table)
/// and its shape mask as a place in one <see cref="SpriteAtlas"/>, so each sprite vertex carries its batch's
/// number and the pixel shader reads its settings from the table. Sprites of any template can then share a
/// draw. This is the material-instance data model of bindless and "uber shader" particle renderers:
/// per-particle material indices into a table of parameters, one shader for many looks (Unity VFX Graph and
/// Niagara GPU particles read per-particle attributes from buffers; MonoGame on OpenGL has no buffer
/// textures, so the table is a float texture, as the light lists are). Data only, beyond loading it:
/// <see cref="ParticleRenderSystem"/> draws with it.
/// </summary>
public sealed class ParticleRenderStore : IDisposable
{
    /// <summary>
    /// Texels (float4) a material takes, in this order (Particle.fx reads them by these columns):
    /// 0: emissive, emissive opacity, lit (0/1), soft distance.
    /// 1: the mask's atlas rect (xy offset, zw scale; zw = 0: no mask, the round falloff).
    /// 2: mask variants, alpha clip (single layer), heat bands (0/1), incandescence.
    /// 3: volume normal radius (0 = off), volume normal amount, shape (0 sphere, 1 cylinder), mask bump.
    /// 4: specular strength, specular exponent, transmission from the key, ambient transmission.
    /// 5: reflectivity, distortion, unused, unused.
    /// 6..9: the heat palette, outer to core.
    /// </summary>
    public const int MaterialTexels = 10;

    public Effect ParticleEffect { get; private set; } = null!;
    public ParticleEffectParameters ParticleParameters { get; private set; } = null!;
    public EffectTechnique SpriteTechnique { get; private set; } = null!;
    public EffectTechnique SpriteDistortionTechnique { get; private set; } = null!;
    public EffectTechnique RibbonTechnique { get; private set; } = null!;
    // Rewritten whole once a frame (discarding the last frame's), so dynamic.
    public DynamicVertexBuffer SpriteVertexBuffer { get; private set; } = null!;
    public readonly VertexBufferBinding[] SpriteVertexBindings = new VertexBufferBinding[2];
    public DynamicVertexBuffer RibbonVertexBuffer { get; private set; } = null!;

    public Effect MeshEffect { get; private set; } = null!;
    public MeshEffectParameters MeshParameters { get; private set; } = null!;
    public DynamicVertexBuffer MeshInstanceBuffer { get; private set; } = null!;
    public readonly VertexBufferBinding[] MeshBindings = new VertexBufferBinding[2];
    /// <summary>The mesh set whose positions the mesh shader holds (they upload only when it changes).</summary>
    public ParticleMeshSet? MeshPositionsSet;

    /// <summary>Each emitter's shape mask (<see cref="ParticleEmitter.TextureAsset"/>).</summary>
    public readonly Texture2D?[] EmitterTextures = new Texture2D?[ParticleStore.MaxEmitters];
    /// <summary>Each mesh emitter's mesh set, loaded once per asset and shared.</summary>
    public readonly ParticleMeshSet?[] EmitterMeshes = new ParticleMeshSet?[ParticleStore.MaxEmitters];

    public readonly SpriteAtlas SpriteAtlas = new();
    public readonly SpriteCutouts SpriteCutouts = new();
    public Texture2D? MaterialTable { get; private set; }

    // Each single-layer draw gets its own stencil value (ParticleRenderSystem); the states are created once,
    // on first use. There are 255 values (0 is the cleared one).
    public readonly DepthStencilState?[] SingleLayerStencils = new DepthStencilState?[255];

    /// <summary>Loads the shaders, buffers, masks and meshes (load time; allocates).</summary>
    public void Load(GraphicsDevice device, ContentManager content, ParticleStore particles)
    {
        ParticleEffect = content.Load<Effect>("Effects/Particle");
        ParticleParameters = new ParticleEffectParameters(ParticleEffect);
        SpriteTechnique = ParticleEffect.Techniques["ParticleEffect_Sprite"];
        SpriteDistortionTechnique = ParticleEffect.Techniques["ParticleEffect_Sprite_Distortion"];
        SpriteVertexBuffer = new DynamicVertexBuffer(device, typeof(ParticleVertex), ParticleStore.MaxParticles, BufferUsage.WriteOnly);
        SpriteVertexBindings[0] = new VertexBufferBinding();
        SpriteVertexBindings[1] = new VertexBufferBinding(SpriteVertexBuffer, 0, 1);

        for (int i = 0; i < particles.EmitterCount; ++i)
        {
            if (particles.Emitters[i].TextureAsset is { } texture)
                EmitterTextures[i] = content.Load<Texture2D>(texture);
        }

        MeshEffect = content.Load<Effect>("Effects/MeshParticle");
        MeshParameters = new MeshEffectParameters(MeshEffect);
        MeshInstanceBuffer = new DynamicVertexBuffer(device, typeof(MeshParticleVertex), ParticlePacket.MeshInstanceCapacity, BufferUsage.WriteOnly);
        var meshSets = new Dictionary<string, ParticleMeshSet>();
        for (int i = 0; i < particles.EmitterCount; ++i)
        {
            if (particles.Emitters[i].MeshAsset is not { } asset)
                continue;
            if (!meshSets.TryGetValue(asset, out var set))
                meshSets[asset] = set = ParticleMeshSet.FromModel(device, content.Load<Model>(asset));
            EmitterMeshes[i] = set;
        }

        RibbonVertexBuffer = new DynamicVertexBuffer(device, typeof(RibbonVertex), RibbonStore.MaxVertices, BufferUsage.WriteOnly);
        RibbonTechnique = ParticleEffect.Techniques["ParticleEffect_Ribbon"];
    }

    /// <summary>
    /// Registers the sprite batches' masks in the atlas, builds it, fits each batch's sprite outlines (into
    /// <see cref="BatchStore.BatchCutouts"/>) and writes the material table (load time, once the batches are complete).
    /// </summary>
    public void BuildMaterials(GraphicsDevice device, ContentManager content, BatchStore batches)
    {
        var batchCount = batches.BatchCount;
        var atlasIndex = new int[batchCount];
        for (int b = 0; b < batchCount; ++b)
        {
            ref readonly var e = ref batches.RenderSettings[b];
            var sprite = e.Ribbon is null && e.MeshAsset is null;
            atlasIndex[b] = sprite && e.TextureAsset is { } asset ? SpriteAtlas.Add(asset) : -1;
        }
        SpriteAtlas.Build(device, content.Load<Texture2D>);
        for (int b = 0; b < batchCount; ++b)
        {
            ref readonly var e = ref batches.RenderSettings[b];
            var variants = atlasIndex[b] >= 0 ? Math.Max(e.TextureVariants, 1) : 1;
            batches.BatchCutouts[b] = new Vector2(SpriteCutouts.Register(SpriteAtlas, atlasIndex[b], variants), variants);
        }
        SpriteAtlas.ReleaseTexels();
        SpriteCutouts.Initialize(device);
        ParticleParameters.Cutouts.SetValue(SpriteCutouts.Table);

        var table = new Vector4[MaterialTexels * Math.Max((int)batchCount, 1)];
        for (int b = 0; b < batchCount; ++b)
        {
            ref readonly var e = ref batches.RenderSettings[b];
            var row = b * MaterialTexels;
            // Ribbons sample their own mask (it may wrap along the band), so theirs is the whole texture.
            var rect = atlasIndex[b] >= 0 ? SpriteAtlas.Rect(atlasIndex[b])
                : e.Ribbon is not null && e.TextureAsset is not null ? new Vector4(0f, 0f, 1f, 1f)
                : Vector4.Zero;
            var volumeNormal = e.Lit && e.VolumeNormalShape != VolumeNormalShape.None;
            table[row + 0] = new Vector4(e.Emissive, e.EmissiveOpacity, e.Lit ? 1f : 0f, e.SoftDistance);
            table[row + 1] = rect;
            table[row + 2] = new Vector4(Math.Max(e.TextureVariants, 1), e.SingleLayer ? 0.5f : 0f, e.HeatBands ? 1f : 0f, e.Incandescence);
            table[row + 3] = new Vector4(volumeNormal ? e.VolumeNormalRadius : 0f, e.VolumeNormalAmount,
                e.VolumeNormalShape == VolumeNormalShape.Cylinder ? 1f : 0f, e.MaskBump);
            table[row + 4] = new Vector4(e.Specular, MathF.Pow(2f, 2f + 8f * e.Smoothness), e.Transmission, e.TransmissionAmbient);
            table[row + 5] = new Vector4(e.Reflectivity, e.Distortion, 0f, 0f);
            table[row + 6] = e.HeatPalette.Outer.ToVector4();
            table[row + 7] = e.HeatPalette.Mid.ToVector4();
            table[row + 8] = e.HeatPalette.Inner.ToVector4();
            table[row + 9] = e.HeatPalette.Core.ToVector4();
        }
        MaterialTable = new Texture2D(device, MaterialTexels, Math.Max((int)batchCount, 1), false, SurfaceFormat.Vector4);
        MaterialTable.SetData(table);
    }

    public void Dispose()
    {
        for (int i = 0; i < EmitterMeshes.Length; ++i)
        {
            var set = EmitterMeshes[i];
            if (set is null)
                continue;
            for (int j = i; j < EmitterMeshes.Length; ++j)   // shared between emitters: dispose once
                if (ReferenceEquals(EmitterMeshes[j], set))
                    EmitterMeshes[j] = null;
            set.Dispose();
        }
        MeshInstanceBuffer?.Dispose();
        SpriteAtlas.Dispose();
        SpriteCutouts.Dispose();
        MaterialTable?.Dispose();
        RibbonVertexBuffer?.Dispose();
    }
}

/// <summary>The particle shader's per-draw parameters, looked up by name once (cf. Unity's Shader.PropertyToID).</summary>
public sealed class ParticleEffectParameters(Effect effect)
{
    public readonly EffectParameter CameraForward = effect.Parameters["CameraForward"];
    public readonly EffectParameter CameraPosition = effect.Parameters["CameraPosition"];
    public readonly EffectParameter MaterialTable = effect.Parameters["MaterialTable"];
    public readonly EffectParameter MaterialTexel = effect.Parameters["MaterialTexel"];
    public readonly EffectParameter Ribbon = effect.Parameters["Ribbon"];
    public readonly EffectParameter RibbonMaterial = effect.Parameters["RibbonMaterial"];
    public readonly EffectParameter RibbonVolumeCenter = effect.Parameters["RibbonVolumeCenter"];
    public readonly EffectParameter? SceneDepth = effect.Parameters["SceneDepth"];
    public readonly EffectParameter? SceneTexel = effect.Parameters["SceneTexel"];
    public readonly EffectParameter Cutouts = effect.Parameters["Cutouts"];
    public readonly EffectParameter ShapeTexture = effect.Parameters["ShapeTexture"];
    public readonly EffectParameter ViewProj = effect.Parameters["ViewProj"];
}

/// <summary>The mesh particle shader's per-draw parameters, looked up by name once (cf. Unity's Shader.PropertyToID).</summary>
public sealed class MeshEffectParameters(Effect effect)
{
    public readonly EffectParameter ViewProj = effect.Parameters["ViewProj"];
    public readonly EffectParameter CameraPosition = effect.Parameters["CameraPosition"];
    public readonly EffectParameter LightDirection = effect.Parameters["LightDirection"];
    public readonly EffectParameter Lit = effect.Parameters["Lit"];
    public readonly EffectParameter Pivot = effect.Parameters["Pivot"];
    public readonly EffectParameter Emissive = effect.Parameters["Emissive"];
    public readonly EffectParameter Specular = effect.Parameters["Specular"];
    public readonly EffectParameter Transmission = effect.Parameters["Transmission"];
    public readonly EffectParameter Reflectivity = effect.Parameters["Reflectivity"];
    public readonly EffectParameter Palette0 = effect.Parameters["Palette0"];
    public readonly EffectParameter Palette1 = effect.Parameters["Palette1"];
    public readonly EffectParameter Palette2 = effect.Parameters["Palette2"];
    public readonly EffectParameter Palette3 = effect.Parameters["Palette3"];
    public readonly EffectParameter MeshPositions = effect.Parameters["MeshPositions"];
}
