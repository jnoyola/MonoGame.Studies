using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study5.Game.Rendering;

/// <summary>The sword, built from tapered bars: the grip at the origin, pointing up +Y, the edge along +Z.</summary>
public static class WeaponMeshes
{
    private static readonly Color Steel = new(196, 204, 218), Edge = new(236, 242, 250), Leather = new(72, 46, 32), Brass = new(190, 146, 74);

    public static StaticMesh BuildSword(GraphicsDevice device)
    {
        var b = new SceneGeometryBuilder();
        b.AddBar(-0.2f, -0.15f, new(0.024f, 0.03f), new(0.028f, 0.034f), Brass);
        b.AddBar(-0.15f, 0.08f, new(0.013f, 0.017f), new(0.014f, 0.019f), Leather);
        b.AddBar(0.08f, 0.115f, new(0.024f, 0.13f), new(0.02f, 0.11f), Brass);
        b.AddBar(0.115f, 0.9f, new(0.013f, 0.03f), new(0.01f, 0.024f), Steel);
        b.AddBar(0.115f, 0.9f, new(0.003f, 0.043f), new(0.003f, 0.036f), Edge);
        b.AddBar(0.9f, 1.05f, new(0.01f, 0.036f), new(0.002f, 0.001f), Edge);
        return b.BuildMesh(device);
    }
}
