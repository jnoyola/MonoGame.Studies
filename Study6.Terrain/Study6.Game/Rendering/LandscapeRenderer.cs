using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>Draws the landscape's nodes.</summary>
public sealed class LandscapeRenderer
{
    private readonly GraphicsDevice _device;
    private readonly SceneEffect _ground;
    private readonly EffectTechnique _plain, _levels;
    private readonly EffectParameter? _nodeFrame, _morph, _skirt, _shape;
    private static readonly Comparison<TerrainNode> NearFirst = (a, b) => a.Distance.CompareTo(b.Distance);
    private readonly List<TerrainNode> _visible = [];

    public bool ShowLevels;
    public int DrawnNodes => _visible.Count;

    public LandscapeRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _ground = new SceneEffect(content.Load<Effect>("Effects/Terrain"));
        _plain = _ground.Technique("Plain");
        _levels = _ground.Technique("Levels");
        _nodeFrame = _ground["NodeFrame"];
        _morph = _ground["Morph"];
        _skirt = _ground["SkirtDepth"];
        _shape = _ground["ShapeMap"];
    }

    private void SetNode(TerrainNode node, SceneFrame frame)
    {
        _nodeFrame?.SetValue(new Vector3(node.X - frame.Eye.X, node.Z - frame.Eye.Z, node.Size));
        _morph?.SetValue(Landscape.MorphRange(node));
        _skirt?.SetValue(node.Size / NodeLayout.Quads * (node.Size <= NodeLayout.Quads * 1.01f ? 0.25f : 2f));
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
        var technique = ShowLevels ? _levels : _plain;
        _ground.Effect.CurrentTechnique = technique;
        _device.Indices = landscape.Indices;
        foreach (var node in _visible)
        {
            SetNode(node, frame);
            var slot = node.Slot!;
            _shape?.SetValue(slot.Shape);
            _device.SetVertexBuffers(slot.Streams);
            technique.Passes[0].Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, landscape.Triangles);
        }
    }
}
