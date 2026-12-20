using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Particles;

namespace Study2.Game;

/// <summary>
/// Mesh particles: emitters with a <see cref="ParticleEmitter.MeshAsset"/> draw instanced meshes instead
/// of sprites (cf. Niagara Mesh Renderer, Unity Particle System Mesh render mode). Opaque ones draw with
/// the scene's opaque geometry and write depth; single-layer and emissive ones draw with the translucent
/// particles, in their sort order. The game thread gathers each run's instances into the render packet;
/// the render thread uploads them once and draws each run with one instanced draw, whatever mesh variants
/// its particles show (see ParticleMeshSet).
/// </summary>
public partial class Game
{
    private const int MaxMeshInstances = 16384;            // in one run
    private const int MeshInstanceBufferCapacity = 65536;  // in one frame
    private const int MaxMeshVariants = ParticleMeshSet.MaxVariants;
    // Toon (unlit) mesh shading: the facet's angle to this direction picks a palette band.
    private static readonly Vector3 MeshLightDirection = Vector3.Normalize(new Vector3(-0.45f, 1f, -0.6f));

    private readonly ParticleMeshSet?[] _emitterMeshes = new ParticleMeshSet?[MaxEmitters];
    private readonly VertexBufferBinding[] _meshBindings = new VertexBufferBinding[2];
    private Effect? _meshParticleEffect;
    private DynamicVertexBuffer? _meshInstanceBuffer;
    private bool _meshFrameParametersSet;
    private ParticleMeshSet? _meshPositionsSet;   // whose positions the shader holds

    /// <summary>Mesh instances left out of the frame prepared last: over a run's or the frame's budget.</summary>
    public int MeshInstancesDropped { get; private set; }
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
        && !_particleEmitters[emitterIndex].TranslucentMesh
        && _particleEmitters[emitterIndex].Emissive <= 0f;

    /// <summary>The opaque mesh particles, with the scene's opaque geometry (before any translucency).</summary>
    private void DrawOpaqueMeshParticles()
    {
        var packet = _drawPacket;
        if (packet.MeshInstanceCount == 0)
            return;
        GraphicsDevice.BlendState = BlendState.Opaque;
        for (int run = 0; run < packet.RunCount; ++run)
        {
            if (packet.RunPass[run] != RunPass.OpaqueMesh)
                continue;
            var batch = packet.RunBatch[run];
            DrawMeshParticles(run, in _batchRenderSettings[batch], _emitterMeshes[_batchFirstEmitter[batch]]!);
        }
    }

    /// <summary>
    /// Gathers every mesh run's particles into the render packet (game thread): per particle a rotation, scale
    /// and variant, in the run's particle order. Distortion runs never draw meshes and are skipped.
    /// </summary>
    private void BuildMeshInstances()
    {
        var packet = _preparePacket;
        var cursor = 0;
        MeshInstancesDropped = 0;
        for (int run = 0; run < _runCount; ++run)
        {
            packet.RunMeshStart[run] = cursor;
            packet.RunMeshCount[run] = 0;
            var first = _batchFirstEmitter[_runBatch[run]];
            if (_emitterMeshes[first] is not { } meshSet || _runPass[run] == RunPass.Distortion)
                continue;
            ref readonly var emitter = ref _particleEmitters[first];
            var variantCount = Math.Min(meshSet.VariantCount, MaxMeshVariants);
            var budget = Math.Min(MaxMeshInstances, MeshInstanceBufferCapacity - cursor);
            int n = 0;
            var end = _runBucketStart[run + 1];
            for (int k = _runBucketStart[run]; k < end; ++k)
            {
                if (n == budget)
                {
                    MeshInstancesDropped += end - k;
                    break;
                }
                ref readonly var particle = ref _particles[_bucketedParticles[k]];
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
                packet.MeshInstances[cursor + n] = new MeshParticleVertex
                {
                    Position = particle.Position,
                    Rotation = rotation,
                    Scale = new Vector3(particle.Size.X, particle.Size.Y, particle.Size.X),
                    Color = particle.Color,
                    Variant = (int)(s * 9.7f) % variantCount,
                };
                ++n;
            }
            packet.RunMeshCount[run] = n;
            cursor += n;
        }
        packet.MeshInstanceCount = cursor;
    }

    /// <summary>
    /// Draws a prepared run of instanced mesh particles (render thread): one draw over every mesh variant
    /// (two with a depth prepass), from the frame's one instance upload. Opaque runs write depth; single-layer ones keep one fragment per pixel.
    /// </summary>
    private void DrawMeshParticles(int run, in ParticleEmitter emitter, ParticleMeshSet meshSet)
    {
        if (_meshParticleEffect is null || _meshInstanceBuffer is null)
            return;
        var packet = _drawPacket;
        var instanceCount = packet.RunMeshCount[run];
        if (instanceCount == 0)
            return;

        var effect = _meshParticleEffect;
        if (!_meshFrameParametersSet)
        {
            // What every mesh draw this frame shares, set once.
            _meshFrameParametersSet = true;
            _meshParameters!.ViewProj.SetValue(packet.View * packet.Projection);
            _meshParameters.CameraPosition.SetValue(packet.CameraPosition);
            _meshParameters.LightDirection.SetValue(MeshLightDirection);
            Lighting.Apply(effect);
            _lightTextures.Apply(effect);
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
        else if (emitter.TranslucentMesh)
        {
            // Translucent convex meshes: front faces only, so each mesh shows one surface per pixel, and
            // a depth prepass first, so where meshes overlap only the nearest is shaded, in any draw order
            // (the instances are drawn in one call, unsorted). Cf. Unity HDRP's Transparent Depth Prepass.
            GraphicsDevice.RasterizerState = MeshFrontFaces;
        }
        else
        {
            GraphicsDevice.DepthStencilState = emitter.Emissive > 0f ? DepthStencilState.DepthRead : DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
        }
        GraphicsDevice.Indices = meshSet.Indices;
        if (!ReferenceEquals(_meshPositionsSet, meshSet))
        {
            _meshPositionsSet = meshSet;   // positions upload only when the mesh set changes
            _meshParameters!.MeshPositions.SetValue(meshSet.Positions);
        }
        var prepass = emitter.TranslucentMesh && !emitter.SingleLayer;
        var previousBlend = GraphicsDevice.BlendState;
        for (int step = prepass ? 0 : 1; step < 2; ++step)
        {
            if (prepass)
            {
                // Step 0 writes the meshes' depth only; step 1 shades where they are the nearest surface.
                GraphicsDevice.BlendState = step == 0 ? DepthOnly : previousBlend;
                GraphicsDevice.DepthStencilState = step == 0 ? DepthStencilState.Default : DepthStencilState.DepthRead;
            }
            _meshBindings[0] = new VertexBufferBinding(meshSet.Corners);
            _meshBindings[1] = new VertexBufferBinding(_meshInstanceBuffer, packet.RunMeshStart[run], 1);
            GraphicsDevice.SetVertexBuffers(_meshBindings);
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, meshSet.PrimitiveCount, instanceCount);
            }
        }
        GraphicsDevice.BlendState = previousBlend;
        GraphicsDevice.DepthStencilState = previousDepth;
        GraphicsDevice.RasterizerState = previousRasterizer;
    }

    // Depth prepass of translucent meshes: no colour written to any target.
    private static readonly BlendState DepthOnly = new()
    {
        ColorWriteChannels = ColorWriteChannels.None, ColorWriteChannels1 = ColorWriteChannels.None,
        ColorWriteChannels2 = ColorWriteChannels.None, ColorWriteChannels3 = ColorWriteChannels.None,
    };

    // Culls back faces: MonoGame's front faces are clockwise (as XNA's), so cull counter-clockwise.
    // (Culling clockwise kept only the back faces: single-layer ice showed its far side, concave.)
    private static readonly RasterizerState MeshFrontFaces = RasterizerState.CullCounterClockwise;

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
        public readonly EffectParameter MeshPositions = effect.Parameters["MeshPositions"];
    }
}
