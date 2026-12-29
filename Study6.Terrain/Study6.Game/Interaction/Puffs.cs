using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Rendering;

namespace Study6.Game.Interaction;

/// <summary>Small soft particles, for spray. Fixed memory.</summary>
public sealed class Puffs : IDisposable
{
    private const int Capacity = 3000;

    private struct Corner(Vector4 position, Color color, Vector2 uv) : IVertexType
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

    private struct Puff
    {
        public Vector3 Position, Velocity;
        public Color Color;
        public float Seed;
        public float Age, Life, Size, Growth, Gravity, Alpha;
    }

    private readonly GraphicsDevice _device;
    private readonly DynamicVertexBuffer _vertices;
    private readonly IndexBuffer _indices;
    private readonly Corner[] _corners = new Corner[Capacity * 4];
    private readonly Puff[] _puffs = new Puff[Capacity];
    private int _count;
    private XorShiftRandom _random = new(1);

    public Puffs(GraphicsDevice device)
    {
        _device = device;
        _vertices = new DynamicVertexBuffer(device, Corner.Declaration, _corners.Length, BufferUsage.WriteOnly);
        var indices = new ushort[Capacity * 6];
        ReadOnlySpan<int> order = [0, 1, 2, 2, 1, 3];
        for (int i = 0; i < indices.Length; ++i)
            indices[i] = (ushort)(i / 6 * 4 + order[i % 6]);
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        _indices.SetData(indices);
    }

    /// <summary>Throws up <paramref name="count"/> puffs around a point.</summary>
    /// <param name="drift">Velocity all of them share.</param>
    public void Burst(Vector3 at, int count, Color color, float speed, float lift, float size, float growth, float life,
        float gravity, float alpha, Vector3 drift = default)
    {
        for (int i = 0; i < count && _count < Capacity; ++i)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            var reach = MathF.Sqrt(_random.NextSingle());
            var out_ = new Vector3(MathF.Cos(angle) * reach, 0f, MathF.Sin(angle) * reach);
            _puffs[_count++] = new Puff
            {
                Position = at + out_ * size,
                Seed = _random.NextSingle(),
                Velocity = drift + out_ * speed + Vector3.Up * lift * (0.4f + 0.6f * _random.NextSingle()),
                Color = Color.Lerp(color, Color.White, _random.NextSingle() * 0.12f),
                Life = life * (0.6f + 0.4f * _random.NextSingle()),
                Size = size * (0.6f + 0.8f * _random.NextSingle()),
                Growth = growth,
                Gravity = gravity,
                Alpha = alpha,
            };
        }
    }

    public void Update(float dt)
    {
        for (int i = 0; i < _count;)
        {
            ref var p = ref _puffs[i];
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                _puffs[i] = _puffs[--_count];
                continue;
            }
            p.Velocity.Y -= p.Gravity * dt;
            p.Velocity *= 1f - MathF.Min(1f, dt * (p.Gravity > 1f ? 0.4f : 2.4f));
            p.Position += p.Velocity * dt;
            p.Size += p.Growth * dt;
            ++i;
        }
    }

    /// <param name="solids">Over water: the scene without it, with distances, in place of the depth buffer.</param>
    public void Draw(SceneEffect effect, SceneFrame frame, Texture2D? solids)
    {
        if (_count == 0)
            return;
        var right = Vector3.Normalize(Vector3.Cross(frame.Forward, Vector3.Up));
        var up = Vector3.Cross(right, frame.Forward);
        for (int i = 0; i < _count; ++i)
        {
            ref var p = ref _puffs[i];
            var t = p.Age / p.Life;
            var color = p.Color;
            color.A = (byte)(255f * p.Alpha * (1f - t) * MathF.Min(1f, t * 10f + 0.3f));
            var centre = p.Position - frame.Eye;
            for (int k = 0; k < 4; ++k)
            {
                var uv = new Vector2((k & 1) * 2 - 1, (k >> 1) * 2 - 1);
                _corners[i * 4 + k] = new Corner(new Vector4(centre + (right * uv.X + up * uv.Y) * p.Size, p.Seed), color, uv);
            }
        }
        _vertices.SetData(_corners, 0, _count * 4, SetDataOptions.Discard);
        effect.Begin(frame);
        effect.Effect.CurrentTechnique = effect.Technique(solids is null ? "Puff" : "PuffOver");
        effect["Behind"]?.SetValue(solids);
        _device.BlendState = SceneTargets.Airy;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SetVertexBuffer(_vertices);
        _device.Indices = _indices;
        effect.Effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _count * 2);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    public void Dispose()
    {
        _vertices.Dispose();
        _indices.Dispose();
    }
}
