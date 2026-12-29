using Microsoft.Xna.Framework;

namespace Study6.Game.Rendering;

/// <summary>How surface patterns are drawn (<see cref="SurfacePatterns"/>).</summary>
public enum PatternKind { Natural, Brushed, None }

/// <summary>How plants are modelled (<see cref="Foliage.PlantMeshes"/>).</summary>
public enum PlantForm { Leafy, Rounded, Faceted }

/// <summary>
/// A way of drawing any world, as data: the same ground, shaders and plants give a natural, a painted, a
/// low-poly or an inked look. A new style is a new instance of this.
/// </summary>
public sealed record VisualStyle
{
    public string Name = "Style";

    // Ground.
    /// <summary>Metres between vertices of the finest mesh; coarse meshes make visible facets.</summary>
    public float MeshSpacing = 1f;
    /// <summary>Draw whole triangles flat, untextured.</summary>
    public bool Faceted;
    public PatternKind Patterns = PatternKind.Natural;
    /// <summary>Contrast of the patterns' tones, how strongly their relief catches light, how sharply surfaces interlock.</summary>
    public float ToneContrast = 1.1f, Relief = 0.7f, Interlock = 2.2f;
    /// <summary>Large soft patches of lighter and darker ground.</summary>
    public float Variation = 0.7f;
    /// <summary>Contour lines: strength, and metres between them.</summary>
    public float Contours, ContourSpacing = 10f;
    public float Shine = 1f;

    // Light.
    /// <summary>Steps of light and shade; 0 is smooth. Softness is the width of each step's edge.</summary>
    public float LightSteps, StepSoftness = 0.1f;
    /// <summary>How far light wraps past the terminator, and the brightness of edges against the light.</summary>
    public float Wrap, Rim;
    public float Exposure = 0.72f, Saturation = 1f;
    /// <summary>0 keeps colours as authored, 1 rolls highlights off as film does.</summary>
    public float Filmic = 1f;
    /// <summary>Colours shade toward this instead of toward grey.</summary>
    public Color ShadowTint = Color.White;
    /// <summary>How much of it, and how bright shade is.</summary>
    public float ShadowTintAmount, ShadowLift = 1f;
    /// <summary>Haze, against the world's own.</summary>
    public float Haze = 1f;

    // Plants.
    public PlantForm Plants = PlantForm.Leafy;
    public float GrassHeight = 1f, GrassWidth = 1f, GrassDensity = 1f;

    // Water.
    /// <summary>Metres of water one can see through; wave height; foam; steps of colour (0 smooth).</summary>
    public float WaterClarity = 5f, Waves = 1f, Foam = 0.8f, WaterSteps;

    /// <summary>Pulls every colour of the world toward one, for a limited palette.</summary>
    public Color Paper = Color.White;
    public float PaperAmount;

    /// <summary>A world's colour in this style.</summary>
    public Color Recolor(Color color)
    {
        if (PaperAmount <= 0f)
            return color;
        var v = color.ToVector3();
        var light = Vector3.Dot(v, new Vector3(0.3f, 0.59f, 0.11f));
        var inked = Paper.ToVector3() * (0.35f + 0.75f * light);
        return new Color(Vector3.Lerp(v, inked, PaperAmount));
    }

    public static readonly VisualStyle Natural = new() { Name = "Natural" };

    /// <summary>Broad brushwork and two soft steps of light, after The Legend of Zelda: Breath of the Wild and Studio Ghibli's backgrounds.</summary>
    public static readonly VisualStyle Painted = new()
    {
        Name = "Painted",
        Patterns = PatternKind.Brushed,
        ToneContrast = 0.75f,
        Relief = 0.12f,
        Interlock = 5f,
        Variation = 0.9f,
        Shine = 0f,
        LightSteps = 2f,
        StepSoftness = 0.16f,
        Wrap = 0.25f,
        Rim = 0.35f,
        Exposure = 0.62f,
        Saturation = 1.06f,
        Filmic = 0.45f,
        ShadowTint = new Color(120, 150, 235),
        ShadowTintAmount = 0.6f,
        Haze = 0.9f,
        Plants = PlantForm.Rounded,
        GrassHeight = 1.1f,
        GrassWidth = 1.5f,
        GrassDensity = 0.8f,
        WaterClarity = 4.5f,
        Waves = 0.55f,
        Foam = 1f,
        WaterSteps = 4f,
    };

    /// <summary>Flat triangles in clean colour, after Study 1's characters.</summary>
    public static readonly VisualStyle LowPoly = new()
    {
        Name = "Low poly",
        MeshSpacing = 5f,
        Faceted = true,
        Patterns = PatternKind.None,
        Variation = 0.5f,
        Shine = 0f,
        Wrap = 0.12f,
        Exposure = 0.66f,
        Saturation = 1.08f,
        Filmic = 0.6f,
        ShadowTint = new Color(130, 140, 210),
        ShadowTintAmount = 0.35f,
        Haze = 0.85f,
        Plants = PlantForm.Faceted,
        GrassDensity = 0.35f,
        GrassWidth = 2.6f,
        GrassHeight = 0.9f,
        WaterClarity = 5f,
        Waves = 0.8f,
        Foam = 0.9f,
        WaterSteps = 3f,
    };

    /// <summary>A hand-coloured map: paper tones, hard light and contour lines.</summary>
    public static readonly VisualStyle Inked = new()
    {
        Name = "Inked",
        Patterns = PatternKind.Brushed,
        ToneContrast = 0.3f,
        Relief = 0f,
        Interlock = 8f,
        Variation = 0.35f,
        Contours = 1f,
        ContourSpacing = 5f,
        Shine = 0f,
        LightSteps = 1f,
        StepSoftness = 0.03f,
        Wrap = 0.1f,
        Exposure = 1.05f,
        Saturation = 1.05f,
        Filmic = 0f,
        ShadowTint = new Color(150, 130, 165),
        ShadowTintAmount = 0.75f,
        ShadowLift = 2.6f,
        Haze = 0.55f,
        Paper = new Color(250, 232, 196),
        PaperAmount = 0.5f,
        Plants = PlantForm.Rounded,
        GrassDensity = 0.35f,
        GrassWidth = 1.3f,
        WaterClarity = 3f,
        Waves = 0.25f,
        Foam = 1f,
        WaterSteps = 2f,
    };

    public static readonly VisualStyle[] All = [Natural, Painted, LowPoly, Inked];
}
