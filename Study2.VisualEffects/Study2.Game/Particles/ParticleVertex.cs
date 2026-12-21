using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Particles;

public struct ParticleVertex : IVertexType 
{
    public static readonly VertexDeclaration VertexDeclaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(24, VertexElementFormat.Single, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(28, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 3),
        new VertexElement(36, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(40, VertexElementFormat.Single, VertexElementUsage.TextureCoordinate, 4),
        new VertexElement(44, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 5),
        new VertexElement(60, VertexElementFormat.Single, VertexElementUsage.TextureCoordinate, 6),
        new VertexElement(64, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 7),
        new VertexElement(76, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 8)
    );

    /// <summary> The layout of this vertex data, compatible with the default MonoGame SkinnedEffect. </summary>
    readonly VertexDeclaration IVertexType.VertexDeclaration => VertexDeclaration;

    /// <summary> The position of the particle. </summary>
    public required Vector3 Position;

    /// <summary> The orientation of the particle, used for velocity and axis alignment. </summary>
    public required Vector3 Orientation;

    /// <summary> The rotation of the particle in radians. </summary>
    public required float Rotation;

    /// <summary> The size of the particle. </summary>
    public required Vector2 Size;

    /// <summary> The color of the particle. </summary>
    public required Color Color;

    /// <summary> The hardness of the particle's edge. </summary>
    public required float EdgeHardness;

    /// <summary> x = erosion threshold (0..1), y = per-particle noise seed, z = noise strength, w = noise scale. </summary>
    public Vector4 Erosion;

    /// <summary> Heat-band scale; only used by emitters with heat bands. </summary>
    public float Heat;

    /// <summary> The particle's emitter's position: the centre for lit volume normals (instances of one template share a draw). </summary>
    public Vector3 VolumeCenter;

    /// <summary>
    /// x = the particle's material (its batch's row of the material table, ParticleRenderStore); then what
    /// the vertex stage needs and can't read from the table: y = its orientation mode, z = its first
    /// outline (SpriteCutouts), w = how many outlines (mask cells) it picks from.
    /// </summary>
    public Vector4 Material;
}