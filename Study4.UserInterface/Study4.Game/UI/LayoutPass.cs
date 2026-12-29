using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>
/// Sizes and places a tree of elements, one axis at a time: widths from the leaves up, then from the root
/// down, and the same for heights once every width is known, so text wraps to its final width. Each step
/// visits an element once, however deep the tree.
/// </summary>
/// <remarks>
/// The model is flexbox's core, in the simpler form of Figma's auto layout and Nic Barker's Clay: fit,
/// fixed, grow or percent on each axis. Nothing shrinks below its content except what grows, which takes
/// only what is left.
/// </remarks>
public static class LayoutPass
{
    /// <summary>
    /// Lays out everything inside an element whose own box is already set. Returns how many elements that was.
    /// </summary>
    public static int Run(Element root)
    {
        var count = 0;
        for (int axis = 0; axis < 2; ++axis)
        {
            Measure(root, axis, ref count);
            Arrange(root, axis);
        }
        return count / 2;
    }

    private static float Along(Vector2 v, int axis) => axis == 0 ? v.X : v.Y;
    private static float Before(Edges e, int axis) => axis == 0 ? e.Left : e.Top;
    private static float Both(Edges e, int axis) => axis == 0 ? e.Horizontal : e.Vertical;
    private static Size SizeOf(Element e, int axis) => axis == 0 ? e.Width : e.Height;
    private static float Length(Element e, int axis) => axis == 0 ? e.Box.Width : e.Box.Height;

    private static float Limit(Element e, int axis, float length) =>
        MathF.Max(Along(e.MinSize, axis), MathF.Min(Along(e.MaxSize, axis), length));

    /// <summary>Whether children follow each other along this axis, rather than share it.</summary>
    private static bool IsAlong(Flow flow, int axis) => flow == Flow.Row ? axis == 0 : flow == Flow.Column && axis == 1;

    private static void Measure(Element element, int axis, ref int visited)
    {
        ++visited;
        var children = element.Children;
        var content = element.MeasureContent(axis);
        var sum = 0f;
        var longest = 0f;
        var count = 0;
        var rows = 0f;      // the height so far, of what is in rows
        var before = 0f;
        for (int i = 0; i < children.Count; ++i)
        {
            var child = children[i];
            if (!child.Visible)
                continue;
            Measure(child, axis, ref visited);
            var length = Along(child.Natural, axis);
            sum += length;
            if (element.Flow == Flow.Grid && axis == 1 && count % element.Columns == 0)
            {
                rows += longest + (count > 0 ? element.Gap : 0f);
                longest = 0f;
            }
            // The widths are placed already: whatever isn't further right begins a row.
            else if (element.Flow == Flow.Wrap && axis == 1 && count > 0 && child.Box.X <= before)
            {
                rows += longest;
                longest = 0f;
            }
            before = child.Box.X;
            longest = MathF.Max(longest, length);
            ++count;
        }
        if (count > 0)
        {
            var inside = element.Flow == Flow.Grid
                ? axis == 0 ? longest * element.Columns + element.Gap * (element.Columns - 1) : rows + longest
                : element.Flow == Flow.Wrap && axis == 1 ? rows + longest
                : IsAlong(element.Flow, axis) || element.Flow == Flow.Wrap ? sum + element.Gap * (count - 1) : longest;
            content = MathF.Max(content, inside);
        }
        var size = SizeOf(element, axis);
        var natural = Limit(element, axis, size.Kind == SizeKind.Fixed ? size.Value : content + Both(element.Padding, axis));
        element.Natural = axis == 0 ? new Vector2(natural, element.Natural.Y) : new Vector2(element.Natural.X, natural);
    }

    private static void Arrange(Element element, int axis)
    {
        var start = Before(element.Padding, axis);
        var inner = MathF.Max(0f, Length(element, axis) - Both(element.Padding, axis));
        if (element.Flow == Flow.Grid)
            ArrangeGrid(element, axis, start, inner);
        else if (element.Flow == Flow.Wrap)
            ArrangeWrap(element, axis, start, inner);
        else if (IsAlong(element.Flow, axis))
            ArrangeAlong(element, axis, start, inner);
        else
            ArrangeAcross(element, axis, start, inner);
        for (int i = 0; i < element.Children.Count; ++i)
        {
            if (element.Children[i].Visible)
                Arrange(element.Children[i], axis);
        }
    }

    private static void ArrangeAlong(Element element, int axis, float start, float inner)
    {
        var children = element.Children;
        var used = 0f;
        var weights = 0f;
        var count = 0;
        for (int i = 0; i < children.Count; ++i)
        {
            var child = children[i];
            if (!child.Visible)
                continue;
            ++count;
            var size = SizeOf(child, axis);
            if (size.Kind == SizeKind.Grow)
                weights += size.Value;
            else
                used += Own(child, axis, size, inner);
        }
        if (count == 0)
            return;
        var left = MathF.Max(0f, inner - used - element.Gap * (count - 1));
        var position = start;
        var gap = element.Gap;
        if (weights == 0f)
        {
            position += element.Justify switch { Justify.Center => left * 0.5f, Justify.End => left, _ => 0f };
            if (element.Justify == Justify.SpaceBetween && count > 1)
                gap += left / (count - 1);
        }
        for (int i = 0; i < children.Count; ++i)
        {
            var child = children[i];
            if (!child.Visible)
                continue;
            var size = SizeOf(child, axis);
            var length = size.Kind == SizeKind.Grow
                ? Limit(child, axis, left * size.Value / weights)
                : Own(child, axis, size, inner);
            child.SetBox(axis, position, length);
            position += length + gap;
        }
    }

    private static float Own(Element child, int axis, Size size, float inner) =>
        size.Kind == SizeKind.Percent ? Limit(child, axis, inner * size.Value) : Along(child.Natural, axis);

    private static void ArrangeAcross(Element element, int axis, float start, float inner)
    {
        var stack = element.Flow == Flow.Stack;
        for (int i = 0; i < element.Children.Count; ++i)
        {
            var child = element.Children[i];
            if (!child.Visible)
                continue;
            var size = SizeOf(child, axis);
            var length = size.Kind switch
            {
                SizeKind.Grow => Limit(child, axis, inner),
                SizeKind.Percent => Limit(child, axis, inner * size.Value),
                SizeKind.Fit when !stack && element.Align == Align.Stretch => Limit(child, axis, inner),
                SizeKind.Fit when !stack => MathF.Min(Along(child.Natural, axis), inner),
                _ => Along(child.Natural, axis),
            };
            var part = stack ? Along(child.Anchor, axis) : element.Align switch { Align.Center => 0.5f, Align.End => 1f, _ => 0f };
            var offset = stack ? Along(child.Offset, axis) : 0f;
            child.SetBox(axis, start + (inner - length) * part + offset, length);
        }
    }

    private static void ArrangeWrap(Element element, int axis, float start, float inner)
    {
        var children = element.Children;
        var (along, y, tallest, before) = (0f, start, 0f, float.MinValue);
        for (int i = 0; i < children.Count; ++i)
        {
            var child = children[i];
            if (!child.Visible)
                continue;
            if (axis == 0)
            {
                var width = MathF.Min(child.Natural.X, inner);
                if (along > 0f && along + width > inner + 0.01f)
                    along = 0f;
                child.SetBox(axis, start + along, width);
                along += width + element.Gap;
                continue;
            }
            if (child.Box.X <= before)
            {
                y += tallest;
                tallest = 0f;
            }
            before = child.Box.X;
            tallest = MathF.Max(tallest, child.Natural.Y);
            child.SetBox(axis, y, child.Natural.Y);
        }
    }

    private static void ArrangeGrid(Element element, int axis, float start, float inner)
    {
        var children = element.Children;
        var columns = element.Columns;
        if (axis == 0)
        {
            var cell = (inner - element.Gap * (columns - 1)) / columns;
            var index = 0;
            for (int i = 0; i < children.Count; ++i)
            {
                if (!children[i].Visible)
                    continue;
                children[i].SetBox(axis, start + index % columns * (cell + element.Gap), cell);
                ++index;
            }
            return;
        }

        // Each row as tall as its tallest cell.
        var y = start;
        for (int i = 0; i < children.Count;)
        {
            var tallest = 0f;
            var filled = 0;
            var end = i;
            for (; end < children.Count && filled < columns; ++end)
            {
                if (!children[end].Visible)
                    continue;
                tallest = MathF.Max(tallest, children[end].Natural.Y);
                ++filled;
            }
            for (; i < end; ++i)
            {
                if (children[i].Visible)
                    children[i].SetBox(axis, y, tallest);
            }
            y += tallest + element.Gap;
        }
    }
}
