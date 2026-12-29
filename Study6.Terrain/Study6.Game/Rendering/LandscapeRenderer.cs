using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>Draws the landscape's nodes: the ground and its shadow, in a world's colours and a style's look.</summary>
public sealed class LandscapeRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly SceneEffect _ground;
    private readonly EffectTechnique _textured, _faceted, _levels, _shadow;
    private readonly EffectParameter? _nodeFrame, _morph, _skirt, _shape, _weightsA, _weightsB;
    private static readonly Comparison<TerrainNode> NearFirst = (a, b) => a.Distance.CompareTo(b.Distance);
    private readonly List<TerrainNode> _visible = [];
    private SurfacePatterns? _patterns;
    private PatternKind _patternKind;

    public bool ShowLevels;
    public int DrawnNodes => _visible.Count;

    public LandscapeRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _ground = new SceneEffect(content.Load<Effect>("Effects/Terrain"));
        _textured = _ground.Technique("Textured");
        _faceted = _ground.Technique("Faceted");
        _levels = _ground.Technique("Levels");
        _shadow = _ground.Technique("Shadow");
        _nodeFrame = _ground["NodeFrame"];
        _morph = _ground["Morph"];
        _skirt = _ground["SkirtDepth"];
        _shape = _ground["ShapeMap"];
        _weightsA = _ground["WeightMapA"];
        _weightsB = _ground["WeightMapB"];
    }

    /// <summary>Takes on a world's colours and a style's look. Patterns are made again only if their kind changed.</summary>
    public void Dress(WorldRecipe world, VisualStyle style)
    {
        if (_patterns is null || _patternKind != style.Patterns)
        {
            _patterns?.Dispose();
            _patterns = new SurfacePatterns(_device, style.Patterns);
            _patternKind = style.Patterns;
            for (int s = 0; s < Surface.Count; ++s)
                _ground[$"Pattern{s}"]?.SetValue(_patterns.Textures[s]);
        }
        var low = new Vector3[Surface.Count];
        var high = new Vector3[Surface.Count];
        var tiling = new float[Surface.Count];
        for (int s = 0; s < Surface.Count; ++s)
        {
            low[s] = Atmosphere.Linear(style.Recolor(world.Palette[s].Low));
            high[s] = Atmosphere.Linear(style.Recolor(world.Palette[s].High));
            tiling[s] = 1f / SurfacePatterns.Repeat[s];
        }
        _ground["LowColors"]?.SetValue(low);
        _ground["HighColors"]?.SetValue(high);
        _ground["Tiling"]?.SetValue(new[] { new Vector4(tiling[0], tiling[1], tiling[2], tiling[3]), new Vector4(tiling[4], tiling[5], tiling[6], tiling[7]) });
        _ground["Shine"]?.SetValue(new[] { new Vector4(0.02f, 0.02f, 0.02f, 0.06f) * style.Shine, new Vector4(0.06f, 0.1f, 0.35f, 0.05f) * style.Shine });
        _ground["Texturing"]?.SetValue(new Vector4(style.ToneContrast, style.Relief, style.Interlock, style.Variation));
        _ground["Strata"]?.SetValue(new Vector4(world.StrataAmount, 1f / world.StrataHeight, style.Contours, style.ContourSpacing));
        _ground["StrataColor"]?.SetValue(Atmosphere.Linear(style.Recolor(world.StrataColor)));
    }

    public void DrawShadow(Landscape landscape, SceneFrame frame, SunShadows shadows, int cascade)
    {
        _ground.BeginShadow(frame, shadows.Matrices[cascade]);
        _ground.Effect.CurrentTechnique = _shadow;
        _device.Indices = landscape.Indices;
        foreach (var node in landscape.Active)
        {
            // Far land's shade is the horizon map's.
            if (node.DistanceTo(frame.Eye) > 700f)
                continue;
            var min = new Vector3(node.X, node.MinHeight - 1f, node.Z) - frame.Eye;
            var max = new Vector3(node.X + node.Size, node.MaxHeight + 1f, node.Z + node.Size) - frame.Eye;
            if (!shadows.Casts(cascade, min, max))
                continue;
            SetNode(node, frame);
            _device.SetVertexBuffers(node.Slot!.Streams);
            _shadow.Passes[0].Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, Landscape.GridTriangles);
        }
    }

    private void SetNode(TerrainNode node, SceneFrame frame)
    {
        _nodeFrame?.SetValue(new Vector3(node.X - frame.Eye.X, node.Z - frame.Eye.Z, node.Size));
        _morph?.SetValue(Landscape.MorphRange(node));
        _skirt?.SetValue(node.Size / NodeLayout.Quads * (node.Size <= NodeLayout.Quads * frame.Style.MeshSpacing * 1.01f ? 0.25f : 2f));
    }

    public void Draw(Landscape landscape, SceneFrame frame)
    {
        _visible.Clear();
        foreach (var node in landscape.Active)
        {
            var pad = 1f + node.Size * 0.01f;
            var min = new Vector3(node.X, node.MinHeight - pad, node.Z);
            var max = new Vector3(node.X + node.Size, node.MaxHeight + pad, node.Z + node.Size);
            if (frame.Sees(min, max))
            {
                var reach = node.Size * 0.5f;
                node.Distance = new Vector2(node.X + reach - frame.Eye.X, node.Z + reach - frame.Eye.Z).Length() - reach;
                _visible.Add(node);
            }
        }
        _visible.Sort(NearFirst);   // what hills hide is then never shaded

        _ground.Begin(frame);
        _device.Indices = landscape.Indices;
        var style = frame.Style;
        foreach (var node in _visible)
        {
            var technique = ShowLevels ? _levels : style.Faceted ? _faceted : _textured;
            _ground.Effect.CurrentTechnique = technique;
            SetNode(node, frame);
            var slot = node.Slot!;
            _shape?.SetValue(slot.Shape);
            _weightsA?.SetValue(slot.WeightsA);
            _weightsB?.SetValue(slot.WeightsB);
            _device.SetVertexBuffers(slot.Streams);
            technique.Passes[0].Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, landscape.Triangles);
        }
    }

    public void Dispose()
    {
        _patterns?.Dispose();
    }
}
