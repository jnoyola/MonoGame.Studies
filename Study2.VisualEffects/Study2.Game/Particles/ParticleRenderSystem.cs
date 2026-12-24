using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Rendering;

namespace Study2.Game.Particles;

/// <summary>
/// Draws a prepared <see cref="ParticlePacket"/> (render thread): uploads its vertices once each, draws the
/// opaque mesh particles with the opaque scene, then the translucent runs in order (sprite runs, joined where
/// adjacent; ribbon runs; translucent mesh runs), and the distortion pass. Reads only the packet, the batches'
/// render settings copied at load and <see cref="ParticleRenderStore"/>, never the simulation. No per-frame
/// allocation.
/// </summary>
public sealed class ParticleRenderSystem(
    GraphicsDevice device,
    ParticleRenderStore resources,
    BatchStore batches,
    SceneLighting lighting,
    PointLightTextures lightTextures,
    TranslucencyLightingVolume lightingVolume,
    PostProcessStack post)
{
    // Toon (unlit) mesh shading: the facet's angle to this direction picks a palette band.
    private static readonly Vector3 MeshLightDirection = Vector3.Normalize(new Vector3(-0.45f, 1f, -0.6f));

    private static readonly RasterizerState RibbonRasterizer = new() { CullMode = CullMode.None };

    // Depth prepass of translucent meshes: no colour written to any target.
    private static readonly BlendState DepthOnly = new()
    {
        ColorWriteChannels = ColorWriteChannels.None, ColorWriteChannels1 = ColorWriteChannels.None,
        ColorWriteChannels2 = ColorWriteChannels.None, ColorWriteChannels3 = ColorWriteChannels.None,
    };

    // Culls back faces: MonoGame's front faces are clockwise (as XNA's), so cull counter-clockwise.
    // (Culling clockwise kept only the back faces: single-layer ice showed its far side, concave.)
    private static readonly RasterizerState MeshFrontFaces = RasterizerState.CullCounterClockwise;

    // Within one frame's drawing: whether the mesh shader's per-frame parameters are set, and how many
    // single-layer stencil values are used.
    private bool _meshFrameParametersSet;
    private int _singleLayerStencilsUsed;

    /// <summary>Starts a frame's particle drawing; call before the scene clears its stencil.</summary>
    public void BeginFrame()
    {
        _meshFrameParametersSet = false;
        _singleLayerStencilsUsed = 0;
    }

    /// <summary>The packet's particle vertices to the GPU, one upload each.</summary>
    public void Upload(ParticlePacket packet)
    {
        // Each discards the last frame's (buffer renaming: the driver hands back fresh memory instead of
        // waiting for the GPU, cf. D3D's WRITE_DISCARD, GL orphaning).
        if (packet.SpriteVertexCount > 0)
            resources.SpriteVertexBuffer.SetData(packet.SpriteVertices, 0, packet.SpriteVertexCount, SetDataOptions.Discard);
        if (packet.RibbonVertexCount > 0)
            resources.RibbonVertexBuffer.SetData(packet.RibbonVertices, 0, packet.RibbonVertexCount, SetDataOptions.Discard);
        if (packet.MeshInstanceCount > 0)
            resources.MeshInstanceBuffer.SetData(packet.MeshInstances, 0, packet.MeshInstanceCount, SetDataOptions.Discard);
    }

    /// <summary>The opaque mesh particles, with the scene's opaque geometry (before any translucency).</summary>
    public void DrawOpaqueMeshes(ParticlePacket packet, Vector3 cameraPosition, Matrix view, Matrix projection)
    {
        if (packet.MeshInstanceCount == 0)
            return;
        device.BlendState = BlendState.Opaque;
        for (int run = 0; run < packet.RunCount; ++run)
        {
            if (packet.RunPass[run] != RunPass.OpaqueMesh)
                continue;
            var batch = packet.RunBatch[run];
            DrawMeshRun(packet, run, in batches.RenderSettings[batch], batches.BatchMesh[batch]!, cameraPosition, view, projection);
        }
    }

    /// <param name="distortionPass">
    /// False: the scene pass, every emitter except distortion ones. True: only distortion emitters,
    /// drawn as screen-space UV offsets with additive blending into the bound distortion buffer.
    /// </param>
    public void DrawTranslucent(ParticlePacket packet, Vector3 cameraPosition, Matrix view, Matrix projection, bool distortionPass)
    {
        var effect = resources.ParticleEffect;
        var parameters = resources.ParticleParameters;
        device.BlendState = distortionPass ? PostProcessStack.DistortionBlend : BlendState.AlphaBlend;
        // Translucent particles test depth but don't write it (Unity particle shaders' ZTest on / ZWrite
        // off, Unreal translucency), so opaque geometry in front hides them.
        device.DepthStencilState = DepthStencilState.DepthRead;

        parameters.CameraPosition.SetValue(cameraPosition);
        parameters.CameraForward.SetValue(view.Forward);
        parameters.ViewProj.SetValue(view * projection);
        parameters.SceneDepth?.SetValue(post.SceneDepth);
        parameters.SceneTexel?.SetValue(new Vector2(1f / post.SceneDepth.Width, 1f / post.SceneDepth.Height));
        lighting.Apply(effect);
        lightTextures.Apply(effect);
        lightingVolume.Apply(effect);
        BindSpriteMaterials(distortionPass);

        // One draw per run of adjacent plain sprites; single-layer sprites, ribbons and meshes draw on their
        // own, in their place in the order.
        var pass = distortionPass ? RunPass.Distortion : RunPass.Translucent;
        var bindings = resources.SpriteVertexBindings;
        for (int run = 0; run < packet.RunCount; ++run)
        {
            if (packet.RunPass[run] != pass)
                continue;
            var batch = packet.RunBatch[run];
            ref readonly var emitter = ref batches.RenderSettings[batch];
            if (emitter.Ribbon is not null)
            {
                if (!distortionPass)
                {
                    DrawRibbonRun(packet, run, in emitter);
                    BindSpriteMaterials(distortionPass);
                }
                continue;
            }
            if (batches.BatchMesh[batch] is { } meshSet)
            {
                // Opaque meshes were drawn with the opaque geometry; translucent ones take their turn here.
                if (!distortionPass)
                {
                    DrawMeshRun(packet, run, in emitter, meshSet, cameraPosition, view, projection);
                    device.DepthStencilState = DepthStencilState.DepthRead;
                    // The mesh effect's passes set sampler states of their own (point filtering on slot
                    // 0), which the sprite mask would otherwise inherit.
                    BindSpriteMaterials(distortionPass);
                }
                continue;
            }

            var start = packet.RunVertexStart[run];
            var count = packet.RunVertexCount[run];
            while (run + 1 < packet.RunCount && packet.RunJoinsPrevious[run + 1])
                count += packet.RunVertexCount[++run];
            if (count == 0)
                continue;
            if (emitter.SingleLayer)
            {
                // First particle to cover a pixel wins; later ones are rejected by the stencil
                // (stencil "no double blending", as for overlapping translucent planar shadows).
                device.DepthStencilState = NextSingleLayerStencil();
            }
            bindings[1] = new VertexBufferBinding(resources.SpriteVertexBuffer, start, 1);
            resources.SpriteCutouts.DrawInstanced(effect, bindings, count);
            if (emitter.SingleLayer)
                device.DepthStencilState = DepthStencilState.DepthRead;
        }
    }

    /// <summary>Sets the sprite technique, the material table and the sprite atlas (after a ribbon changed them).</summary>
    private void BindSpriteMaterials(bool distortionPass)
    {
        var parameters = resources.ParticleParameters;
        resources.ParticleEffect.CurrentTechnique = distortionPass ? resources.SpriteDistortionTechnique : resources.SpriteTechnique;
        parameters.MaterialTable.SetValue(resources.MaterialTable);
        parameters.MaterialTexel.SetValue(new Vector2(1f / ParticleRenderStore.MaterialTexels, 1f / Math.Max((int)batches.BatchCount, 1)));
        // Through the effect parameter: EffectPass.Apply rebinds the effect's textures from it.
        parameters.ShapeTexture.SetValue(resources.SpriteAtlas.Texture);
        device.SamplerStates[0] = SamplerState.LinearClamp;
    }

    /// <summary>
    /// The next single-layer draw's stencil state. Each single-layer draw gets its own stencil value, so it
    /// rejects only its own overlaps and still layers normally over the others. There are 255 values (0 is
    /// the cleared one): past that, the stencil is cleared and the values start over, which is safe because
    /// each draw's claims only matter to itself.
    /// </summary>
    private DepthStencilState NextSingleLayerStencil()
    {
        var stencils = resources.SingleLayerStencils;
        if (_singleLayerStencilsUsed == stencils.Length)
        {
            device.Clear(ClearOptions.Stencil, Vector4.Zero, 1f, 0);
            _singleLayerStencilsUsed = 0;
        }
        var slot = _singleLayerStencilsUsed++;
        return stencils[slot] ??= new DepthStencilState
        {
            DepthBufferEnable = true,                   // hidden by opaque geometry in front, like other particles
            DepthBufferWriteEnable = false,
            StencilEnable = true,
            StencilFunction = CompareFunction.NotEqual, // pixel not yet claimed by this draw
            StencilPass = StencilOperation.Replace,     // claim it
            StencilFail = StencilOperation.Keep,
            StencilDepthBufferFail = StencilOperation.Keep, // an occluded pixel isn't claimed
            StencilMask = 0xFF,
            StencilWriteMask = 0xFF,
            ReferenceStencil = slot + 1,                // 1..255; 0 is the cleared value
        };
    }

    /// <summary>Draws one prepared ribbon run, in its turn among the translucent particles.</summary>
    private void DrawRibbonRun(ParticlePacket packet, int run, in ParticleEmitter emitter)
    {
        var count = packet.RunRibbonCount[run];
        if (count < 4)
            return;
        var effect = resources.ParticleEffect;
        var parameters = resources.ParticleParameters;
        var ribbon = emitter.Ribbon!;
        var batch = packet.RunBatch[run];
        effect.CurrentTechnique = resources.RibbonTechnique;
        // Its settings from the material table, as sprites; its mask is its own texture (it may wrap).
        parameters.RibbonMaterial.SetValue((float)batch);
        parameters.RibbonVolumeCenter.SetValue(new Vector3(packet.RunVolumeNormal[run].X, packet.RunVolumeNormal[run].Y, packet.RunVolumeNormal[run].Z));
        if (resources.EmitterTextures[batches.BatchFirstEmitter[batch]] is { } texture)
        {
            parameters.ShapeTexture.SetValue(texture);
            device.SamplerStates[0] = ribbon.UVMode == RibbonUVMode.TileByDistance ? SamplerState.LinearWrap : SamplerState.LinearClamp;
        }
        if (emitter.SingleLayer)
            device.DepthStencilState = NextSingleLayerStencil();
        parameters.Ribbon.SetValue(1f);
        device.RasterizerState = RibbonRasterizer;   // the band faces the camera, but its winding follows the path
        device.SetVertexBuffer(resources.RibbonVertexBuffer);
        var passes = effect.CurrentTechnique.Passes;
        for (int p = 0; p < passes.Count; ++p)
        {
            passes[p].Apply();
            device.DrawPrimitives(PrimitiveType.TriangleStrip, packet.RunRibbonStart[run], count - 2);
        }
        device.RasterizerState = RasterizerState.CullCounterClockwise;
        parameters.Ribbon.SetValue(0f);
        if (emitter.SingleLayer)
            device.DepthStencilState = DepthStencilState.DepthRead;
    }

    /// <summary>
    /// Draws a prepared run of instanced mesh particles: one draw over every mesh variant (two with a depth
    /// prepass), from the frame's one instance upload. Opaque runs write depth; single-layer ones keep one
    /// fragment per pixel.
    /// </summary>
    private void DrawMeshRun(ParticlePacket packet, int run, in ParticleEmitter emitter, ParticleMeshSet meshSet, Vector3 cameraPosition, Matrix view, Matrix projection)
    {
        var instanceCount = packet.RunMeshCount[run];
        if (instanceCount == 0)
            return;

        var effect = resources.MeshEffect;
        var parameters = resources.MeshParameters;
        if (!_meshFrameParametersSet)
        {
            // What every mesh draw this frame shares, set once.
            _meshFrameParametersSet = true;
            parameters.ViewProj.SetValue(view * projection);
            parameters.CameraPosition.SetValue(cameraPosition);
            parameters.LightDirection.SetValue(MeshLightDirection);
            lighting.Apply(effect);
            lightTextures.Apply(effect);
        }
        parameters.Lit.SetValue(emitter.Lit ? 1f : 0f);
        parameters.Pivot.SetValue(emitter.MeshPivot);
        parameters.Emissive.SetValue(emitter.Emissive);
        parameters.Specular.SetValue(new Vector2(emitter.Specular, MathF.Pow(2f, 2f + 8f * emitter.Smoothness)));
        parameters.Transmission.SetValue(new Vector2(emitter.Transmission, emitter.TransmissionAmbient));
        parameters.Reflectivity.SetValue(emitter.Reflectivity);
        parameters.Palette0.SetValue(emitter.HeatPalette.Outer.ToVector4());
        parameters.Palette1.SetValue(emitter.HeatPalette.Mid.ToVector4());
        parameters.Palette2.SetValue(emitter.HeatPalette.Inner.ToVector4());
        parameters.Palette3.SetValue(emitter.HeatPalette.Core.ToVector4());

        var previousDepth = device.DepthStencilState;
        var previousRasterizer = device.RasterizerState;
        if (emitter.SingleLayer)
        {
            // Translucent: depth-tested against the scene but not written; front faces only and the
            // stencil keeps one fragment per pixel, so overlapping meshes merge into one translucent
            // layer instead of stacking (the same rule as single-layer sprites).
            device.DepthStencilState = NextSingleLayerStencil();
            device.RasterizerState = MeshFrontFaces;
        }
        else if (emitter.TranslucentMesh)
        {
            // Translucent convex meshes: front faces only, so each mesh shows one surface per pixel, and
            // a depth prepass first, so where meshes overlap only the nearest is shaded, in any draw order
            // (the instances are drawn in one call, unsorted). Cf. Unity HDRP's Transparent Depth Prepass.
            device.RasterizerState = MeshFrontFaces;
        }
        else
        {
            device.DepthStencilState = emitter.Emissive > 0f ? DepthStencilState.DepthRead : DepthStencilState.Default;
            device.RasterizerState = RasterizerState.CullNone;
        }
        device.Indices = meshSet.Indices;
        if (!ReferenceEquals(resources.MeshPositionsSet, meshSet))
        {
            resources.MeshPositionsSet = meshSet;   // positions upload only when the mesh set changes
            parameters.MeshPositions.SetValue(meshSet.Positions);
        }
        var prepass = emitter.TranslucentMesh && !emitter.SingleLayer;
        var previousBlend = device.BlendState;
        var bindings = resources.MeshBindings;
        for (int step = prepass ? 0 : 1; step < 2; ++step)
        {
            if (prepass)
            {
                // Step 0 writes the meshes' depth only; step 1 shades where they are the nearest surface.
                device.BlendState = step == 0 ? DepthOnly : previousBlend;
                device.DepthStencilState = step == 0 ? DepthStencilState.Default : DepthStencilState.DepthRead;
            }
            bindings[0] = new VertexBufferBinding(meshSet.Corners);
            bindings[1] = new VertexBufferBinding(resources.MeshInstanceBuffer, packet.RunMeshStart[run], 1);
            device.SetVertexBuffers(bindings);
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, meshSet.PrimitiveCount, instanceCount);
            }
        }
        device.BlendState = previousBlend;
        device.DepthStencilState = previousDepth;
        device.RasterizerState = previousRasterizer;
    }
}
