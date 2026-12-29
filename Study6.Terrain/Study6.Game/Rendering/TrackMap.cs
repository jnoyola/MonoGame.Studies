using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>A corner of a stamp or a puff.</summary>
public struct StampVertex(Vector4 position, Color color, Vector2 uv) : IVertexType
{
    public Vector4 Position = position;
    public Color Color = color;
    public Vector2 Uv = uv;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.Position, 0),
        new VertexElement(16, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(20, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

    readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>
/// Footprints and ruts around the camera: marks are remembered on the CPU and pressed into a texture the
/// ground shader reads, which dents soft surfaces (the deformable snow of Batman: Arkham Origins and Rise
/// of the Tomb Raider, here in lighting only). Marks fill in again after a while. Drawn only when
/// something changed.
/// </summary>
public sealed class TrackMap : IDisposable
{
    private const int Size = 1024;
    private const float Window = 64f;
    private const int Capacity = 700;
    private const float Lifetime = 90f;

    private struct Mark
    {
        public Vector2 Position, Forward;
        public float HalfWidth, HalfLength, Depth, Born;
    }

    private readonly GraphicsDevice _device;
    private readonly RenderTarget2D _target;
    private readonly DynamicVertexBuffer _vertices;
    private readonly IndexBuffer _indices;
    private readonly StampVertex[] _corners = new StampVertex[Capacity * 4];
    private readonly Mark[] _marks = new Mark[Capacity];
    private static readonly BlendState Deepest = new()
    {
        ColorBlendFunction = BlendFunction.Max,
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Max,
        AlphaSourceBlend = Blend.One,
        AlphaDestinationBlend = Blend.One,
    };
    private int _next, _count;
    private float _time, _drawnAt = -99f;
    private Vector2 _corner;
    private bool _changed = true;

    public Texture2D Texture => _target;

    public TrackMap(GraphicsDevice device)
    {
        _device = device;
        _target = new RenderTarget2D(device, Size, Size, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _vertices = new DynamicVertexBuffer(device, StampVertex.Declaration, _corners.Length, BufferUsage.WriteOnly);
        var indices = new ushort[Capacity * 6];
        for (int q = 0; q < Capacity; ++q)
        {
            ReadOnlySpan<int> order = [0, 1, 2, 2, 1, 3];
            for (int k = 0; k < 6; ++k)
                indices[q * 6 + k] = (ushort)(q * 4 + order[k]);
        }
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        _indices.SetData(indices);
    }

    public void Press(Vector3 at, Vector2 forward, float halfWidth, float halfLength, float depth)
    {
        _marks[_next] = new Mark
        {
            Position = new Vector2(at.X, at.Z),
            Forward = forward,
            HalfWidth = halfWidth,
            HalfLength = halfLength,
            Depth = depth,
            Born = _time,
        };
        _next = (_next + 1) % Capacity;
        _count = Math.Min(_count + 1, Capacity);
        _changed = true;
    }

    public void Clear()
    {
        _count = _next = 0;
        _changed = true;
    }

    /// <summary>The window's corner relative to the eye, one over its size, and a texel.</summary>
    public Vector4 Frame(Vector3 eye) => new(_corner.X - eye.X, _corner.Y - eye.Z, 1f / Window, 1f / Size);

    public void Draw(Effect effect, Vector3 eye, float dt)
    {
        _time += dt;
        // Moves in steps of whole texels, once the camera nears its edge.
        const float step = 8f;
        var corner = new Vector2(MathF.Floor(eye.X / step) * step, MathF.Floor(eye.Z / step) * step) - new Vector2(Window * 0.5f - step * 0.5f);
        if (corner != _corner)
        {
            _corner = corner;
            _changed = true;
        }
        if (!_changed && (_count == 0 || _time - _drawnAt < 0.5f))
            return;
        _changed = false;
        _drawnAt = _time;
        var quads = 0;
        for (int i = 0; i < _count; ++i)
        {
            ref var mark = ref _marks[i];
            var depth = mark.Depth * (1f - Noise.SmoothStep(Lifetime * 0.5f, Lifetime, _time - mark.Born));
            var at = (mark.Position - _corner) / Window;
            if (depth <= 0.01f || at.X < -0.05f || at.Y < -0.05f || at.X > 1.05f || at.Y > 1.05f)
                continue;
            var along = mark.Forward * mark.HalfLength / Window;
            var across = new Vector2(-mark.Forward.Y, mark.Forward.X) * mark.HalfWidth / Window;
            var color = new Color(depth, depth, depth);
            for (int k = 0; k < 4; ++k)
            {
                var uv = new Vector2((k & 1) * 2 - 1, (k >> 1) * 2 - 1);
                var p = at + across * uv.X + along * uv.Y;
                _corners[quads * 4 + k] = new StampVertex(new Vector4(p.X * 2f - 1f, 1f - p.Y * 2f, 0f, 1f), color, uv);
            }
            ++quads;
        }
        _device.SetRenderTarget(_target);
        _device.Clear(Color.Transparent);
        if (quads == 0)
            return;
        _vertices.SetData(_corners, 0, quads * 4, SetDataOptions.Discard);
        _device.BlendState = Deepest;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SetVertexBuffer(_vertices);
        _device.Indices = _indices;
        effect.CurrentTechnique = effect.Techniques["Stamp"];
        effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, quads * 2);
    }

    public void Dispose()
    {
        _target.Dispose();
        _vertices.Dispose();
        _indices.Dispose();
    }
}
