using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study5.Game.Rendering;

public enum LitPass : byte { Solid, Faded, Shadow }

/// <summary>Lit.fx: its parameters looked up once.</summary>
public sealed class LitEffect
{
    private readonly Effect _effect;
    private readonly EffectParameter _world, _viewProjection, _bones, _eye, _lightPosition, _lightColor, _tint, _rim, _flash, _fade, _viewport, _albedo, _glow;
    private readonly EffectTechnique[] _static, _skinned;

    public LitEffect(ContentManager content, Vector3 sun, Color fog)
    {
        _effect = content.Load<Effect>("Effects/Lit");
        var p = _effect.Parameters;
        _world = p["World"];
        _viewProjection = p["ViewProjection"];
        _bones = p["Bones"];
        _eye = p["EyePosition"];
        _lightPosition = p["LightPosition"];
        _lightColor = p["LightColor"];
        _tint = p["Tint"];
        _rim = p["RimColor"];
        _flash = p["Flash"];
        _fade = p["Fade"];
        _viewport = p["ViewportSize"];
        _albedo = p["Albedo"];
        _glow = p["Glow"];
        p["SunDirection"].SetValue(sun);
        p["SunColor"].SetValue(new Vector3(0.62f, 0.66f, 0.86f));
        p["SkyColor"].SetValue(new Vector3(0.40f, 0.44f, 0.60f));
        p["GroundColor"].SetValue(new Vector3(0.20f, 0.17f, 0.18f));
        p["FogColor"].SetValue(fog.ToVector3());
        p["FogRange"].SetValue(new Vector2(16f, 1f / 34f));
        var t = _effect.Techniques;
        _static = [t["Static"], t["StaticFaded"], t["StaticShadow"]];
        _skinned = [t["Skinned"], t["SkinnedFaded"], t["SkinnedShadow"]];
    }

    public void BeginFrame(Matrix viewProjection, Vector3 eye, LightList lights, Viewport viewport)
    {
        _viewProjection.SetValue(viewProjection);
        _eye.SetValue(eye);
        _lightPosition.SetValue(lights.Position);
        _lightColor.SetValue(lights.Color);
        _viewport.SetValue(new Vector2(viewport.Width, viewport.Height));
        Look(Vector3.One, Vector3.Zero, Vector4.Zero, 1f);
    }

    public void Look(Vector3 tint, Vector3 rim, Vector4 flash, float fade)
    {
        _tint.SetValue(tint);
        _rim.SetValue(rim);
        _flash.SetValue(flash);
        _fade.SetValue(fade);
    }

    /// <summary>What a textured body is painted with, and what shines where the paint leaves off.</summary>
    public void Paint(Texture2D albedo, Vector3 glow)
    {
        _albedo.SetValue(albedo);
        _glow.SetValue(glow);
    }

    public void ApplyStatic(in Matrix world, LitPass pass)
    {
        _world.SetValue(world);
        Apply(_static[(int)pass]);
    }

    public void ApplySkinned(in Matrix world, Matrix[] bones, LitPass pass)
    {
        _world.SetValue(world);
        _bones.SetValue(bones);
        Apply(_skinned[(int)pass]);
    }

    private void Apply(EffectTechnique technique)
    {
        _effect.CurrentTechnique = technique;
        technique.Passes[0].Apply();
    }
}
