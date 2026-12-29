using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>Curves from 0 to 1.</summary>
public static class Ease
{
    public static float Linear(float t) => t;
    public static float OutQuad(float t) => 1f - (1f - t) * (1f - t);
    public static float OutCubic(float t) => 1f - MathF.Pow(1f - t, 3f);
    public static float InCubic(float t) => t * t * t;
    /// <summary>Goes a little past the end and settles back.</summary>
    public static float OutBack(float t) => 1f + 2.7f * MathF.Pow(t - 1f, 3f) + 1.7f * MathF.Pow(t - 1f, 2f);
}

/// <summary>
/// One movement of an element's opacity, place and scale, from where it starts to where it ends. It
/// changes the drawing only, so animating never lays anything out again (UMG's render transforms, UI
/// Toolkit's transitions on translate and scale).
/// </summary>
public sealed record Motion
{
    public float Duration { get; init; } = 0.25f;
    public Func<float, float> Curve { get; init; } = Ease.OutCubic;
    public (float From, float To)? Opacity { get; init; }
    public (Vector2 From, Vector2 To)? Translate { get; init; }
    public (float From, float To)? Scale { get; init; }

    public static readonly Motion FadeIn = new() { Duration = 0.18f, Opacity = (0f, 1f) };
    public static readonly Motion FadeOut = new() { Duration = 0.14f, Opacity = (1f, 0f) };
    public static readonly Motion RiseIn = new() { Duration = 0.32f, Opacity = (0f, 1f), Translate = (new(0f, 26f), Vector2.Zero) };
    public static readonly Motion SlideIn = new() { Duration = 0.36f, Opacity = (0f, 1f), Translate = (new(-60f, 0f), Vector2.Zero) };
    public static readonly Motion Pop = new() { Duration = 0.3f, Curve = Ease.OutBack, Opacity = (0f, 1f), Scale = (0.8f, 1f) };
    public static readonly Motion Punch = new() { Duration = 0.24f, Curve = Ease.OutCubic, Scale = (1.18f, 1f) };

    /// <summary>Sets the element to this moment of the motion, 0 to 1.</summary>
    internal void Apply(Element element, float part, bool reduced)
    {
        var t = Curve(part);
        if (Opacity is { } opacity)
            element.Opacity = Math.Clamp(MathHelper.Lerp(opacity.From, opacity.To, t), 0f, 1f);
        // With reduced motion, things fade but stay where they are going.
        if (Translate is { } translate)
            element.Translate = reduced ? translate.To : Vector2.LerpPrecise(translate.From, translate.To, t);
        if (Scale is { } scale)
            element.Scale = reduced ? scale.To : MathHelper.LerpPrecise(scale.From, scale.To, t);
    }
}

public static class MotionExtensions
{
    /// <summary>
    /// Plays a motion on an element in the UI, after a delay in seconds; until then the element is as the
    /// motion starts. A new motion replaces the element's last one.
    /// </summary>
    public static void Play(this Element element, Motion motion, float delay = 0f, Action? then = null) =>
        element.Ui?.Play(element, motion, delay, then);

    /// <summary>Plays a motion on each child in turn, a moment apart.</summary>
    public static void PlayChildren(this Element element, Motion motion, float stagger = 0.04f, float delay = 0f)
    {
        for (int i = 0; i < element.Children.Count; ++i)
            element.Children[i].Play(motion, delay + i * stagger);
    }
}
