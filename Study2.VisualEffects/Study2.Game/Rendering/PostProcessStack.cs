using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// HDR scene target plus the full-screen passes that resolve it to an 8-bit target:
/// <list type="bullet">
/// <item><b>Distortion</b> (screen-space refraction): effects draw signed UV offsets into a
/// distortion buffer, and the resolve samples the scene through them. Unreal's distortion pass
/// (refraction materials accumulate offsets, then one pass applies them) is the model; Unity URP's
/// distortion particles read the opaque texture in the same way.</item>
/// <item><b>Bloom</b>: light above <see cref="BloomThreshold"/> blooms through a downsample/upsample
/// mip chain (Jimenez, SIGGRAPH 2014; the scheme of Unity URP and Unreal bloom). Scene content
/// authored in 0..1 is untouched, so glow is opt-in (emissive particles).</item>
/// </list>
/// Order per frame: <see cref="BeginScene"/>, draw the scene, optionally <see cref="BeginDistortion"/>
/// and draw distortion effects, then <see cref="EndScene"/>. The resolve applies the offsets to both
/// the scene and the bloom lookups, so the result equals distorting the bloomed image (bloom is a
/// blur, so this matches bloom-after-distortion closely) without an extra full-resolution pass.
/// Targets are created on first use at a given size; no per-frame allocation.
/// </summary>
public sealed class PostProcessStack : IDisposable
{
    private const int MaxLevels = 6;     // 1/2 .. 1/64 resolution

    private static readonly BlendState Add = new()
    {
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.One,
        AlphaDestinationBlend = Blend.One,
    };

    private GraphicsDevice? _device;
    private Effect? _effect;
    private VertexBuffer? _quad;
    private RenderTarget2D? _scene;
    // The opaque pass's distance from the camera (SceneDepth.fxh).
    // Kept: MonoGame can't sample its depth buffer, and writing this costs nothing measurable at 4K
    // (DESIGN_performance.md). TODO: revisit when MonoGame can sample depth or run compute shaders.
    private RenderTarget2D? _sceneDepth;
    // The deferred path's G-buffer: albedo after decals (8-bit), and normals (half float: MonoGame's
    // 10:10:10:2 format, which Unreal's GBufferA uses, isn't a float target on DesktopGL).
    private RenderTarget2D? _gBufferAlbedo;
    private RenderTarget2D? _gBufferNormal;
    private readonly RenderTargetBinding[] _bindingGBuffer = new RenderTargetBinding[4];
    private RenderTarget2D? _distortion;
    private readonly RenderTarget2D?[] _levels = new RenderTarget2D?[MaxLevels];
    private int _levelCount;
    private bool _distortionDrawn;

    /// <summary>Scene brightness (max channel) above which light blooms.</summary>
    public float BloomThreshold { get; set; } = 1.0f;
    /// <summary>Width of the soft ramp below/above <see cref="BloomThreshold"/>.</summary>
    public float BloomKnee { get; set; } = 0.1f;
    public float BloomIntensity { get; set; } = 1.0f;
    /// <summary>Upsample tent radius in texels: larger spreads the glow wider.</summary>
    public float BloomRadius { get; set; } = 1.0f;
    /// <summary>False: the HDR scene is resolved without bloom.</summary>
    public bool BloomEnabled { get; set; } = true;

    /// <summary>Blend state for drawing into the distortion buffer: offsets from overlapping effects add.</summary>
    public static BlendState DistortionBlend => Add;

    public void Initialize(GraphicsDevice device, Effect effect)
    {
        _device = device;
        _effect = effect;
        _quad = new VertexBuffer(device, typeof(VertexPosition), 4, BufferUsage.WriteOnly);
        _quad.SetData(new[]
        {
            new VertexPosition(new Vector3(-1f, 1f, 0f)),
            new VertexPosition(new Vector3(1f, 1f, 0f)),
            new VertexPosition(new Vector3(-1f, -1f, 0f)),
            new VertexPosition(new Vector3(1f, -1f, 0f)),
        });
    }

    /// <summary>Distance written by a scene depth cleared to nothing: beyond anything drawn.</summary>
    public const float FarDepth = 1e6f;

    /// <summary>
    /// The opaque scene's distance from the camera per pixel (r, float), complete once the opaque pass
    /// is done: what soft particles fade against. Valid after <see cref="BeginTranslucent"/>.
    /// </summary>
    public Texture2D SceneDepth => _sceneDepth ?? throw new InvalidOperationException("BeginScene first.");

    /// <summary>
    /// Creates or resizes the targets, clears the scene to <paramref name="background"/> (and its depth
    /// and stencil) and the scene depth to far, and binds them for the opaque pass (<see cref="BeginOpaque"/>).
    /// </summary>
    public void BeginScene(int width, int height, Color background, bool deferred = false)
    {
        var device = _device ?? throw new InvalidOperationException("Initialize first.");
        if (_scene is null || _scene.Width != width || _scene.Height != height)
            CreateTargets(device, width, height);
        _distortionDrawn = false;
        if (deferred)
        {
            // No albedo: pixels nothing opaque covers take no light in the lighting pass.
            device.SetRenderTarget(_gBufferAlbedo);
            device.Clear(ClearOptions.Target, Vector4.Zero, 1f, 0);
            device.SetRenderTarget(_gBufferNormal);
            device.Clear(ClearOptions.Target, Vector4.Zero, 1f, 0);
        }
        device.SetRenderTarget(_sceneDepth);
        device.Clear(ClearOptions.Target, new Vector4(FarDepth), 1f, 0);
        device.SetRenderTarget(_scene);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer | ClearOptions.Stencil, background, 1f, 0);
        BeginOpaque();
    }

    /// <summary>
    /// Binds the scene and its scene depth together: opaque shaders write both (SceneDepth.fxh). The
    /// depth buffer is the scene's, kept across rebinding.
    /// </summary>
    public void BeginOpaque() => _device!.SetRenderTargets(_bindingOpaque);

    /// <summary>
    /// Binds the scene alone, for anything that must not write scene depth: translucent effects (which
    /// then read <see cref="SceneDepth"/>) and overlays drawn among the opaque geometry.
    /// </summary>
    public void BeginTranslucent() => _device!.SetRenderTarget(_scene);

    private readonly RenderTargetBinding[] _bindingOpaque = new RenderTargetBinding[2];

    /// <summary>
    /// Binds the deferred path's G-buffer: the scene (which takes the emission; its depth buffer is the
    /// scene's), the scene distance, albedo and normals (SceneDepth.fxh, GBufferOutput).
    /// </summary>
    public void BeginGBuffer() => _device!.SetRenderTargets(_bindingGBuffer);

    /// <summary>The deferred path's albedo, valid after the G-buffer pass.</summary>
    public Texture2D GBufferAlbedo => _gBufferAlbedo ?? throw new InvalidOperationException("BeginScene first.");

    /// <summary>The deferred path's normals (xyz * 0.5 + 0.5), valid after the G-buffer pass.</summary>
    public Texture2D GBufferNormal => _gBufferNormal ?? throw new InvalidOperationException("BeginScene first.");

    /// <summary>Draws a full-screen quad with <paramref name="effect"/> into whatever is bound, in the current blend state.</summary>
    public void DrawFullScreen(Effect effect)
    {
        var device = _device!;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        device.SetVertexBuffer(_quad);
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawPrimitives(PrimitiveType.TriangleStrip, 0, 2);
        }
    }

    /// <summary>
    /// Ends scene drawing and binds the cleared distortion buffer (RG = UV offset, additive). Call
    /// after the scene is complete; the scene target is not bound again this frame.
    /// </summary>
    public void BeginDistortion()
    {
        var device = _device!;
        device.SetRenderTarget(_distortion);
        device.Clear(Color.Transparent);
        _distortionDrawn = true;
    }

    /// <summary>Blooms the scene and resolves it into <paramref name="destination"/> (null = back buffer).</summary>
    public void EndScene(RenderTarget2D? destination)
    {
        var device = _device!;
        var effect = _effect!;
        var scene = _scene!;
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        device.SetVertexBuffer(_quad);

        var bloom = BloomEnabled && BloomIntensity > 0f;
        if (bloom)
        {
            effect.Parameters["Threshold"].SetValue(new Vector2(BloomThreshold, BloomKnee));
            Pass(device, effect, "Prefilter", scene, _levels[0]!);
            for (int i = 1; i < _levelCount; ++i)
                Pass(device, effect, "Downsample", _levels[i - 1]!, _levels[i]!);
            effect.Parameters["Radius"].SetValue(BloomRadius);
            device.BlendState = Add;
            for (int i = _levelCount - 1; i > 0; --i)
                Pass(device, effect, "Upsample", _levels[i]!, _levels[i - 1]!);
            device.BlendState = BlendState.Opaque;
        }

        var distort = _distortionDrawn;
        device.SetRenderTarget(destination);
        effect.CurrentTechnique = effect.Techniques[distort ? "CompositeDistorted" : "Composite"];
        // The upsample chain sums every level; dividing by the count keeps the intensity independent
        // of how many levels the target size allows (about the energy of one level).
        effect.Parameters["Intensity"].SetValue(bloom && _levelCount > 0 ? BloomIntensity / _levelCount : 0f);
        // Through the effect parameters: EffectPass.Apply rebinds the effect's textures from them.
        effect.Parameters["Source"].SetValue(scene);
        effect.Parameters["BloomTexture"].SetValue(_levels[0]);
        if (distort)
            effect.Parameters["DistortionTexture"].SetValue(_distortion);
        // Undistorted, the scene is sampled 1:1 (point); distorted, at fractional offsets (linear).
        Draw(device, effect, distort ? SamplerState.LinearClamp : SamplerState.PointClamp, SamplerState.LinearClamp, SamplerState.PointClamp);
        effect.Parameters["Source"].SetValue((Texture2D?)null);
        effect.Parameters["BloomTexture"].SetValue((Texture2D?)null);
        if (distort)
            effect.Parameters["DistortionTexture"].SetValue((Texture2D?)null);
        device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    private static void Pass(GraphicsDevice device, Effect effect, string technique, RenderTarget2D source, RenderTarget2D target)
    {
        device.SetRenderTarget(target);
        effect.CurrentTechnique = effect.Techniques[technique];
        effect.Parameters["TexelSize"].SetValue(new Vector2(1f / source.Width, 1f / source.Height));
        effect.Parameters["Source"].SetValue(source);
        Draw(device, effect, SamplerState.LinearClamp, SamplerState.LinearClamp, SamplerState.PointClamp);
        effect.Parameters["Source"].SetValue((Texture2D?)null);
    }

    private static void Draw(GraphicsDevice device, Effect effect, SamplerState sampler0, SamplerState sampler1, SamplerState sampler2)
    {
        var passes = effect.CurrentTechnique.Passes;
        for (int i = 0; i < passes.Count; ++i)
        {
            passes[i].Apply();
            device.SamplerStates[0] = sampler0;
            device.SamplerStates[1] = sampler1;
            device.SamplerStates[2] = sampler2;
            device.DrawPrimitives(PrimitiveType.TriangleStrip, 0, 2);
        }
    }

    private void CreateTargets(GraphicsDevice device, int width, int height)
    {
        DisposeTargets();
        // PreserveContents: the opaque and translucent passes rebind these mid-frame.
        _scene = new RenderTarget2D(device, width, height, false, SurfaceFormat.HdrBlendable, DepthFormat.Depth24Stencil8, 0, RenderTargetUsage.PreserveContents);
        _sceneDepth = new RenderTarget2D(device, width, height, false, SurfaceFormat.Single, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _bindingOpaque[0] = new RenderTargetBinding(_scene);
        _bindingOpaque[1] = new RenderTargetBinding(_sceneDepth);
        _gBufferAlbedo = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _gBufferNormal = new RenderTarget2D(device, width, height, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _bindingGBuffer[0] = new RenderTargetBinding(_scene);
        _bindingGBuffer[1] = new RenderTargetBinding(_sceneDepth);
        _bindingGBuffer[2] = new RenderTargetBinding(_gBufferAlbedo);
        _bindingGBuffer[3] = new RenderTargetBinding(_gBufferNormal);
        // Signed offsets need a float format; half-float is blendable for the additive accumulation.
        _distortion = new RenderTarget2D(device, width, height, false, SurfaceFormat.HdrBlendable, DepthFormat.None);
        _levelCount = 0;
        int w = width, h = height;
        for (int i = 0; i < MaxLevels; ++i)
        {
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
            if (w < 4 || h < 4)
                break;
            // PreserveContents: each level is written by the downsample, then added to by the upsample.
            _levels[i] = new RenderTarget2D(device, w, h, false, SurfaceFormat.HdrBlendable, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            ++_levelCount;
        }
    }

    private void DisposeTargets()
    {
        _scene?.Dispose();
        _scene = null;
        _sceneDepth?.Dispose();
        _sceneDepth = null;
        _gBufferAlbedo?.Dispose();
        _gBufferAlbedo = null;
        _gBufferNormal?.Dispose();
        _gBufferNormal = null;
        _distortion?.Dispose();
        _distortion = null;
        for (int i = 0; i < _levels.Length; ++i)
        {
            _levels[i]?.Dispose();
            _levels[i] = null;
        }
    }

    public void Dispose()
    {
        DisposeTargets();
        _quad?.Dispose();
    }
}
