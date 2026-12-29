using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Rendering;

/// <summary>
/// Everything about a frame that every surface shares: camera, light, shadows, air and style. Positions
/// are relative to the camera, so matrices hold no large numbers.
/// </summary>
public sealed class SceneFrame
{
    public Vector3 Eye, Forward;
    /// <summary>View without the eye's translation, times projection.</summary>
    public Matrix ViewProjection;
    public Matrix Projection;
    public readonly BoundingFrustum Frustum = new(Matrix.Identity);
    public float Time;
    public Vector2 Viewport;
    /// <summary>Distance of the near plane.</summary>
    public float Near;
    public Atmosphere Air;
    public VisualStyle Style = VisualStyle.Natural;
    public float Visibility = 5000f, Clouds = 0.4f;

    /// <summary>Camera-relative space to the light's: right, up and depth.</summary>
    public readonly Vector4[] ShadowAxes = new Vector4[3];
    public readonly Vector4[] Cascades = new Vector4[4];
    public Vector2 ShadowTexel;
    public Vector3 HorizonFrame;
    public Texture2D? ShadowMap, HorizonMap, NoiseMap;

    public void SetCamera(Vector3 eye, Matrix view, Matrix projection, Viewport viewport)
    {
        Eye = eye;
        view.Translation = Vector3.Zero;
        ViewProjection = view * projection;
        Projection = projection;
        Near = projection.M43 / projection.M33;
        Forward = new Vector3(-view.M13, -view.M23, -view.M33);
        Frustum.Matrix = ViewProjection;
        Viewport = new Vector2(viewport.Width, viewport.Height);
    }

    /// <summary>Whether a box in the world is in view.</summary>
    public bool Sees(Vector3 min, Vector3 max)
    {
        var box = new BoundingBox(min - Eye, max - Eye);
        Frustum.Contains(ref box, out var result);
        return result != ContainmentType.Disjoint;
    }
}

/// <summary>An effect that includes Common.fxh, with its shared parameters looked up once.</summary>
public sealed class SceneEffect
{
    public readonly Effect Effect;
    private readonly EffectParameter? _viewProjection, _eye, _time, _sunDirection, _sunColor, _skyAmbient, _groundAmbient, _skyTop, _skyHorizon,
        _fog, _clouds, _bands, _grade, _shadowTint, _shadowAxes, _cascades, _shadowTexel, _horizonFrame, _shadowMap, _horizonMap, _noiseMap;

    public SceneEffect(Effect effect)
    {
        Effect = effect;
        var p = effect.Parameters;
        _viewProjection = p["ViewProjection"];
        _eye = p["Eye"];
        _time = p["Time"];
        _sunDirection = p["SunDirection"];
        _sunColor = p["SunColor"];
        _skyAmbient = p["SkyAmbient"];
        _groundAmbient = p["GroundAmbient"];
        _skyTop = p["SkyTopColor"];
        _skyHorizon = p["SkyHorizonColor"];
        _fog = p["Fog"];
        _clouds = p["Clouds"];
        _bands = p["Bands"];
        _grade = p["Grade"];
        _shadowTint = p["ShadowTint"];
        _shadowAxes = p["ShadowAxes"];
        _cascades = p["Cascades"];
        _shadowTexel = p["ShadowTexel"];
        _horizonFrame = p["HorizonFrame"];
        _shadowMap = p["ShadowMap"];
        _horizonMap = p["HorizonMap"];
        _noiseMap = p["NoiseMap"];
    }

    /// <summary>A parameter of its own; null if the shader compiler found it unused.</summary>
    public EffectParameter? this[string name] => Effect.Parameters[name];

    public EffectTechnique Technique(string name) => Effect.Techniques[name] ?? throw new ArgumentException($"No technique {name}.");

    public void Begin(SceneFrame f)
    {
        var style = f.Style;
        _viewProjection?.SetValue(f.ViewProjection);
        _eye?.SetValue(f.Eye);
        _time?.SetValue(f.Time);
        _sunDirection?.SetValue(f.Air.SunDirection);
        _sunColor?.SetValue(f.Air.SunColor);
        _skyAmbient?.SetValue(f.Air.SkyAmbient);
        _groundAmbient?.SetValue(f.Air.GroundAmbient);
        _skyTop?.SetValue(f.Air.SkyTop);
        _skyHorizon?.SetValue(f.Air.SkyHorizon);
        _fog?.SetValue(new Vector2(style.Haze / f.Visibility, 1f / 380f));
        _clouds?.SetValue(f.Clouds);
        _bands?.SetValue(new Vector4(style.LightSteps, style.StepSoftness, style.Wrap, style.Rim));
        _grade?.SetValue(new Vector4(style.Exposure, style.Saturation, style.Filmic, style.ShadowTintAmount));
        _shadowTint?.SetValue(Atmosphere.Linear(style.ShadowTint) * style.ShadowLift);
        _shadowAxes?.SetValue(f.ShadowAxes);
        _cascades?.SetValue(f.Cascades);
        _shadowTexel?.SetValue(f.ShadowTexel);
        _horizonFrame?.SetValue(f.HorizonFrame);
        _shadowMap?.SetValue(f.ShadowMap);
        _horizonMap?.SetValue(f.HorizonMap);
        _noiseMap?.SetValue(f.NoiseMap);
    }

    /// <summary>For a shadow pass: the cascade's matrix, and the wind that moves plants in it.</summary>
    public void BeginShadow(SceneFrame f, Matrix cascade)
    {
        _viewProjection?.SetValue(cascade);
        _eye?.SetValue(f.Eye);
        _time?.SetValue(f.Time);
    }
}
