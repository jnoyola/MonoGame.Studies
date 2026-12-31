using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study5.Game.Rendering;

/// <summary>
/// The HDR scene and its resolve: Study 2's bloom (threshold, a downsampled chain, a tent back up), then
/// one pass for tone, the punch of impacts, the grey of slow motion and the red of being hurt.
/// Edges are smoothed by 4x MSAA. Where the scene can't be multisampled, a last pass of FXAA does it instead.
/// </summary>
public sealed class PostProcess : IDisposable
{
    private const int MaxLevels = 5;

    // On macOS (OpenGL), resolving a multisampled scene stalled for a quarter of a second every 7 to 15 seconds.
    private static readonly int Samples = OperatingSystem.IsMacOS() ? 0 : 4;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly EffectParameter _source, _bloom, _texel, _punch, _grey, _edge;
    private readonly EffectTechnique _prefilter, _downsample, _upsample, _composite, _antialias;
    private readonly VertexBuffer _quad;
    private RenderTarget2D? _scene, _picture;
    private readonly RenderTarget2D?[] _levels = new RenderTarget2D?[MaxLevels];
    private int _levelCount;

    public float Punch, Grey;
    public Vector4 Edge;

    public PostProcess(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _effect = content.Load<Effect>("Effects/PostProcess");
        var p = _effect.Parameters;
        _source = p["Source"];
        _bloom = p["BloomTexture"];
        _texel = p["TexelSize"];
        _punch = p["Punch"];
        _grey = p["Grey"];
        _edge = p["Edge"];
        p["Threshold"].SetValue(new Vector2(1.05f, 0.25f));
        p["Intensity"].SetValue(0.55f);
        p["Radius"].SetValue(1.1f);
        _prefilter = _effect.Techniques["Prefilter"];
        _downsample = _effect.Techniques["Downsample"];
        _upsample = _effect.Techniques["Upsample"];
        _composite = _effect.Techniques["Composite"];
        _antialias = _effect.Techniques["Antialias"];
        _quad = new VertexBuffer(device, typeof(VertexPosition), 4, BufferUsage.WriteOnly);
        _quad.SetData(new[]
        {
            new VertexPosition(new Vector3(-1f, 1f, 0f)), new VertexPosition(new Vector3(1f, 1f, 0f)),
            new VertexPosition(new Vector3(-1f, -1f, 0f)), new VertexPosition(new Vector3(1f, -1f, 0f)),
        });
    }

    public void BeginScene(int width, int height, Color background)
    {
        if (_scene is null || _scene.Width != width || _scene.Height != height)
            CreateTargets(width, height);
        _device.SetRenderTarget(_scene);
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer | ClearOptions.Stencil, background, 1f, 0);
    }

    public void EndScene()
    {
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.BlendState = BlendState.Opaque;
        Pass(_prefilter, _scene!, _levels[0]);
        for (int i = 1; i < _levelCount; ++i)
            Pass(_downsample, _levels[i - 1]!, _levels[i]);
        _device.BlendState = BlendState.Additive;
        for (int i = _levelCount - 1; i > 0; --i)
            Pass(_upsample, _levels[i]!, _levels[i - 1]);
        _device.BlendState = BlendState.Opaque;
        _bloom.SetValue(_levels[0]);
        _punch.SetValue(Punch);
        _grey.SetValue(Grey);
        _edge.SetValue(Edge);
        Pass(_composite, _scene!, _picture);
        if (_picture is not null)
            Pass(_antialias, _picture, null);
    }

    private void Pass(EffectTechnique technique, RenderTarget2D from, RenderTarget2D? to)
    {
        _device.SetRenderTarget(to);
        _source.SetValue(from);
        _texel.SetValue(new Vector2(1f / from.Width, 1f / from.Height));
        _effect.CurrentTechnique = technique;
        technique.Passes[0].Apply();
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.LinearClamp;
        _device.SetVertexBuffer(_quad);
        _device.DrawPrimitives(PrimitiveType.TriangleStrip, 0, 2);
    }

    private void CreateTargets(int width, int height)
    {
        DisposeTargets();
        _scene = MultisampledTarget.CreateHdr(_device, width, height, Samples);
        // FXAA works on the finished picture, so it needs one to read. Otherwise the picture goes straight to the screen.
        _picture = _scene.MultiSampleCount > 1 ? null
            : new RenderTarget2D(_device, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        _levelCount = 0;
        for (int i = 0; i < MaxLevels && Math.Min(width, height) >> (i + 1) >= 8; ++i)
        {
            // Kept between passes: each level is drawn over again on the way back up.
            _levels[i] = new RenderTarget2D(_device, width >> (i + 1), height >> (i + 1), false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            ++_levelCount;
        }
    }

    private void DisposeTargets()
    {
        _scene?.Dispose();
        _picture?.Dispose();
        foreach (var level in _levels)
            level?.Dispose();
    }

    public void Dispose()
    {
        DisposeTargets();
        _quad.Dispose();
    }
}
