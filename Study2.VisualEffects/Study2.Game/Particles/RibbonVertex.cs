using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Particles;

/// <summary>One edge vertex of a ribbon: the CPU builds two per ribbon sample, one on each side.</summary>
public struct RibbonVertex : IVertexType
{
    public static readonly VertexDeclaration VertexDeclaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(20, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(24, VertexElementFormat.Single, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(28, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(44, VertexElementFormat.Single, VertexElementUsage.TextureCoordinate, 3),
        new VertexElement(48, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 4),
        new VertexElement(60, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 5)
    );

    readonly VertexDeclaration IVertexType.VertexDeclaration => VertexDeclaration;

    /// <summary>World position of this edge of the ribbon.</summary>
    public Vector3 Position;

    /// <summary>x = texture U along the ribbon, y = -1 / +1 across it.</summary>
    public Vector2 UV;

    public Color Color;

    public float EdgeHardness;

    /// <summary>x = erosion threshold, y = the strip's noise seed, z = noise strength, w = noise scale.</summary>
    public Vector4 Erosion;

    public float Heat;

    /// <summary>Unit direction along the ribbon (toward the head).</summary>
    public Vector3 Tangent;

    /// <summary>Unit direction across the ribbon, from the -1 edge to the +1 edge.</summary>
    public Vector3 Side;
}
