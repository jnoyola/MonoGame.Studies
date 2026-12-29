using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Foliage;

/// <summary>One plant, rock or clump of grass: 28 bytes.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct PlantInstance
{
    /// <summary>Within its cell, whose corner is subtracted from the camera on the CPU: exact anywhere.</summary>
    public Vector3 Position;
    public float Scale;
    /// <summary>Cosine and sine of its yaw, and the X and Z of its up direction, as -1..1 in bytes.</summary>
    public Color Turn;
    /// <summary>Colour, and a random phase.</summary>
    public Color Tint;
    /// <summary>Grass: the tip's colour, and stiffness. Plants: the colour they turn to far away.</summary>
    public Color Tip;

    // Bytes only arrive as 0..1 under the Color usage on OpenGL.
    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(16, VertexElementFormat.Color, VertexElementUsage.Color, 1),
        new VertexElement(20, VertexElementFormat.Color, VertexElementUsage.Color, 2),
        new VertexElement(24, VertexElementFormat.Color, VertexElementUsage.Color, 3));

    public static Color PackTurn(float yaw, float tiltX, float tiltZ) => new(
        MathF.Cos(yaw) * 0.5f + 0.5f, MathF.Sin(yaw) * 0.5f + 0.5f, tiltX * 0.5f + 0.5f, tiltZ * 0.5f + 0.5f);
}
