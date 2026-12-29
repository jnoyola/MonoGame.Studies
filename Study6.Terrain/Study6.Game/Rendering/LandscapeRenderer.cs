using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>The sculpting ring drawn on the ground.</summary>
public struct BrushRing
{
    public Vector3 Center;
    public float Radius;
    public bool Visible;
}

/// <summary>Draws the landscape's nodes: the ground, its shadow and its water, in a world's colours and a style's look.</summary>
public sealed class LandscapeRenderer : IDisposable
{
    public const int RippleCount = 4;

    private readonly GraphicsDevice _device;
    private readonly SceneEffect _ground, _water;
    private readonly EffectTechnique _textured, _texturedHoles, _faceted, _facetedHoles, _levels, _shadow;
    private readonly EffectParameter? _nodeFrame, _morph, _skirt, _shape, _weightsA, _weightsB, _waterPaint;
    private readonly EffectParameter? _waves, _seaShape, _breaking, _seaSets, _seaLook, _submerged, _waterStyle, _wetReach;
    private readonly EffectParameter? _waterNodeFrame, _waterMorph;
    private readonly EffectParameter? _brush, _trackMap, _trackFrame, _ripples, _behind, _facing, _toScreen;
    private readonly VertexBuffer _seaVertices;
    private readonly VertexBufferBinding[] _seaStreams = new VertexBufferBinding[2];
    public readonly Texture2D WaterMap;
    private static readonly Comparison<TerrainNode> NearFirst = (a, b) => a.Distance.CompareTo(b.Distance);
    private readonly List<TerrainNode> _visible = [];
    private SurfacePatterns? _patterns;
    private PatternKind _patternKind;

    public bool ShowLevels;
    /// <summary>The furthest waves move the water from where it rests, metres; and the height they wash up a shore.</summary>
    public float WaveReach, Wash;
    public BrushRing Ring;
    /// <summary>Rings on the water: world position, age in seconds, strength.</summary>
    public readonly Vector4[] Ripples = new Vector4[RippleCount];
    private readonly Vector4[] _relativeRipples = new Vector4[RippleCount];

    private readonly Vector4[] _columns = new Vector4[3];

    public int DrawnNodes => _visible.Count;

    public LandscapeRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _ground = new SceneEffect(content.Load<Effect>("Effects/Terrain"));
        _water = new SceneEffect(content.Load<Effect>("Effects/Water"));
        _textured = _ground.Technique("Textured");
        _texturedHoles = _ground.Technique("TexturedHoles");
        _faceted = _ground.Technique("Faceted");
        _facetedHoles = _ground.Technique("FacetedHoles");
        _levels = _ground.Technique("Levels");
        _shadow = _ground.Technique("Shadow");
        _nodeFrame = _ground["NodeFrame"];
        _morph = _ground["Morph"];
        _skirt = _ground["SkirtDepth"];
        _shape = _ground["ShapeMap"];
        _weightsA = _ground["WeightMapA"];
        _weightsB = _ground["WeightMapB"];
        _waterPaint = _ground["WaterPaint"];
        _brush = _ground["Brush"];
        _trackMap = _ground["TrackMap"];
        _trackFrame = _ground["TrackFrame"];
        _waterNodeFrame = _water["NodeFrame"];
        _waterMorph = _water["Morph"];
        _ripples = _water["Ripples"];
        _behind = _water["Behind"];
        _waves = _water["Waves"];
        _seaShape = _water["SeaShape"];
        _breaking = _water["Breaking"];
        _seaSets = _water["SeaSets"];
        _seaLook = _water["SeaLook"];
        _submerged = _water["Submerged"];
        _waterStyle = _water["WaterStyle"];
        _wetReach = _ground["WetReach"];
        _facing = _water["Facing"];
        _toScreen = _water["ToScreen"];
        WaterMap = WaterPatterns.Create(device);
        _water["WaterMap"]?.SetValue(WaterMap);

        // Open sea past the landscape: the same grid, flat and deep.
        var sea = new NodeVertex[NodeLayout.MeshVertices];
        Array.Fill(sea, new NodeVertex { Height = -NodeBuild.DeepestWater, CoarseHeight = -NodeBuild.DeepestWater, Coast = new Vector3(300f, 1f, 0f) });
        _seaVertices = new VertexBuffer(device, NodeVertex.Declaration, sea.Length, BufferUsage.WriteOnly);
        _seaVertices.SetData(sea);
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
        var softness = new float[Surface.Count];
        for (int s = 0; s < Surface.Count; ++s)
        {
            low[s] = Atmosphere.Linear(style.Recolor(world.Palette[s].Low));
            high[s] = Atmosphere.Linear(style.Recolor(world.Palette[s].High));
            tiling[s] = 1f / SurfacePatterns.Repeat[s];
            softness[s] = SurfaceTraits.All[s].Softness;
        }
        _ground["LowColors"]?.SetValue(low);
        _ground["HighColors"]?.SetValue(high);
        _ground["Tiling"]?.SetValue(new[] { new Vector4(tiling[0], tiling[1], tiling[2], tiling[3]), new Vector4(tiling[4], tiling[5], tiling[6], tiling[7]) });
        _ground["Softness"]?.SetValue(new[] { new Vector4(softness[0], softness[1], softness[2], softness[3]), new Vector4(softness[4], softness[5], softness[6], softness[7]) });
        _ground["Shine"]?.SetValue(new[] { new Vector4(0.02f, 0.02f, 0.02f, 0.06f) * style.Shine, new Vector4(0.06f, 0.1f, 0.35f, 0.05f) * style.Shine });
        _ground["Texturing"]?.SetValue(new Vector4(style.ToneContrast, style.Relief, style.Interlock, style.Variation));
        _ground["Strata"]?.SetValue(new Vector4(world.StrataAmount, 1f / world.StrataHeight, style.Contours, style.ContourSpacing));
        _ground["StrataColor"]?.SetValue(Atmosphere.Linear(style.Recolor(world.StrataColor)));
        _ground["WaterTint"]?.SetValue(Atmosphere.Linear(style.Recolor(world.WaterDeep)));
        DressWater(_water, world, style);
    }

    /// <summary>Gives an effect that includes WaterCommon.fxh a world's water in a style.</summary>
    public void DressWater(SceneEffect effect, WorldRecipe world, VisualStyle style)
    {
        var shallow = Atmosphere.Linear(style.Recolor(world.WaterShallow));
        effect["ShallowColor"]?.SetValue(shallow);
        effect["DeepColor"]?.SetValue(Atmosphere.Linear(style.Recolor(world.WaterDeep)));
        // Water takes out of light what its own colour lacks.
        var brightest = MathF.Max(shallow.X, MathF.Max(shallow.Y, shallow.Z));
        effect["Extinction"]?.SetValue((Vector3.One - shallow * (0.85f / MathF.Max(brightest, 0.01f))) * (1.5f / style.WaterClarity));
        effect["WaterStyle"]?.SetValue(new Vector4(style.WaterClarity, style.Waves, style.Foam, style.WaterSteps));
        effect["Facets"]?.SetValue(style.Faceted ? 1f : 0f);
        effect["WaterMap"]?.SetValue(WaterMap);
    }

    public void DrawShadow(Landscape landscape, SceneFrame frame, SunShadows shadows, int cascade)
    {
        _ground.BeginShadow(frame, shadows.Matrices[cascade]);
        _ground.Effect.CurrentTechnique = _shadow;
        // Coarse where a shadow texel is wider than what the detail would add; low-poly facets are all detail.
        var coarse = cascade > 0 && !frame.Style.Faceted;
        _device.Indices = coarse ? landscape.CoarseIndices : landscape.Indices;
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
            _skirt?.SetValue(coarse ? node.Size / NodeLayout.Quads * 0.4f : 0f);
            _device.SetVertexBuffers(node.Slot!.Streams);
            _shadow.Passes[0].Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, coarse ? Landscape.CoarseTriangles : Landscape.GridTriangles);
        }
    }

    private void SetNode(TerrainNode node, SceneFrame frame)
    {
        _nodeFrame?.SetValue(new Vector3(node.X - frame.Eye.X, node.Z - frame.Eye.Z, node.Size));
        _morph?.SetValue(Landscape.MorphRange(node));
        _skirt?.SetValue(node.HasHoles ? 0f : node.Size / NodeLayout.Quads * (node.Size <= NodeLayout.Quads * frame.Style.MeshSpacing * 1.01f ? 0.25f : 2f));
    }

    public void Draw(Landscape landscape, SceneFrame frame, TrackMap tracks)
    {
        _visible.Clear();
        foreach (var node in landscape.Active)
        {
            var pad = 1f + node.Size * 0.01f;
            // Waves stand over the highest ground of a node at sea.
            var top = node.HasWater ? MathF.Max(node.MaxHeight, node.WaterLevel + WaveReach) : node.MaxHeight;
            var min = new Vector3(node.X - WaveReach, node.MinHeight - pad, node.Z - WaveReach);
            var max = new Vector3(node.X + node.Size + WaveReach, top + pad, node.Z + node.Size + WaveReach);
            if (frame.Sees(min, max))
            {
                var reach = node.Size * 0.5f;
                node.Distance = new Vector2(node.X + reach - frame.Eye.X, node.Z + reach - frame.Eye.Z).Length() - reach;
                _visible.Add(node);
            }
        }
        _visible.Sort(NearFirst);   // what hills and waves hide is then never shaded

        _ground.Begin(frame);
        _wetReach?.SetValue(Wash);
        _brush?.SetValue(new Vector4(Ring.Center.X - frame.Eye.X, Ring.Center.Z - frame.Eye.Z, Ring.Radius, Ring.Visible ? 0.8f : 0f));
        _trackMap?.SetValue(tracks.Texture);
        _trackFrame?.SetValue(tracks.Frame(frame.Eye));
        _device.Indices = landscape.Indices;
        var style = frame.Style;
        foreach (var node in _visible)
        {
            var technique = ShowLevels ? _levels
                : style.Faceted ? (node.HasHoles ? _facetedHoles : _faceted)
                : node.HasHoles ? _texturedHoles : _textured;
            _ground.Effect.CurrentTechnique = technique;
            SetNode(node, frame);
            var slot = node.Slot!;
            _shape?.SetValue(slot.Shape);
            _weightsA?.SetValue(slot.WeightsA);
            _weightsB?.SetValue(slot.WeightsB);
            _waterPaint?.SetValue(node.Size / NodeLayout.Quads >= 7f ? 1f : 0f);
            _device.SetVertexBuffers(slot.Streams);
            technique.Passes[0].Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, landscape.Triangles);
        }
    }

    /// <summary>Whether any water is in view, of the nodes last drawn and the open sea past them.</summary>
    public bool SeesWater(Landscape landscape, SceneFrame frame)
    {
        foreach (var node in _visible)
        {
            if (node.HasWater)
                return true;
        }
        for (int i = 0; i < 9; ++i)
        {
            if (i != 4 && frame.Sees(SeaCorner(landscape, i) - Vector3.Up, SeaCorner(landscape, i) + new Vector3(landscape.Size, 1f, landscape.Size)))
                return true;
        }
        return false;
    }

    /// <summary>Of nine squares, the middle one the landscape itself.</summary>
    private static Vector3 SeaCorner(Landscape landscape, int i) => new((i % 3 - 1.5f) * landscape.Size, 0f, (i / 3 - 1.5f) * landscape.Size);

    /// <summary>After everything solid, over a copy of the scene in <paramref name="behind"/>.</summary>
    /// <param name="submerged">The eye is under the surface, or close enough that part of the view may be.</param>
    public void DrawWater(Landscape landscape, SceneFrame frame, Texture2D behind, Sea sea, bool submerged)
    {
        for (int i = 0; i < RippleCount; ++i)
            _relativeRipples[i] = new Vector4(Ripples[i].X - frame.Eye.X, Ripples[i].Y - frame.Eye.Z, Ripples[i].Z, Ripples[i].W);
        _water.Begin(frame);
        _ripples?.SetValue(_relativeRipples);
        _behind?.SetValue(behind);
        _waves?.SetValue(sea.Waves);
        _seaShape?.SetValue(sea.Shape);
        _breaking?.SetValue(sea.Breaking);
        _seaSets?.SetValue(sea.Sets);
        _seaLook?.SetValue(sea.Look);
        _submerged?.SetValue(submerged ? 1f : 0f);
        var style = frame.Style;
        _waterStyle?.SetValue(new Vector4(style.WaterClarity, style.Waves * sea.Ripples, style.Foam, style.WaterSteps));
        var forward = Vector2.Normalize(new Vector2(frame.Forward.X, frame.Forward.Z) + new Vector2(1e-5f, 0f));
        _facing?.SetValue(new Vector4(-forward.Y, forward.X, forward.X, forward.Y));
        var m = frame.ViewProjection;
        _columns[0] = new Vector4(m.M11, m.M21, m.M31, m.M41);
        _columns[1] = new Vector4(m.M12, m.M22, m.M32, m.M42);
        _columns[2] = new Vector4(m.M14, m.M24, m.M34, m.M44);
        _toScreen?.SetValue(_columns);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = submerged ? RasterizerState.CullNone : RasterizerState.CullCounterClockwise;
        var pass = _water.Effect.CurrentTechnique.Passes[0];
        foreach (var node in _visible)
        {
            if (!node.HasWater)
                continue;
            // Past the nearest ring no wave left is short enough to need every vertex; low-poly facets are all detail.
            var coarse = node.Level > 0 && !style.Faceted;
            _device.Indices = coarse ? landscape.CoarseIndices : landscape.Indices;
            _waterNodeFrame?.SetValue(new Vector3(node.X - frame.Eye.X, node.Z - frame.Eye.Z, node.Size));
            _waterMorph?.SetValue(Landscape.MorphRange(node));
            _device.SetVertexBuffers(node.Slot!.Streams);
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, coarse ? Landscape.CoarseTriangles : Landscape.GridTriangles);
        }

        _device.Indices = landscape.CoarseIndices;
        _seaStreams[0] = landscape.GridStream;
        _seaStreams[1] = new VertexBufferBinding(_seaVertices);
        _device.SetVertexBuffers(_seaStreams);
        var size = landscape.Size;
        _waterMorph?.SetValue(new Vector2(1e6f, 1f));
        for (int i = 0; i < 9; ++i)
        {
            var corner = SeaCorner(landscape, i);
            if (i == 4 || !frame.Sees(corner - Vector3.Up, corner + new Vector3(size, 1f, size)))
                continue;
            _waterNodeFrame?.SetValue(new Vector3(corner.X - frame.Eye.X, corner.Z - frame.Eye.Z, size));
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, Landscape.CoarseTriangles);
        }
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    public void Dispose()
    {
        _patterns?.Dispose();
        _seaVertices.Dispose();
        WaterMap.Dispose();
    }
}
