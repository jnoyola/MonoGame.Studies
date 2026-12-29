using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study5.Game.Presentation;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct VfxVertex : IVertexType
{
    public Vector3 Position;
    public Vector4 Color;
    public Vector4 Shape;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector4, VertexElementUsage.Color, 0),
        new VertexElement(28, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0));

    readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>Builds the particles', trails' and spells' quads each frame and draws them all at once.</summary>
public sealed class VfxRenderer : IDisposable
{
    private const int MaxQuads = 6000;
    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly EffectParameter _viewProjection;
    private readonly VfxVertex[] _vertices = new VfxVertex[MaxQuads * 4];
    private readonly DynamicVertexBuffer _buffer;
    private readonly IndexBuffer _indices;
    private int _quads;
    private Vector3 _eye, _right, _up;

    public VfxRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _effect = content.Load<Effect>("Effects/Vfx");
        _viewProjection = _effect.Parameters["ViewProjection"];
        _buffer = new DynamicVertexBuffer(device, VfxVertex.Declaration, _vertices.Length, BufferUsage.WriteOnly);
        var indices = new ushort[MaxQuads * 6];
        for (int i = 0; i < MaxQuads; ++i)
        {
            var v = i * 4;
            (indices[i * 6], indices[i * 6 + 1], indices[i * 6 + 2]) = ((ushort)v, (ushort)(v + 1), (ushort)(v + 2));
            (indices[i * 6 + 3], indices[i * 6 + 4], indices[i * 6 + 5]) = ((ushort)v, (ushort)(v + 2), (ushort)(v + 3));
        }
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        _indices.SetData(indices);
    }

    public void Begin(Vector3 eye, Matrix view)
    {
        _quads = 0;
        _eye = eye;
        _right = new Vector3(view.M11, view.M21, view.M31);
        _up = new Vector3(view.M12, view.M22, view.M32);
    }

    public void Add(VfxStore store)
    {
        for (int i = 0; i < store.Count; ++i)
        {
            ref readonly var p = ref store.Particles[i];
            var t = p.Age / p.Life;
            var size = MathHelper.Lerp(p.Size, p.EndSize, 1f - (1f - t) * (1f - t));
            var color = p.Color * (p.Shape == VfxShape.Ring ? (1f - t) * (1f - t) : 1f - t * t);
            if (p.Shape == VfxShape.Streak)
                Streak(p.Position, p.Position - p.Velocity * p.Number, size, color);
            else if (p.Normal != Vector3.Zero)
            {
                var across = Vector3.Normalize(Vector3.Cross(p.Normal, MathF.Abs(p.Normal.Y) < 0.9f ? Vector3.Up : Vector3.Right));
                Quad(p.Position, across * size, Vector3.Cross(p.Normal, across) * size, color, p.Shape, p.Shape == VfxShape.Ring ? p.Number : 0f);
            }
            else if (p.Shape == VfxShape.Ring)
                Quad(p.Position, _right * size, _up * size, color, p.Shape, p.Number);
            else
                Glow(p.Position, size, color, p.Shape, p.Number);
        }
    }

    public void Glow(Vector3 position, float size, Vector4 color, VfxShape shape = VfxShape.Glow, float turn = 0f)
    {
        var (sin, cos) = MathF.SinCos(turn);
        Quad(position, (_right * cos + _up * sin) * size, (_up * cos - _right * sin) * size, color, shape, 0f);
    }

    public void Streak(Vector3 head, Vector3 tail, float width, Vector4 color)
    {
        var along = (head - tail) * 0.5f;
        if (along.LengthSquared() < width * width)
            along = _up * width;
        var middle = (head + tail) * 0.5f;
        var side = Vector3.Cross(along, _eye - middle);
        if (side.LengthSquared() < 1e-10f)
            return;
        Quad(middle, along, Vector3.Normalize(side) * width, color, VfxShape.Streak, 0f);
    }

    /// <summary>A weapon's ribbon, fading by age.</summary>
    public void Trail(WeaponTrail trail, Vector3 color, float life)
    {
        for (int i = 1; i < trail.Count && _quads < MaxQuads; ++i)
        {
            ref readonly var a = ref trail.Points[i - 1];
            ref readonly var b = ref trail.Points[i];
            if (b.Starts)
                continue;
            var fadeA = 1f - a.Age / life;
            var fadeB = 1f - b.Age / life;
            var v = _quads++ * 4;
            // Slightly solid, so the ribbon still reads over a bright floor.
            var ca = new Vector4(color * fadeA, 0.12f * fadeA);
            var cb = new Vector4(color * fadeB, 0.12f * fadeB);
            _vertices[v] = new VfxVertex { Position = a.Inner, Color = ca, Shape = new Vector4(fadeA, 0f, (float)VfxShape.Trail, 0f) };
            _vertices[v + 1] = new VfxVertex { Position = a.Outer, Color = ca, Shape = new Vector4(fadeA, 1f, (float)VfxShape.Trail, 0f) };
            _vertices[v + 2] = new VfxVertex { Position = b.Outer, Color = cb, Shape = new Vector4(fadeB, 1f, (float)VfxShape.Trail, 0f) };
            _vertices[v + 3] = new VfxVertex { Position = b.Inner, Color = cb, Shape = new Vector4(fadeB, 0f, (float)VfxShape.Trail, 0f) };
        }
    }

    private void Quad(Vector3 centre, Vector3 u, Vector3 v, Vector4 color, VfxShape shape, float number)
    {
        if (_quads >= MaxQuads)
            return;
        var i = _quads++ * 4;
        _vertices[i] = new VfxVertex { Position = centre - u - v, Color = color, Shape = new Vector4(-1f, -1f, (float)shape, number) };
        _vertices[i + 1] = new VfxVertex { Position = centre + u - v, Color = color, Shape = new Vector4(1f, -1f, (float)shape, number) };
        _vertices[i + 2] = new VfxVertex { Position = centre + u + v, Color = color, Shape = new Vector4(1f, 1f, (float)shape, number) };
        _vertices[i + 3] = new VfxVertex { Position = centre - u + v, Color = color, Shape = new Vector4(-1f, 1f, (float)shape, number) };
    }

    public void Draw(Matrix viewProjection)
    {
        if (_quads == 0)
            return;
        _buffer.SetData(_vertices, 0, _quads * 4, SetDataOptions.Discard);
        _device.BlendState = BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;
        _viewProjection.SetValue(viewProjection);
        _device.SetVertexBuffer(_buffer);
        _device.Indices = _indices;
        _effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _quads * 2);
    }

    public void Dispose()
    {
        _buffer.Dispose();
        _indices.Dispose();
    }
}
