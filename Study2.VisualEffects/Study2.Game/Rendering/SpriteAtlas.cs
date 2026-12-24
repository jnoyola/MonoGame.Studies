using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// Sprite shape masks packed into one texture at load, so sprites with different masks can share one draw
/// (each sprite's material says which part of the atlas is its mask; see ParticleRenderStore). Texels are
/// copied exactly, each mask with a border of its own edge texels repeated, so a bilinear read near an edge
/// (or a few texels past it, as the mask-bump and distortion taps reach) returns what clamping the mask
/// alone returned. Masks are placed on shelves (rows) tallest first. Atlases of the sprites a scene uses,
/// built at load, are how engines let different particle textures batch (Unity's Sprite Atlas, Unreal's
/// texture atlases with SubUV). The masks have no mips, so neither does the atlas. Load time only.
/// </summary>
public sealed class SpriteAtlas : IDisposable
{
    /// <summary>Texels of edge repeated around each mask: past the reach of any tap outside it.</summary>
    public const int Border = 8;

    private readonly List<string> _assets = [];
    private readonly List<Rectangle> _cells = [];   // each mask's texels inside the atlas, border excluded

    public Texture2D? Texture { get; private set; }

    // The atlas texels, kept from Build until ReleaseTexels, for fitting sprite outlines (SpriteCutouts).
    private Color[]? _texels;
    private int _width;

    /// <summary>A mask's texels in the atlas, border excluded.</summary>
    public Rectangle Cell(int index) => _cells[index];

    /// <summary>Whether an atlas texel can show (mask above zero); between Build and ReleaseTexels.</summary>
    public bool IsCovered(int x, int y) => (_texels ?? throw new InvalidOperationException("Texels released."))[y * _width + x].R > 0;

    /// <summary>Drops the CPU copy of the atlas once nothing needs it (load time).</summary>
    public void ReleaseTexels() => _texels = null;

    /// <summary>The index of a mask, registering it on first use (before <see cref="Build"/>; allocates).</summary>
    public int Add(string asset)
    {
        var index = _assets.IndexOf(asset);
        if (index >= 0)
            return index;
        if (Texture is not null)
            throw new InvalidOperationException($"Sprite mask '{asset}' registered after the atlas was built.");
        _assets.Add(asset);
        return _assets.Count - 1;
    }

    /// <summary>A mask's place in the atlas as a UV offset (xy) and scale (zw): atlas uv = xy + mask uv * zw.</summary>
    public Vector4 Rect(int index)
    {
        var cell = _cells[index];
        var size = new Vector2(Texture!.Width, Texture.Height);
        return new Vector4(cell.X / size.X, cell.Y / size.Y, cell.Width / size.X, cell.Height / size.Y);
    }

    /// <summary>Loads every registered mask and packs it (load time only).</summary>
    public void Build(GraphicsDevice device, Func<string, Texture2D> load)
    {
        if (Texture is not null)
            throw new InvalidOperationException("The sprite atlas is already built.");
        var masks = new Texture2D[_assets.Count];
        for (int i = 0; i < masks.Length; ++i)
            masks[i] = load(_assets[i]);

        // Shelves, tallest masks first; the atlas is as wide as the widest mask.
        var order = Enumerable.Range(0, masks.Length).OrderByDescending(i => masks[i].Height).ToArray();
        var width = 1;
        foreach (var mask in masks)
            width = Math.Max(width, mask.Width + 2 * Border);
        var places = new Point[masks.Length];
        int x = 0, y = 0, shelfHeight = 0;
        foreach (var i in order)
        {
            var w = masks[i].Width + 2 * Border;
            var h = masks[i].Height + 2 * Border;
            if (x + w > width)
            {
                x = 0;
                y += shelfHeight;
                shelfHeight = 0;
            }
            places[i] = new Point(x, y);
            x += w;
            shelfHeight = Math.Max(shelfHeight, h);
        }
        var height = Math.Max(y + shelfHeight, 1);

        var atlas = new Color[width * height];
        _cells.Clear();
        for (int i = 0; i < masks.Length; ++i)
        {
            var mask = masks[i];
            var pixels = new Color[mask.Width * mask.Height];
            mask.GetData(pixels);
            int ox = places[i].X, oy = places[i].Y;
            for (int ty = 0; ty < mask.Height + 2 * Border; ++ty)
            {
                var sy = Math.Clamp(ty - Border, 0, mask.Height - 1);
                for (int tx = 0; tx < mask.Width + 2 * Border; ++tx)
                {
                    var sx = Math.Clamp(tx - Border, 0, mask.Width - 1);
                    atlas[(oy + ty) * width + ox + tx] = pixels[sy * mask.Width + sx];
                }
            }
            _cells.Add(new Rectangle(ox + Border, oy + Border, mask.Width, mask.Height));
        }

        Texture = new Texture2D(device, width, height, mipmap: false, SurfaceFormat.Color);
        Texture.SetData(atlas);
        _texels = atlas;
        _width = width;
    }

    public void Dispose() => Texture?.Dispose();
}
