using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Particles;
using Study2.Game.Rendering;

namespace Study2.Game;

/// <summary>
/// The shared sprite material. Every batch's render settings (what used to be set as shader parameters
/// before each draw) are one row of a float texture, and its shape mask is a place in one
/// <see cref="SpriteAtlas"/>, so each sprite vertex carries its batch's number and the pixel shader reads
/// its settings from the table. Sprites of any template can then share a draw: adjacent translucent runs
/// in the back-to-front order draw as one (see <see cref="MarkJoinedRuns"/>), keeping that order, and only
/// what needs other render state breaks them (single-layer emitters' stencil, ribbons, meshes). This is
/// the material-instance data model of bindless and "uber shader" particle renderers: per-particle
/// material indices into a table of parameters, one shader for many looks (Unity VFX Graph and Niagara
/// GPU particles read per-particle attributes from buffers; MonoGame on OpenGL has no buffer textures, so
/// the table is a float texture, as the light lists are). Built once at load: the settings are fixed then.
/// </summary>
public partial class Game
{
    /// <summary>
    /// Texels (float4) a material takes, in this order (Particle.fx reads them by these columns):
    /// 0: emissive, emissive opacity, lit (0/1), soft distance.
    /// 1: the mask's atlas rect (xy offset, zw scale; zw = 0: no mask, the round falloff).
    /// 2: mask variants, alpha clip (single layer), heat bands (0/1), incandescence.
    /// 3: volume normal radius (0 = off), volume normal amount, shape (0 sphere, 1 cylinder), mask bump.
    /// 4: specular strength, specular exponent, transmission from the key, ambient transmission.
    /// 5: reflectivity, distortion, unused, unused.
    /// 6..9: the heat palette, outer to core.
    /// </summary>
    private const int MaterialTexels = 10;

    private readonly SpriteAtlas _spriteAtlas = new();
    private Texture2D? _materialTable;
    private readonly bool[] _batchIsPlainSprite = new bool[MaxEmitters];   // joins adjacent runs
    private readonly SpriteCutouts _spriteCutouts = new();
    // Each sprite batch's outlines (SpriteCutouts): the first one's number, and how many (one per mask cell).
    private readonly Vector2[] _batchCutouts = new Vector2[MaxEmitters];

    /// <summary>Registers the sprite batches' masks in the atlas, builds it and writes the material table (load time).</summary>
    private void BuildMaterials()
    {
        var atlasIndex = new int[_batchCount];
        for (int b = 0; b < _batchCount; ++b)
        {
            ref readonly var e = ref _batchRenderSettings[b];
            var sprite = e.Ribbon is null && e.MeshAsset is null;
            atlasIndex[b] = sprite && e.TextureAsset is { } asset ? _spriteAtlas.Add(asset) : -1;
            _batchIsPlainSprite[b] = sprite && !e.SingleLayer;
        }
        _spriteAtlas.Build(GraphicsDevice, Content.Load<Texture2D>);
        for (int b = 0; b < _batchCount; ++b)
        {
            ref readonly var e = ref _batchRenderSettings[b];
            var variants = atlasIndex[b] >= 0 ? Math.Max(e.TextureVariants, 1) : 1;
            _batchCutouts[b] = new Vector2(_spriteCutouts.Register(_spriteAtlas, atlasIndex[b], variants), variants);
        }
        _spriteAtlas.ReleaseTexels();
        _spriteCutouts.Initialize(GraphicsDevice);
        _particleParameters!.Cutouts.SetValue(_spriteCutouts.Table);

        var table = new Vector4[MaterialTexels * Math.Max((int)_batchCount, 1)];
        for (int b = 0; b < _batchCount; ++b)
        {
            ref readonly var e = ref _batchRenderSettings[b];
            var row = b * MaterialTexels;
            // Ribbons sample their own mask (it may wrap along the band), so theirs is the whole texture.
            var rect = atlasIndex[b] >= 0 ? _spriteAtlas.Rect(atlasIndex[b])
                : e.Ribbon is not null && e.TextureAsset is not null ? new Vector4(0f, 0f, 1f, 1f)
                : Vector4.Zero;
            var volumeNormal = e.Lit && e.VolumeNormalShape != VolumeNormalShape.None;
            table[row + 0] = new Vector4(e.Emissive, e.EmissiveOpacity, e.Lit ? 1f : 0f, e.SoftDistance);
            table[row + 1] = rect;
            table[row + 2] = new Vector4(Math.Max(e.TextureVariants, 1), e.SingleLayer ? 0.5f : 0f, e.HeatBands ? 1f : 0f, e.Incandescence);
            table[row + 3] = new Vector4(volumeNormal ? e.VolumeNormalRadius : 0f, e.VolumeNormalAmount,
                e.VolumeNormalShape == VolumeNormalShape.Cylinder ? 1f : 0f, e.MaskBump);
            table[row + 4] = new Vector4(e.Specular, MathF.Pow(2f, 2f + 8f * e.Smoothness), e.Transmission, e.TransmissionAmbient);
            table[row + 5] = new Vector4(e.Reflectivity, e.Distortion, 0f, 0f);
            table[row + 6] = e.HeatPalette.Outer.ToVector4();
            table[row + 7] = e.HeatPalette.Mid.ToVector4();
            table[row + 8] = e.HeatPalette.Inner.ToVector4();
            table[row + 9] = e.HeatPalette.Core.ToVector4();
        }
        _materialTable = new Texture2D(GraphicsDevice, MaterialTexels, Math.Max((int)_batchCount, 1), false, SurfaceFormat.Vector4);
        _materialTable.SetData(table);
    }

    /// <summary>
    /// Marks which translucent runs draw with the run before them (game thread, after the vertices are
    /// built): plain sprite runs next to each other in the order, whose vertices are therefore next to
    /// each other too. Counts the translucent draws for the HUD.
    /// </summary>
    private void MarkJoinedRuns()
    {
        var packet = _preparePacket;
        var draws = 0;
        for (int run = 0; run < _runCount; ++run)
        {
            var joins = run > 0
                && _runPass[run] == _runPass[run - 1]
                && _batchIsPlainSprite[_runBatch[run]] && _batchIsPlainSprite[_runBatch[run - 1]]
                && packet.RunVertexStart[run] == packet.RunVertexStart[run - 1] + packet.RunVertexCount[run - 1];
            packet.RunJoinsPrevious[run] = joins;
            if (_runPass[run] == RunPass.Translucent && !joins)
                ++draws;
        }
        packet.TranslucentRuns = draws;
    }

    private void DisposeMaterials()
    {
        _spriteAtlas.Dispose();
        _spriteCutouts.Dispose();
        _materialTable?.Dispose();
    }
}
