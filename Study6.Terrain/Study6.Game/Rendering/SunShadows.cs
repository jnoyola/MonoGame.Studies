using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>
/// Sun shadows at two scales. Near the camera, four cascades of a shadow map (Engel 2006; the standard of
/// Unity and Unreal), centred ahead of the view and moved in whole texels so edges don't crawl. Beyond them,
/// and for any mountain on the way to the sun, a horizon map: for every point of the coarse map, the height
/// below which the sun is hidden, found in one sweep over the land away from the sun. That runs on a
/// worker when the sun moves, and costs one texture sample per pixel at any distance.
/// </summary>
public sealed class SunShadows : IDisposable
{
    public const int Cascades = 4;
    private const int CascadeSize = 1536;
    private const float Depth = 1500f;
    private static readonly float[] HalfWidths = [13f, 42f, 130f, 420f];

    private readonly GraphicsDevice _device;
    private readonly RenderTarget2D _atlas;
    private readonly Effect _wipe;
    private readonly VertexBuffer _screen;
    private Texture2D? _horizon;
    private float[] _horizonHeights = [];
    private float[] _swept = [];
    private Vector3 _horizonSun;
    private MacroMap? _horizonWorld;
    private Vector3 _right, _up, _down;

    /// <summary>Each cascade's transform from camera-relative space, for drawing what casts into it.</summary>
    public readonly Matrix[] Matrices = new Matrix[Cascades];
    private readonly Vector2[] _centres = new Vector2[Cascades];
    /// <summary>Which cascades are drawn this frame.</summary>
    public readonly bool[] Due = new bool[Cascades];
    /// <summary>Draws every cascade next frame, after the ground has changed.</summary>
    public bool Refresh = true;
    private readonly (double X, double Y, double Z)[] _drawnAt = new (double, double, double)[Cascades];
    private Vector3 _drawnSun;
    private MacroMap? _drawnMap;
    private int _frame;

    /// <param name="wipe">Effects/Wipe: far depth everywhere.</param>
    public SunShadows(GraphicsDevice device, Effect wipe, VertexBuffer screen)
    {
        _device = device;
        _wipe = wipe;
        _screen = screen;
        _atlas = new RenderTarget2D(device, CascadeSize * 2, CascadeSize * 2, false, SurfaceFormat.Single, DepthFormat.Depth24, 0, RenderTargetUsage.PreserveContents);
    }

    /// <param name="wait">Have the far shadows ready now, rather than a few frames from now.</param>
    public void Update(SceneFrame frame, MacroMap map, bool wait)
    {
        var sun = frame.Air.SunDirection;
        _down = -sun;
        _right = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, sun));
        _up = Vector3.Cross(sun, _right);
        var view = new Matrix(
            _right.X, _up.X, _down.X / (2f * Depth), 0f,
            _right.Y, _up.Y, _down.Y / (2f * Depth), 0f,
            _right.Z, _up.Z, _down.Z / (2f * Depth), 0f,
            0f, 0f, 0.5f, 1f);
        frame.ShadowAxes[0] = new Vector4(view.M11, view.M21, view.M31, view.M41);
        frame.ShadowAxes[1] = new Vector4(view.M12, view.M22, view.M32, view.M42);
        frame.ShadowAxes[2] = new Vector4(view.M13, view.M23, view.M33, view.M43);
        // Turned light needs every cascade anew.
        var turned = Vector3.DistanceSquared(sun, _drawnSun) > 1e-10f || map != _drawnMap || Refresh;
        (_drawnSun, _drawnMap, Refresh) = (sun, map, false);
        ++_frame;
        for (int c = 0; c < Cascades; ++c)
        {
            // The two far cascades take turns, each every fourth frame: they hold still in the world meanwhile.
            Due[c] = turned || c < 2 || (_frame & 3) == (c - 2) * 2;
            var half = HalfWidths[c];
            var texel = half * 2f / CascadeSize;
            var ahead = frame.Forward * (half * 0.72f);
            // Snap where the cascade stands in the world, then take the eye away again.
            double ex = Dot(frame.Eye, _right), ey = Dot(frame.Eye, _up);
            var ez = Dot(frame.Eye, _down);
            if (Due[c])
            {
                _drawnAt[c] = (Math.Round((ex + Vector3.Dot(ahead, _right)) / texel) * texel,
                    Math.Round((ey + Vector3.Dot(ahead, _up)) / texel) * texel, ez);
            }
            var x = (float)(_drawnAt[c].X - ex);
            var y = (float)(_drawnAt[c].Y - ey);
            _centres[c] = new Vector2(x, y);
            // Its depths were taken from where the eye was then.
            frame.Cascades[c] = new Vector4(x, y, 1f / half, (float)((ez - _drawnAt[c].Z) / (2f * Depth)));
            Matrices[c] = view * Matrix.CreateTranslation(-x, -y, 0f) * Matrix.CreateScale(1f / half, 1f / half, 1f);
        }
        frame.ShadowTexel = new Vector2(1f / (CascadeSize * 2), 0.05f / (2f * Depth));
        frame.ShadowMap = _atlas;

        UpdateHorizon(map, sun, wait);
        frame.HorizonMap = _horizon;
        frame.HorizonFrame = new Vector3(frame.Eye.X + map.Half, frame.Eye.Z + map.Half, 1f / map.WorldSize);

        static double Dot(Vector3 a, Vector3 b) => (double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z;
    }

    public void Begin()
    {
        _device.SetRenderTarget(_atlas);
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    /// <summary>Aims at a cascade's quarter of the atlas and wipes it, by drawing, as a clear would wipe all four.</summary>
    public void SetCascade(int cascade)
    {
        _device.Viewport = new Viewport((cascade & 1) * CascadeSize, (cascade >> 1) * CascadeSize, CascadeSize, CascadeSize);
        _device.DepthStencilState = _wipeDepth;
        _device.SetVertexBuffer(_screen);
        _wipe.CurrentTechnique.Passes[0].Apply();
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, 1);
        _device.DepthStencilState = DepthStencilState.Default;
    }

    private readonly DepthStencilState _wipeDepth = new() { DepthBufferFunction = CompareFunction.Always };

    /// <summary>Whether a camera-relative box can cast into a cascade.</summary>
    public bool Casts(int cascade, Vector3 min, Vector3 max)
    {
        var centre = (min + max) * 0.5f;
        var half = (max - min) * 0.5f;
        float Reach(Vector3 axis) => MathF.Abs(axis.X) * half.X + MathF.Abs(axis.Y) * half.Y + MathF.Abs(axis.Z) * half.Z;
        var width = HalfWidths[cascade];
        return MathF.Abs(Vector3.Dot(centre, _right) - _centres[cascade].X) < width + Reach(_right)
            && MathF.Abs(Vector3.Dot(centre, _up) - _centres[cascade].Y) < width + Reach(_up);
    }

    private volatile bool _sweeping, _sweepDone;
    private Action<object?>? _sweep;

    /// <summary>Sweeps on a worker when the sun has moved; the last sweep serves until the next is done.</summary>
    private void UpdateHorizon(MacroMap map, Vector3 sun, bool wait)
    {
        var changed = _horizonWorld != map;
        if (_sweeping && (changed || wait))
            SpinWait.SpinUntil(() => !_sweeping);
        if (_sweepDone)
        {
            _sweepDone = false;
            if (!changed)
                _horizon!.SetData(_horizonHeights);
        }
        if (_sweeping || (!changed && Vector3.DistanceSquared(_horizonSun, sun) < 0.004f * 0.004f))
            return;
        _horizonWorld = map;
        _horizonSun = sun;
        var n = map.Resolution;
        if (_horizon is null || _horizon.Width != n)
        {
            _horizon?.Dispose();
            _horizon = new Texture2D(_device, n, n, false, SurfaceFormat.Single);
            _horizonHeights = new float[n * n];
            _swept = new float[n * n];
        }
        if (changed || wait)
        {
            SweepHorizon(map, sun);
            _horizon.SetData(_horizonHeights);
            return;
        }
        _sweeping = true;
        _sweep ??= _ =>
        {
            SweepHorizon(_horizonWorld!, _horizonSun);
            _sweepDone = true;
            _sweeping = false;
        };
        ThreadPool.QueueUserWorkItem(_sweep, null, preferLocal: false);
    }

    /// <summary>
    /// From the sun's side across, each point's shade height is that of the point one step sunward, or that
    /// point's own ground if higher, less the drop of a sunbeam over the step.
    /// </summary>
    private void SweepHorizon(MacroMap map, Vector3 sun)
    {
        var n = map.Resolution;
        var alongX = MathF.Abs(sun.X) >= MathF.Abs(sun.Z);
        var major = alongX ? sun.X : sun.Z;
        var minor = alongX ? sun.Z : sun.X;
        var step = major >= 0f ? 1 : -1;
        var slant = minor / MathF.Max(1e-4f, MathF.Abs(major));
        var drop = sun.Y / MathF.Max(1e-4f, MathF.Abs(major)) * map.Cell;
        const float never = -9999f;
        int Index(int a, int b) => alongX ? b * n + a : a * n + b;
        for (int k = 0; k < n; ++k)
        {
            var a = step > 0 ? n - 1 - k : k;
            for (int b = 0; b < n; ++b)
            {
                var i = Index(a, b);
                if (k == 0)
                {
                    _swept[i] = never;
                    continue;
                }
                var from = b + slant;
                var lower = (int)MathF.Floor(from);
                var f = from - lower;
                float Shade(int at)
                {
                    if (at < 0 || at >= n)
                        return never;
                    var j = Index(a + step, at);
                    return MathF.Max(_swept[j], map.Height[j]);
                }
                _swept[i] = Shade(lower) * (1f - f) + Shade(lower + 1) * f - drop;
            }
        }
        for (int i = 0; i < _swept.Length; ++i)
            _horizonHeights[i] = _swept[i] - 5f;   // the coarse map isn't the ground itself: only clear cases
    }

    public void Dispose()
    {
        _atlas.Dispose();
        _horizon?.Dispose();
    }
}
