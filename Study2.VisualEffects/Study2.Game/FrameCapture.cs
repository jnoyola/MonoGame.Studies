
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game;

public sealed class FrameCapture
{
    private readonly GraphicsDevice _gd;
    private readonly RenderTarget2D _rt;

    public FrameCapture(GraphicsDevice gd, int w = 1280, int h = 720)
    {
        _gd = gd;
        _rt = new RenderTarget2D(gd, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
    }

    // times: seconds since launch, ascending. dt: fixed step (e.g. 1/120f).
    public void Run(string outDir, string label, float[] times, float dt,
                    Action reset, Action<float> step, Action<Color> drawScene, Color background)
    {
        Directory.CreateDirectory(outDir);
        reset();                       // reseed RNG, clear particles, StartFireball(), _time = 0
        float t = 0;
        foreach (var target in times)
        {
            while (t + dt * 0.5f < target) { step(dt); t += dt; }
            _gd.SetRenderTarget(_rt);
            _gd.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, background, 1f, 0);
            drawScene(background);
            _gd.SetRenderTarget(null);
            using var fs = File.Create(Path.Combine(outDir, $"{label}_{target:0.000}.png"));
            _rt.SaveAsPng(fs, _rt.Width, _rt.Height);
        }
    }
}