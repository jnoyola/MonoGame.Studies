using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study5.Game.Combat;

namespace Study5.Game.Rendering;

/// <summary>The weapons, built from tapered bars: the grip at the origin, pointing up +Y, the edge along +Z.</summary>
public static class WeaponMeshes
{
    private static readonly Color Steel = new(196, 204, 218), Edge = new(236, 242, 250), DarkSteel = new(104, 104, 116);
    private static readonly Color Leather = new(72, 46, 32), Brass = new(190, 146, 74), Wood = new(92, 62, 40);

    public static StaticMesh[] Build(GraphicsDevice device)
    {
        var meshes = new StaticMesh[Enum.GetValues<WeaponKind>().Length];
        foreach (var kind in Enum.GetValues<WeaponKind>())
        {
            var b = new SceneGeometryBuilder();
            switch (kind)
            {
                case WeaponKind.Sword:
                    b.AddBar(-0.2f, -0.15f, new(0.024f, 0.03f), new(0.028f, 0.034f), Brass);
                    b.AddBar(-0.15f, 0.08f, new(0.013f, 0.017f), new(0.014f, 0.019f), Leather);
                    b.AddBar(0.08f, 0.115f, new(0.024f, 0.13f), new(0.02f, 0.11f), Brass);
                    b.AddBar(0.115f, 0.9f, new(0.013f, 0.03f), new(0.01f, 0.024f), Steel);
                    b.AddBar(0.115f, 0.9f, new(0.003f, 0.043f), new(0.003f, 0.036f), Edge);
                    b.AddBar(0.9f, 1.05f, new(0.01f, 0.036f), new(0.002f, 0.001f), Edge);
                    break;
                case WeaponKind.Cleaver:
                    b.AddBar(-0.13f, 0.09f, new(0.014f, 0.019f), new(0.014f, 0.019f), Leather);
                    b.AddBar(0.09f, 0.12f, new(0.024f, 0.06f), new(0.024f, 0.06f), DarkSteel);
                    b.AddBar(0.12f, 0.72f, new(0.012f, 0.035f), new(0.012f, 0.066f), DarkSteel, z: 0.012f);
                    b.AddBar(0.12f, 0.72f, new(0.003f, 0.046f), new(0.003f, 0.08f), Steel, z: 0.018f);
                    b.AddBar(0.72f, 0.85f, new(0.01f, 0.08f), new(0.002f, 0.012f), Steel, z: 0.018f);
                    break;
                case WeaponKind.Hammer:
                    b.AddBar(-0.5f, 0.85f, new(0.017f, 0.019f), new(0.02f, 0.021f), Wood);
                    b.AddBar(-0.54f, -0.48f, new(0.034f, 0.034f), new(0.034f, 0.034f), DarkSteel);
                    b.AddBar(0.76f, 1.1f, new(0.1f, 0.2f), new(0.1f, 0.2f), DarkSteel);
                    b.AddBar(0.8f, 1.06f, new(0.115f, 0.13f), new(0.115f, 0.13f), new Color(78, 78, 88));
                    b.AddBar(0.79f, 1.07f, new(0.085f, 0.225f), new(0.085f, 0.225f), Steel);
                    break;
                case WeaponKind.Staff:
                    b.AddBar(-0.75f, 0.62f, new(0.014f, 0.016f), new(0.018f, 0.019f), Wood);
                    b.AddBar(0.58f, 0.66f, new(0.045f, 0.045f), new(0.055f, 0.055f), Brass);
                    b.AddBar(0.67f, 0.75f, new(0.012f, 0.012f), new(0.05f, 0.05f), new Color(110, 255, 90, 0));
                    b.AddBar(0.75f, 0.86f, new(0.05f, 0.05f), new(0.006f, 0.006f), new Color(110, 255, 90, 0));
                    break;
            }
            meshes[(int)kind] = b.BuildMesh(device);
        }
        return meshes;
    }
}
