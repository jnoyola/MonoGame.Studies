using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Particles;

namespace Study2.Game;

/// <summary>
/// Mesh particles: emitters with a <see cref="ParticleEmitter.MeshAsset"/> draw instanced meshes instead
/// of sprites (cf. Niagara Mesh Renderer, Unity Particle System Mesh render mode). Opaque ones draw with
/// the scene's opaque geometry and write depth; single-layer and emissive ones draw with the translucent
/// particles, in their sort order.
/// </summary>
public partial class Game
{
    private const int MaxMeshInstances = 16384;            // in one draw
    private const int MeshInstanceBufferCapacity = 65536;  // in one frame's draws
    private const int MaxMeshVariants = 16;
    // Toon (unlit) mesh shading: the facet's angle to this direction picks a palette band.
    private static readonly Vector3 MeshLightDirection = Vector3.Normalize(new Vector3(-0.45f, 1f, -0.6f));

    private readonly ParticleMeshSet?[] _emitterMeshes = new ParticleMeshSet?[MaxEmitters];
    private readonly MeshParticleVertex[] _meshInstances;
    private readonly MeshParticleVertex[] _meshInstancesSorted;
    private readonly byte[] _meshInstanceVariant;
    private readonly int[] _meshVariantStart = new int[MaxMeshVariants + 1];
    private readonly VertexBufferBinding[] _meshBindings = new VertexBufferBinding[2];
    private Effect? _meshParticleEffect;
    private DynamicVertexBuffer? _meshInstanceBuffer;
    private int _meshInstanceCursor;   // where this frame's next mesh draw writes its instances
    private bool _meshFrameParametersSet;
    private MeshEffectParameters? _meshParameters;

    /// <summary>Loads each mesh emitter's model once per asset (load time only; allocates).</summary>
    private void LoadMeshParticles()
    {
        _meshParticleEffect = Content.Load<Effect>("Effects/MeshParticle");
        _meshParameters = new MeshEffectParameters(_meshParticleEffect);
        _meshInstanceBuffer = new DynamicVertexBuffer(GraphicsDevice, typeof(MeshParticleVertex), MeshInstanceBufferCapacity, BufferUsage.WriteOnly);
        var meshSets = new Dictionary<string, ParticleMeshSet>();
        for (int i = 0; i < _nextEmitterId; ++i)
        {
            if (_particleEmitters[i].MeshAsset is not { } asset)
                continue;
            if (!meshSets.TryGetValue(asset, out var set))
                meshSets[asset] = set = ParticleMeshSet.FromModel(GraphicsDevice, Content.Load<Model>(asset));
            _emitterMeshes[i] = set;
        }
    }

    private void UnloadMeshParticles()
    {
        for (int i = 0; i < _emitterMeshes.Length; ++i)
        {
            var set = _emitterMeshes[i];
            if (set is null)
                continue;
            for (int j = i; j < _emitterMeshes.Length; ++j)   // shared between emitters: dispose once
                if (ReferenceEquals(_emitterMeshes[j], set))
                    _emitterMeshes[j] = null;
            set.Dispose();
        }
        _meshInstanceBuffer?.Dispose();
    }

    /// <summary>Solid meshes: drawn in the opaque pass, writing depth, not with the translucent particles.</summary>
    private bool IsOpaqueMesh(int emitterIndex) =>
        _emitterMeshes[emitterIndex] is not null
        && !_particleEmitters[emitterIndex].SingleLayer
        && _particleEmitters[emitterIndex].Emissive <= 0f;

    /// <summary>The opaque mesh particles, with the scene's opaque geometry (before any translucency).</summary>
    private void DrawOpaqueMeshParticles()
    {
        if (_activeParticleCount == 0)
            return;
        GraphicsDevice.BlendState = BlendState.Opaque;
        for (int run = 0; run < _runCount; ++run)
        {
            if (_runPass[run] != RunPass.OpaqueMesh)
                continue;
            var first = _batchFirstEmitter[_runBatch[run]];
            DrawMeshParticles(run, in _particleEmitters[first], _emitterMeshes[first]!);
        }
    }

    /// <summary>
    /// Instanced mesh particles: gathers a run's particles (its instances of one emitter template),
    /// groups them by mesh variant with a counting sort (O(n), no allocation), uploads once and issues
    /// one draw per variant. Each draw writes after the frame's earlier ones in one buffer, discarded at
    /// the frame's first (D3D's NO_OVERWRITE streaming; GL orphaning, then sub-data updates), so no
    /// upload waits for the GPU to finish a draw that reads the buffer.
    /// </summary>
    private void DrawMeshParticles(int run, in ParticleEmitter emitter, ParticleMeshSet meshSet)
    {
        if (_meshParticleEffect is null || _meshInstanceBuffer is null)
            return;
        var variantCount = Math.Min(meshSet.Variants.Length, MaxMeshVariants);
        Span<int> counts = stackalloc int[MaxMeshVariants];
        int n = 0;
        var end = _runBucketStart[run + 1];
        for (int k = _runBucketStart[run]; k < end && n < MaxMeshInstances; ++k)
        {
            ref var particle = ref _particles[_bucketedParticles[k]];
            // Per-particle tumble axis and variant come from the particle seed (deterministic, no extra state).
            var s = particle.Seed;
            Quaternion rotation;
            if (emitter.MeshOrientation == MeshOrientation.AlongDirection)
            {
                // Roll about local up, then turn local up onto the emission direction.
                rotation = Quaternion.CreateFromAxisAngle(Vector3.Up, particle.Rotation);
                var d = particle.Direction;
                var cos = Vector3.Dot(Vector3.Up, d);
                var turn = Vector3.Cross(Vector3.Up, d);
                if (turn.LengthSquared() > 1e-8f)
                    rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(turn), MathF.Acos(Math.Clamp(cos, -1f, 1f))) * rotation;
                else if (cos < 0f)
                    rotation = Quaternion.CreateFromAxisAngle(Vector3.Right, MathF.PI) * rotation;
            }
            else
            {
                var axis = new Vector3(MathF.Sin(s * 1.7f + 0.3f), MathF.Sin(s * 2.9f + 1.1f), MathF.Sin(s * 4.3f + 2.3f));
                axis = axis.LengthSquared() > 1e-4f ? Vector3.Normalize(axis) : Vector3.Up;
                rotation = Quaternion.CreateFromAxisAngle(axis, particle.Rotation);
            }
            _meshInstances[n] = new MeshParticleVertex
            {
                Position = particle.Position,
                Rotation = rotation,
                Scale = new Vector3(particle.Size.X, particle.Size.Y, particle.Size.X),
                Color = particle.Color,
            };
            var variant = (int)(s * 9.7f) % variantCount;
            _meshInstanceVariant[n] = (byte)variant;
            ++counts[variant];
            ++n;
        }
        if (n == 0)
            return;

        // Counting sort by variant: exclusive prefix sums, then scatter in gather order.
        _meshVariantStart[0] = 0;
        for (int v = 0; v < variantCount; ++v)
            _meshVariantStart[v + 1] = _meshVariantStart[v] + counts[v];
        Span<int> cursor = stackalloc int[MaxMeshVariants];
        for (int v = 0; v < variantCount; ++v)
            cursor[v] = _meshVariantStart[v];
        for (int k = 0; k < n; ++k)
            _meshInstancesSorted[cursor[_meshInstanceVariant[k]]++] = _meshInstances[k];
        if (_meshInstanceCursor + n > MeshInstanceBufferCapacity)
            _meshInstanceCursor = 0;   // full: start over (the discard gives the driver fresh memory)
        var stride = MeshParticleVertex.VertexDeclaration.VertexStride;
        _meshInstanceBuffer.SetData(_meshInstanceCursor * stride, _meshInstancesSorted, 0, n, stride,
            _meshInstanceCursor == 0 ? SetDataOptions.Discard : SetDataOptions.NoOverwrite);
        var instanceBase = _meshInstanceCursor;
        _meshInstanceCursor += n;

        var effect = _meshParticleEffect;
        if (!_meshFrameParametersSet)
        {
            // What every mesh draw this frame shares, set once.
            _meshFrameParametersSet = true;
            _meshParameters!.ViewProj.SetValue(_cameraView * _cameraProjection);
            _meshParameters.CameraPosition.SetValue(_cameraPosition);
            _meshParameters.LightDirection.SetValue(MeshLightDirection);
            Lighting.Apply(effect);
            _lights.Apply(effect);
        }
        _meshParameters!.Lit.SetValue(emitter.Lit ? 1f : 0f);
        _meshParameters!.Pivot.SetValue(emitter.MeshPivot);
        _meshParameters!.Emissive.SetValue(emitter.Emissive);
        _meshParameters!.Specular.SetValue(new Vector2(emitter.Specular, MathF.Pow(2f, 2f + 8f * emitter.Smoothness)));
        _meshParameters!.Transmission.SetValue(new Vector2(emitter.Transmission, emitter.TransmissionAmbient));
        _meshParameters!.Reflectivity.SetValue(emitter.Reflectivity);
        _meshParameters!.Palette0.SetValue(emitter.HeatPalette.Outer.ToVector4());
        _meshParameters!.Palette1.SetValue(emitter.HeatPalette.Mid.ToVector4());
        _meshParameters!.Palette2.SetValue(emitter.HeatPalette.Inner.ToVector4());
        _meshParameters!.Palette3.SetValue(emitter.HeatPalette.Core.ToVector4());

        var previousDepth = GraphicsDevice.DepthStencilState;
        var previousRasterizer = GraphicsDevice.RasterizerState;
        if (emitter.SingleLayer)
        {
            // Translucent: depth-tested against the scene but not written; front faces only and the
            // stencil keeps one fragment per pixel, so overlapping meshes merge into one translucent
            // layer instead of stacking (the same rule as single-layer sprites).
            GraphicsDevice.DepthStencilState = NextSingleLayerStencil();
            GraphicsDevice.RasterizerState = MeshFrontFaces;
        }
        else
        {
            GraphicsDevice.DepthStencilState = emitter.Emissive > 0f ? DepthStencilState.DepthRead : DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
        }
        GraphicsDevice.Indices = meshSet.Indices;
        for (int v = 0; v < variantCount; ++v)
        {
            var count = _meshVariantStart[v + 1] - _meshVariantStart[v];
            if (count == 0)
                continue;
            _meshBindings[0] = new VertexBufferBinding(meshSet.Vertices);
            _meshBindings[1] = new VertexBufferBinding(_meshInstanceBuffer, instanceBase + _meshVariantStart[v], 1);
            GraphicsDevice.SetVertexBuffers(_meshBindings);
            var range = meshSet.Variants[v];
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, range.StartIndex, range.PrimitiveCount, count);
            }
        }
        GraphicsDevice.DepthStencilState = previousDepth;
        GraphicsDevice.RasterizerState = previousRasterizer;
    }

    // Front faces of the exported meshes (FBX winding as read by the content pipeline).
    private static readonly RasterizerState MeshFrontFaces = RasterizerState.CullClockwise;

    /// <summary>The mesh particle shader's per-draw parameters, looked up by name once (cf. Unity's Shader.PropertyToID).</summary>
    private sealed class MeshEffectParameters(Effect effect)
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
    }
}
