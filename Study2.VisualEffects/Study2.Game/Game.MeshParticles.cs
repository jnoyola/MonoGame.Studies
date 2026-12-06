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
    private const int MaxMeshInstances = 16384;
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
    private VertexBuffer? _meshInstanceBuffer;

    /// <summary>Loads each mesh emitter's model once per asset (load time only; allocates).</summary>
    private void LoadMeshParticles()
    {
        _meshParticleEffect = Content.Load<Effect>("Effects/MeshParticle");
        _meshInstanceBuffer = new VertexBuffer(GraphicsDevice, typeof(MeshParticleVertex), MaxMeshInstances, BufferUsage.WriteOnly);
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
        for (short i = 0; i < _nextEmitterId; ++i)
        {
            if (_particleEmitters[i].IsActive && IsOpaqueMesh(i))
                DrawMeshParticles(i, in _particleEmitters[i], _emitterMeshes[i]!);
        }
    }

    /// <summary>
    /// Instanced mesh particles: gathers the emitter's particles, groups them by mesh variant with a
    /// counting sort (O(n), no allocation), uploads once and issues one draw per variant.
    /// </summary>
    private void DrawMeshParticles(short emitterIndex, in ParticleEmitter emitter, ParticleMeshSet meshSet)
    {
        if (_meshParticleEffect is null || _meshInstanceBuffer is null)
            return;
        var variantCount = Math.Min(meshSet.Variants.Length, MaxMeshVariants);
        Span<int> counts = stackalloc int[MaxMeshVariants];
        int n = 0;
        for (int i = 0; i < _activeParticleCount && n < MaxMeshInstances; ++i)
        {
            ref var particle = ref _particles[i];
            if (particle.EmitterId != emitterIndex)
                continue;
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
        _meshInstanceBuffer.SetData(_meshInstancesSorted, 0, n);

        var effect = _meshParticleEffect;
        effect.Parameters["ViewProj"].SetValue(_cameraView * _cameraProjection);
        effect.Parameters["CameraPosition"].SetValue(_cameraPosition);
        effect.Parameters["LightDirection"].SetValue(MeshLightDirection);
        effect.Parameters["Lit"].SetValue(emitter.Lit ? 1f : 0f);
        effect.Parameters["Pivot"].SetValue(emitter.MeshPivot);
        effect.Parameters["Emissive"].SetValue(emitter.Emissive);
        effect.Parameters["Specular"].SetValue(new Vector2(emitter.Specular, MathF.Pow(2f, 2f + 8f * emitter.Smoothness)));
        effect.Parameters["Transmission"].SetValue(new Vector2(emitter.Transmission, emitter.TransmissionAmbient));
        effect.Parameters["Reflectivity"].SetValue(emitter.Reflectivity);
        Lighting.Apply(effect);
        _lights.Apply(effect);
        effect.Parameters["Palette0"].SetValue(emitter.HeatPalette.Outer.ToVector4());
        effect.Parameters["Palette1"].SetValue(emitter.HeatPalette.Mid.ToVector4());
        effect.Parameters["Palette2"].SetValue(emitter.HeatPalette.Inner.ToVector4());
        effect.Parameters["Palette3"].SetValue(emitter.HeatPalette.Core.ToVector4());

        var previousDepth = GraphicsDevice.DepthStencilState;
        var previousRasterizer = GraphicsDevice.RasterizerState;
        if (emitter.SingleLayer)
        {
            // Translucent: depth-tested against the scene but not written; front faces only and the
            // stencil keeps one fragment per pixel, so overlapping meshes merge into one translucent
            // layer instead of stacking (the same rule as single-layer sprites).
            GraphicsDevice.DepthStencilState = GetSingleLayerStencil(emitterIndex);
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
            _meshBindings[1] = new VertexBufferBinding(_meshInstanceBuffer, _meshVariantStart[v], 1);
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
}
