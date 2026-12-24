using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;

namespace Study2.Game;

/// <summary>
/// Draws the testbed's frames on the render thread: the ground, the reference grid, the campfire logs and
/// strike targets, the particles and the flame-shader effects, through the HDR target and post-processing.
/// It draws a <see cref="RenderPacket"/> and nothing else, so it can't read the simulation the game thread
/// is changing meanwhile.
/// <para>
/// The opaque scene is lit forward (clustered point lights) or deferred, switchable (L) for comparison.
/// Deferred, the opaque surfaces (ground, grid, logs, target posts) write a G-buffer: albedo after decals,
/// normal, their distance from the camera, and their emission straight into the scene. One full-screen pass
/// then adds albedo times light (the scene light and the clustered point lights, the same functions the
/// forward shaders use). Opaque mesh particles and everything translucent stay forward, as translucency does
/// in every deferred engine. Cf. Unity URP's Deferred rendering path beside Forward and Forward+; Unreal's
/// deferred renderer, with translucency forward-lit.
/// </para>
/// </summary>
internal sealed class SceneRenderer : IDisposable
{
    // The scene's light. The ground's albedo is chosen so that, lit, it is exactly the slate-grey
    // background: the floor meets the backdrop with no seam, as in Study 1's unlit scene.
    private static readonly SceneLighting Lighting = SceneLighting.Default;

    // The deferred lighting pass adds onto the scene, which holds the surfaces' emission.
    private static readonly BlendState AddLight = new()
    {
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One,
    };

    // The reference grid, sized to what it frames as Study 1's is: a unit grid just larger than the
    // showcase, framed symmetrically: across, centred under the overview camera; front to back, its
    // near edge (z -12) as far below the front row on screen as its far edge (z 21) is above the back
    // row. For the crowd, seen from much further away (where a unit grid is finer than a pixel), lines
    // as far apart as the crowd's places, one line between each two.
    private readonly Grid _showcaseGrid = new(64, 33) { WorldMatrix = Matrix.CreateTranslation(-16f, 0f, 4.5f) };
    private readonly Grid _crowdGrid = new(Testbed.CrowdColumns + 2, Testbed.CrowdRows + 2) { WorldMatrix = Matrix.CreateScale(Testbed.CrowdSpacing) };

    private readonly int _slots;
    private readonly DecalAtlas _decalAtlas;
    private readonly GroundPlane _ground = new(200f);
    private readonly PostProcessStack _post = new();
    private readonly PointLightTextures _lightTextures = new();   // the drawn frame's lights cast by effects
    private readonly TranslucencyLightingVolume _lightingVolume = new();   // those lights on lit particles
    private readonly DecalTextures _decalTextures = new();   // the drawn frame's decals left by effects
    private readonly QuadMesh _quad = new();
    private readonly TargetMarkers _targetMarkers = new(Testbed.StrikeTargets);   // what the showcase's strikes hit
    private GraphicsDevice _device = null!;
    private FireEffect2? _fireEffect;
    private LitModel? _campfireLogs;
    private Effect? _groundEffect;
    private Effect? _litModelEffect;
    private Effect? _deferredLighting;
    private ParticleRenderSystem? _particleRenderSystem;   // needs the particles' materials: made last at load

    /// <param name="decalAtlas">The decal masks, shared with the simulation, which picks them by slot.</param>
    /// <param name="slots">The most effects that play at once: the flame and log instances to make room for.</param>
    public SceneRenderer(DecalAtlas decalAtlas, int slots)
    {
        _decalAtlas = decalAtlas;
        _slots = slots;
        _ground.Albedo = Lighting.AlbedoFor(Lighting.Background, Vector3.Up);
    }

    /// <summary>
    /// The scene's meshes, shaders and targets, and the particles' meshes, textures and decal masks (at load,
    /// before the effects load theirs and the batches are completed).
    /// </summary>
    public void Load(GraphicsDevice device, ContentManager content, ParticleRenderStore particleRenderStore, ParticleStore particleStore)
    {
        _device = device;
        _showcaseGrid.Initialize(device);
        _crowdGrid.Initialize(device);
        _quad.Initialize(device);
        _groundEffect = content.Load<Effect>("Effects/Ground");
        _ground.Initialize(device, _groundEffect);
        _litModelEffect = content.Load<Effect>("Effects/LitModel");
        _deferredLighting = content.Load<Effect>("Effects/DeferredLighting");
        _post.Initialize(device, content.Load<Effect>("Effects/PostProcess"));
        _lightTextures.Initialize(device, content.Load<Effect>("Effects/DataWrite"));
        _lightingVolume.Initialize(device, content.Load<Effect>("Effects/LightingVolume"));

        particleRenderStore.Load(device, content, particleStore);
        _decalAtlas.Build(device, content.Load<Texture2D>);
        _decalTextures.Initialize(_decalAtlas, device, content.Load<Effect>("Effects/DataWrite"));

        _fireEffect = new FireEffect2(content, device, _slots);
        // Lit like the ground: the scene light plus the effects' point lights (the campfire's own flame).
        _campfireLogs = LitModel.FromModel(device, _litModelEffect, content.Load<Model>("Models/campfire_logs"), _slots);
        _targetMarkers.Initialize(device, _litModelEffect, Testbed.StrikeTargets[0].Y);
    }

    /// <summary>The particles' materials and their renderer, once every emitter is registered and the batches are final.</summary>
    public void LoadParticles(ContentManager content, ParticleRenderStore particleRenderStore, BatchStore batchStore)
    {
        particleRenderStore.BuildMaterials(_device, content, batchStore);
        _particleRenderSystem = new ParticleRenderSystem(_device, particleRenderStore, batchStore, Lighting, _lightTextures, _lightingVolume, _post);
    }

    /// <summary>Where a campfire's log model stands, from the ground under the fire.</summary>
    public static Matrix LogsWorld(Vector3 position) =>
        Matrix.CreateScale(0.01f) * Matrix.CreateRotationY(MathF.PI * 0.9f) * Matrix.CreateTranslation(position);

    /// <summary>The prepared frame into the back buffer, through the HDR target and post-processing.</summary>
    public void Draw(RenderPacket packet)
    {
        var pp = _device.PresentationParameters;
        var particles = _particleRenderSystem!;
        particles.Upload(packet.Particles);
        // The light and decal clusters for this view, and the lights on lit particles.
        _lightTextures.Upload(packet.Lights);
        _decalTextures.Upload(packet.Decals);
        _lightingVolume.Build(packet.Lights, packet.Particles.LitMin, packet.Particles.LitMax);
        particles.BeginFrame();   // BeginScene clears the stencil
        _post.BeginScene(pp.BackBufferWidth, pp.BackBufferHeight, Lighting.Background, packet.Deferred);
        if (packet.Deferred)
            DrawOpaqueDeferred(packet, pp.BackBufferWidth, pp.BackBufferHeight);
        else
            DrawOpaqueForward(packet);
        _post.BeginTranslucent();   // the scene depth is complete: translucent effects read it
        particles.DrawTranslucent(packet.Particles, packet.CameraPosition, packet.View, packet.Projection, distortionPass: false);
        _fireEffect!.Draw(_quad, packet.Flames, packet.View * packet.Projection);
        DrawDistortion(packet);
        _post.EndScene(null);
    }

    /// <summary>
    /// The opaque scene, forward: every surface shaded as it draws, writing its colour and its distance
    /// from the camera (for soft particles).
    /// </summary>
    private void DrawOpaqueForward(RenderPacket packet)
    {
        var viewProjection = packet.View * packet.Projection;
        _ground.Draw(_device, in Lighting, _lightTextures, _decalTextures, packet.CameraPosition, viewProjection);

        // A reference overlay painted on the ground, not scene geometry: drawn right after it with no depth
        // test (at the ground's own depth it would z-fight), and everything after draws over it. It leaves
        // the scene depth alone (the ground's stands).
        _post.BeginTranslucent();
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.None;
        (packet.CrowdGrid ? _crowdGrid : _showcaseGrid).Draw(packet.View, packet.Projection);
        _post.BeginOpaque();

        // Opaque scene geometry before any translucent particles (every engine's opaque-then-transparent
        // order): particles depth-test but don't write depth, so opaque drawn after them would paint
        // over particles in front of it.
        DrawLogs(packet);
        DrawOpaqueMeshParticles(packet);
    }

    /// <summary>
    /// The opaque scene, deferred: the ground, grid, logs and target posts write a G-buffer, one full-screen
    /// pass lights it, and the opaque mesh particles then draw forward over it.
    /// </summary>
    private void DrawOpaqueDeferred(RenderPacket packet, int width, int height)
    {
        var groundEffect = _groundEffect!;
        var litModelEffect = _litModelEffect!;
        groundEffect.CurrentTechnique = groundEffect.Techniques["GroundGBuffer"];
        litModelEffect.CurrentTechnique = litModelEffect.Techniques["LitModelGBuffer"];
        _post.BeginGBuffer();
        _ground.Draw(_device, in Lighting, _lightTextures, _decalTextures, packet.CameraPosition, packet.View * packet.Projection);
        // The grid's lines as black ground, with no depth test (coplanar with the ground); the logs and
        // posts drawn next cover them, as forward.
        groundEffect.CurrentTechnique = groundEffect.Techniques["GridGBuffer"];
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.None;
        (packet.CrowdGrid ? _crowdGrid : _showcaseGrid).DrawWith(groundEffect);
        DrawLogs(packet);
        groundEffect.CurrentTechnique = groundEffect.Techniques["Ground"];
        litModelEffect.CurrentTechnique = litModelEffect.Techniques["LitModel"];

        LightGBuffer(packet, width, height);

        _post.BeginOpaque();
        DrawOpaqueMeshParticles(packet);
    }

    /// <summary>Lights the G-buffer into the scene: one full-screen pass, adding albedo times light.</summary>
    private void LightGBuffer(RenderPacket packet, int width, int height)
    {
        var effect = _deferredLighting!;
        _post.BeginTranslucent();
        _device.BlendState = AddLight;
        Lighting.Apply(effect);
        _lightTextures.Apply(effect);
        effect.Parameters["GBufferAlbedo"].SetValue(_post.GBufferAlbedo);
        effect.Parameters["GBufferNormal"].SetValue(_post.GBufferNormal);
        effect.Parameters["GBufferDistance"].SetValue(_post.SceneDepth);
        effect.Parameters["TargetTexel"].SetValue(new Vector2(1f / width, 1f / height));
        // Each pixel's view ray, from the camera's axes scaled to the field of view.
        var inverse = Matrix.Invert(packet.View);
        var tanY = MathF.Tan(Camera.FieldOfView * 0.5f);
        var tanX = tanY * width / height;
        effect.Parameters["ViewRight"].SetValue(inverse.Right * tanX);
        effect.Parameters["ViewUp"].SetValue(inverse.Up * tanY);
        _post.DrawFullScreen(effect);
    }

    /// <summary>The opaque mesh particles, with the scene's opaque geometry (before any translucency).</summary>
    private void DrawOpaqueMeshParticles(RenderPacket packet) =>
        _particleRenderSystem!.DrawOpaqueMeshes(packet.Particles, packet.CameraPosition, packet.View, packet.Projection);

    /// <summary>
    /// The campfires' log model and the strike targets: opaque, so drawn before the particles. One
    /// instanced draw each, sharing the frame's lighting parameters.
    /// </summary>
    private void DrawLogs(RenderPacket packet)
    {
        LitModel.ApplyFrame(_litModelEffect!, in Lighting, _lightTextures, _decalTextures, packet.CameraPosition, packet.View * packet.Projection);
        _campfireLogs?.Draw(packet.LogWorlds.AsSpan(0, packet.LogCount));
        _targetMarkers.Draw(packet.TargetMarkerCount);
    }

    /// <summary>
    /// After the scene: if any distortion particles are drawn, draws them into the post-process distortion
    /// buffer (they are not drawn in the scene pass).
    /// </summary>
    private void DrawDistortion(RenderPacket packet)
    {
        if (!packet.Particles.HasDistortion)
            return;
        _post.BeginDistortion();
        _particleRenderSystem!.DrawTranslucent(packet.Particles, packet.CameraPosition, packet.View, packet.Projection, distortionPass: true);
    }

    public void Dispose()
    {
        _showcaseGrid.Dispose();
        _crowdGrid.Dispose();
        _ground.Dispose();
        _post.Dispose();
        _lightTextures.Dispose();
        _lightingVolume.Dispose();
        _decalTextures.Dispose();
        _targetMarkers.Dispose();
        _campfireLogs?.Dispose();
        _fireEffect?.Dispose();
        _quad.Dispose();
    }
}
