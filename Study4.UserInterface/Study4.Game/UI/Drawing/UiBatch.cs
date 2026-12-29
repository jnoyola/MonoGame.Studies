using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study4.ContentFramework.Models;

namespace Study4.Game.UI;

/// <summary>One quad of the UI, as the shader reads it (UserInterface.fx explains the fields). Sizes in pixels.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct UiInstance
{
    public Vector4 Rect;
    public Vector4 Shape;
    public Vector4 Params;
    public Vector4 Clip;
    public Color Fill, FillEnd, Edge;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(48, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 3),
        new VertexElement(64, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(68, VertexElementFormat.Color, VertexElementUsage.Color, 1),
        new VertexElement(72, VertexElementFormat.Color, VertexElementUsage.Color, 2));
}

/// <summary>Where drawing goes: UI units to pixels, how opaque, and the pixels it is kept inside.</summary>
public struct DrawState
{
    public float Scale;
    public Vector2 Offset;
    public float Opacity;
    /// <summary>Left, top, right, bottom, in pixels.</summary>
    public Vector4 Clip;
    /// <summary>The colour of text and icons that don't set their own.</summary>
    public Color Ink;
    /// <summary>Moving or scaling: edges aren't rounded to whole pixels, so motion stays smooth.</summary>
    public bool Animating;
}

/// <summary>
/// Collects boxes, shadows, text, icons and images and draws them in order, in one instanced draw call
/// (one more for each change of image texture). Like SpriteBatch, but the shapes are computed in the
/// shader, so they are sharp at any size and need no artwork.
/// </summary>
public sealed class UiBatch : IDisposable
{
    private const int KindBox = 0, KindShadow = 1, KindGlyph = 2, KindImage = 3, KindGlass = 4;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly EffectParameter _inverseViewport;
    private readonly VertexBuffer _corners;
    private readonly IndexBuffer _indices;
    private readonly VertexBufferBinding[] _bindings = new VertexBufferBinding[2];
    private DynamicVertexBuffer _buffer;
    private readonly List<Texture2D> _images = [];
    private readonly Texture2D _blank;

    public UiAtlas Atlas { get; }

    /// <summary>The frame's instances so far, in drawing order.</summary>
    public UiInstance[] Instances = new UiInstance[1024];
    public int Count;

    public DrawState State;

    /// <summary>The blurred scene that glass shows, if there is one this frame.</summary>
    public Texture2D? Backdrop;

    /// <summary>Draw calls made by the last <see cref="Flush"/>.</summary>
    public int DrawCalls { get; private set; }

    public UiBatch(GraphicsDevice device, ContentManager content, UiAtlas atlas)
    {
        _device = device;
        Atlas = atlas;
        _effect = content.Load<Effect>("Effects/UserInterface");
        _inverseViewport = _effect.Parameters["InverseViewport"];
        _corners = new VertexBuffer(device, new VertexDeclaration(new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0)), 4, BufferUsage.WriteOnly);
        _corners.SetData(new[] { Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY });
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, 6, BufferUsage.WriteOnly);
        _indices.SetData(new short[] { 0, 1, 2, 0, 2, 3 });
        _buffer = new DynamicVertexBuffer(device, UiInstance.Declaration, Instances.Length, BufferUsage.WriteOnly);
        _blank = new Texture2D(device, 1, 1);
        _blank.SetData(new[] { Color.White });
    }

    /// <summary>Starts a frame, drawing in pixels until <see cref="State"/> says otherwise.</summary>
    public void Begin()
    {
        Count = 0;
        var viewport = _device.Viewport;
        State = new DrawState { Scale = 1f, Opacity = 1f, Ink = Color.White, Clip = new Vector4(0f, 0f, viewport.Width, viewport.Height) };
    }

    /// <summary>A box with everything its paint has: shadow, glass or fill, border.</summary>
    /// <param name="sweep">The part of a full turn shown, for cooldowns and rings.</param>
    public void Box(RectF rect, in BoxPaint paint, float sweep = 1f)
    {
        if (paint.Shadow.Color.A > 0)
            Shadow(rect, in paint);
        if (!paint.Glass && !paint.Fill.IsVisible && (paint.BorderWidth <= 0f || paint.Border.A == 0))
            return;
        if (!Place(rect, 1f, snap: true, out var pixels))
            return;
        ref var instance = ref Add();
        instance.Rect = pixels;
        instance.Shape = Radii(paint.Radius);
        var glass = paint.Glass && Backdrop != null;
        instance.Params = new Vector4(glass ? KindGlass : KindBox, BorderPixels(paint.BorderWidth), State.Opacity, sweep);
        instance.Clip = State.Clip;
        // Glass keeps its tint's strength in the colour and fades as a whole; without a backdrop it is a plain box.
        instance.Fill = glass ? paint.Fill.Top : Fade(paint.Fill.Top);
        instance.FillEnd = glass ? paint.Fill.Bottom : Fade(paint.Fill.Bottom);
        instance.Edge = glass ? paint.Border : Fade(paint.Border);
    }

    private void Shadow(RectF rect, in BoxPaint paint)
    {
        var shadow = paint.Shadow;
        if (!Place(rect.Grow(shadow.Spread).Move(0f, shadow.OffsetY), shadow.Blur * State.Scale, snap: false, out var pixels))
            return;
        ref var instance = ref Add();
        instance.Rect = pixels;
        instance.Shape = Radii(paint.Radius);
        instance.Params = new Vector4(KindShadow, 0f, shadow.Blur * State.Scale, 1f);
        instance.Clip = State.Clip;
        instance.Fill = instance.FillEnd = Fade(shadow.Color);
        instance.Edge = default;
    }

    /// <summary>An icon filling a square.</summary>
    public void Icon(in AtlasGlyph icon, RectF rect, Fill fill, float outlineWidth = 0f, Color outline = default)
    {
        var range = rect.Width / Atlas.IconSize * Atlas.Spread * 2f;
        Glyph(in icon, rect.Position, rect.Width, range, fill, outline, outlineWidth);
    }

    /// <summary>
    /// A line of text from a point on its baseline. The baseline sits on a whole pixel, which keeps small
    /// text even; letters keep their exact spacing along it.
    /// </summary>
    public void Text(FontFace face, ReadOnlySpan<char> text, Vector2 baseline, in TextStyle style, Fill fill)
    {
        if (!State.Animating)
            baseline = (Round(baseline * State.Scale + State.Offset) - State.Offset) / State.Scale;
        // A shadow is the same letters under these, with a softer edge: a field that spans fewer pixels.
        if (style.Shadow.A > 0)
            Line(face, text, baseline + new Vector2(0f, style.Size * 0.05f), in style, style.Shadow, style.Shadow, style.Size * 0.05f, 0.35f);
        Line(face, text, baseline, in style, fill, style.Outline, style.OutlineWidth, 1f);
    }

    private void Line(FontFace face, ReadOnlySpan<char> text, Vector2 pen, in TextStyle style, Fill fill, Color outline, float outlineWidth, float sharpness)
    {
        var range = style.Size / Atlas.EmSize * Atlas.Spread * 2f * sharpness;
        // Beyond this the field is flat, and the outline would fill the glyph's quad.
        outlineWidth = MathF.Min(outlineWidth * sharpness, range * 0.45f);
        var previous = -1;
        for (int i = 0; i < text.Length; ++i)
        {
            var index = face.GlyphOf(text[i]);
            ref readonly var glyph = ref face.Glyphs[index];
            pen.X += TextLayout.Before(face, previous, index, in style) * style.Size;
            var advance = TextLayout.Advance(face, text[i], index, in style);
            // A narrow digit sits in the middle of its tabular width.
            if (glyph.HasShape)
                Glyph(in glyph, pen + new Vector2((advance - glyph.Advance) * 0.5f * style.Size, 0f), style.Size, range, fill, outline, outlineWidth);
            pen.X += advance * style.Size;
            previous = index;
        }
    }

    private void Glyph(in AtlasGlyph glyph, Vector2 origin, float size, float range, Fill fill, Color outline, float outlineWidth)
    {
        var plane = glyph.Plane * size;
        if (!Place(new RectF(origin.X + plane.X, origin.Y + plane.Y, plane.Z - plane.X, plane.W - plane.Y), 0f, snap: false, out var pixels))
            return;
        ref var instance = ref Add();
        instance.Rect = pixels;
        instance.Shape = glyph.Uv;
        instance.Params = new Vector4(KindGlyph, outlineWidth * State.Scale, range * State.Scale, glyph.Channel);
        instance.Clip = State.Clip;
        instance.Fill = Fade(fill.Top);
        instance.FillEnd = Fade(fill.Bottom);
        instance.Edge = Fade(outline);
    }

    /// <summary>A texture, with rounded corners. Its colours are not premultiplied by alpha.</summary>
    public void Image(Texture2D texture, RectF rect, float radius = 0f, Color? tint = null)
    {
        if (!Place(rect, 1f, snap: true, out var pixels))
            return;
        var id = _images.IndexOf(texture);
        if (id < 0)
        {
            id = _images.Count;
            _images.Add(texture);
        }
        ref var instance = ref Add();
        instance.Rect = pixels;
        instance.Shape = new Vector4(0f, 0f, 1f, 1f);
        instance.Params = new Vector4(KindImage, 0f, radius * State.Scale, id);
        instance.Clip = State.Clip;
        instance.Fill = instance.FillEnd = Fade(tint ?? Color.White);
        instance.Edge = default;
    }

    private ref UiInstance Add()
    {
        if (Count == Instances.Length)
            Array.Resize(ref Instances, Count * 2);
        return ref Instances[Count++];
    }

    /// <summary>A rectangle in pixels; false if none of it, with a margin, is inside the clip.</summary>
    private bool Place(RectF rect, float margin, bool snap, out Vector4 pixels)
    {
        var x0 = rect.X * State.Scale + State.Offset.X;
        var y0 = rect.Y * State.Scale + State.Offset.Y;
        var x1 = x0 + rect.Width * State.Scale;
        var y1 = y0 + rect.Height * State.Scale;
        if (snap && !State.Animating)
        {
            // Each edge on its own, so boxes that touch in the layout touch on screen.
            x0 = MathF.Round(x0);
            y0 = MathF.Round(y0);
            x1 = MathF.Max(x0 + 1f, MathF.Round(x1));
            y1 = MathF.Max(y0 + 1f, MathF.Round(y1));
        }
        pixels = new Vector4(x0, y0, x1 - x0, y1 - y0);
        return x1 + margin > State.Clip.X && y1 + margin > State.Clip.Y && x0 - margin < State.Clip.Z && y0 - margin < State.Clip.W
            && State.Opacity > 0f && x1 > x0 && y1 > y0;
    }

    private Vector4 Radii(Corners r) => new Vector4(r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft) * State.Scale;

    /// <summary>A border never thinner than a pixel, and whole pixels wide unless it is moving.</summary>
    private float BorderPixels(float width) => width <= 0f ? 0f
        : State.Animating ? width * State.Scale : MathF.Max(1f, MathF.Round(width * State.Scale));

    private Color Fade(Color color) => State.Opacity >= 1f ? color : color.Alpha(State.Opacity);

    private static Vector2 Round(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));

    /// <summary>Uploads the frame's instances and draws them.</summary>
    public void Flush()
    {
        DrawCalls = 0;
        if (Count == 0)
            return;
        if (_buffer.VertexCount < Count)
        {
            _buffer.Dispose();
            _buffer = new DynamicVertexBuffer(_device, UiInstance.Declaration, Instances.Length, BufferUsage.WriteOnly);
        }
        _buffer.SetData(Instances, 0, Count, SetDataOptions.Discard);

        _device.BlendState = BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.Indices = _indices;
        for (int i = 0; i < 3; ++i)
            _device.SamplerStates[i] = SamplerState.LinearClamp;
        var viewport = _device.Viewport;
        _inverseViewport.SetValue(new Vector2(1f / viewport.Width, 1f / viewport.Height));

        if (_images.Count == 0)
        {
            Draw(0, Count, _blank);
            return;
        }
        // Images: a new draw wherever the texture changes from the last image's.
        var start = 0;
        var current = -1;
        for (int i = 0; i < Count; ++i)
        {
            ref readonly var instance = ref Instances[i];
            if (instance.Params.X != KindImage || (int)instance.Params.W == current)
                continue;
            if (current >= 0)
            {
                Draw(start, i - start, _images[current]);
                start = i;
            }
            current = (int)instance.Params.W;
        }
        Draw(start, Count - start, current >= 0 ? _images[current] : _blank);
    }

    private void Draw(int start, int count, Texture2D image)
    {
        _bindings[0] = new VertexBufferBinding(_corners);
        _bindings[1] = new VertexBufferBinding(_buffer, start, 1);
        _device.SetVertexBuffers(_bindings);
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.Textures[0] = Atlas.Texture;
            _device.Textures[1] = Backdrop ?? _blank;
            _device.Textures[2] = image;
            _device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, 2, count);
        }
        ++DrawCalls;
    }

    public void Dispose()
    {
        _corners.Dispose();
        _indices.Dispose();
        _buffer.Dispose();
        _blank.Dispose();
    }
}
