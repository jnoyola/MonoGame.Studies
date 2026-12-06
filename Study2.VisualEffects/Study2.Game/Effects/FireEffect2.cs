using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Effects;

public sealed class FireEffect2
{
    private readonly Effect _effect;
    private readonly EffectParameter _maskTextureParameter;
    private readonly EffectParameter _worldParameter;
    private readonly EffectParameter _viewProjectionParameter;
    private readonly EffectParameter _timeParameter;
    private readonly EffectParameter _stepsParameter;
    private readonly EffectParameter _colorBaseParameter;
    private readonly EffectParameter _colorScaleParameter;
    private readonly EffectParameter _noiseScaleXParameter;
    private readonly EffectParameter _noiseScaleYParameter;
    private readonly EffectParameter _noiseScaleTParameter;
    private readonly EffectParameter _noiseScale1Parameter;
    private readonly EffectParameter _noiseScale2Parameter;
    private readonly EffectParameter _warpStrengthParameter;
    private readonly EffectParameter _warpScaleParameter;
    private readonly EffectParameter _warpSpeedParameter;
    private readonly EffectParameter _heatTurbulenceParameter;
    private readonly EffectParameter _heatMixParameter;
    private readonly EffectParameter _warpRadialParameter;
    private readonly EffectParameter _warpSwirlParameter;

    private bool _hasValues;
    private Texture2D? _maskTexture;
    private Matrix _world;
    private Matrix _viewProjection;
    private float _time;
    private float _steps;
    private Vector3 _colorBase;
    private Vector3 _colorScale;
    private float _noiseScaleX;
    private float _noiseScaleY;
    private float _noiseScaleT;
    private float _noiseScale1;
    private float _noiseScale2;
    private Vector2 _warpStrength;
    private float _warpScale;
    private float _warpSpeed;
    private float _heatTurbulence;
    private float _heatMix;
    private float _warpRadial;
    private float _warpSwirl;

    public FireEffect2(ContentManager content)
    {
        _effect = content.Load<Effect>("Effects/FireBillboardEffect2");
        _effect.CurrentTechnique = _effect.Techniques["FireBillboardHeat"];

        _maskTextureParameter = _effect.Parameters["MaskTexture"];
        _worldParameter = _effect.Parameters["World"];
        _viewProjectionParameter = _effect.Parameters["ViewProjection"];
        _timeParameter = _effect.Parameters["Time"];
        _stepsParameter = _effect.Parameters["STEPS"];
        _colorBaseParameter = _effect.Parameters["ColorBase"];
        _colorScaleParameter = _effect.Parameters["ColorScale"];
        _noiseScaleXParameter = _effect.Parameters["NoiseScaleX"];
        _noiseScaleYParameter = _effect.Parameters["NoiseScaleY"];
        _noiseScaleTParameter = _effect.Parameters["NoiseScaleT"];
        _noiseScale1Parameter = _effect.Parameters["NoiseScale1"];
        _noiseScale2Parameter = _effect.Parameters["NoiseScale2"];
        _warpStrengthParameter = _effect.Parameters["WarpStrength"];
        _warpScaleParameter = _effect.Parameters["WarpScale"];
        _warpSpeedParameter = _effect.Parameters["WarpSpeed"];
        _heatTurbulenceParameter = _effect.Parameters["HeatTurbulence"];
        _heatMixParameter = _effect.Parameters["HeatMix"];
        _warpRadialParameter = _effect.Parameters["WarpRadial"];
        _warpSwirlParameter = _effect.Parameters["WarpSwirl"];
    }

    public void Draw(
        QuadMesh quad,
        Texture2D maskTexture,
        Matrix world,
        Matrix viewProjection,
        float time,
        float steps,
        Vector3 colorBase,
        Vector3 colorScale,
        float noiseScaleX,
        float noiseScaleY,
        float noiseScaleT,
        float noiseScale1,
        float noiseScale2,
        Vector2 warpStrength,
        float warpScale,
        float warpSpeed,
        float heatTurbulence,
        float heatMix,
        float warpRadial,
        float warpSwirl)
    {
        if (!_hasValues || _maskTexture != maskTexture)
            _maskTextureParameter.SetValue(maskTexture);
        if (!_hasValues || _world != world)
            _worldParameter.SetValue(world);
        if (!_hasValues || _viewProjection != viewProjection)
            _viewProjectionParameter.SetValue(viewProjection);
        if (!_hasValues || _time != time)
            _timeParameter.SetValue(time);
        if (!_hasValues || _steps != steps)
            _stepsParameter.SetValue(steps);
        if (!_hasValues || _colorBase != colorBase)
            _colorBaseParameter.SetValue(colorBase);
        if (!_hasValues || _colorScale != colorScale)
            _colorScaleParameter.SetValue(colorScale);
        if (!_hasValues || _noiseScaleX != noiseScaleX)
            _noiseScaleXParameter.SetValue(noiseScaleX);
        if (!_hasValues || _noiseScaleY != noiseScaleY)
            _noiseScaleYParameter.SetValue(noiseScaleY);
        if (!_hasValues || _noiseScaleT != noiseScaleT)
            _noiseScaleTParameter.SetValue(noiseScaleT);
        if (!_hasValues || _noiseScale1 != noiseScale1)
            _noiseScale1Parameter.SetValue(noiseScale1);
        if (!_hasValues || _noiseScale2 != noiseScale2)
            _noiseScale2Parameter.SetValue(noiseScale2);
        if (!_hasValues || _warpStrength != warpStrength)
            _warpStrengthParameter.SetValue(warpStrength);
        if (!_hasValues || _warpScale != warpScale)
            _warpScaleParameter.SetValue(warpScale);
        if (!_hasValues || _warpSpeed != warpSpeed)
            _warpSpeedParameter.SetValue(warpSpeed);
        if (!_hasValues || _heatTurbulence != heatTurbulence)
            _heatTurbulenceParameter.SetValue(heatTurbulence);
        if (!_hasValues || _heatMix != heatMix)
            _heatMixParameter.SetValue(heatMix);
        if (!_hasValues || _warpRadial != warpRadial)
            _warpRadialParameter.SetValue(warpRadial);
        if (!_hasValues || _warpSwirl != warpSwirl)
            _warpSwirlParameter.SetValue(warpSwirl);

        _maskTexture = maskTexture;
        _world = world;
        _viewProjection = viewProjection;
        _time = time;
        _steps = steps;
        _colorBase = colorBase;
        _colorScale = colorScale;
        _noiseScaleX = noiseScaleX;
        _noiseScaleY = noiseScaleY;
        _noiseScaleT = noiseScaleT;
        _noiseScale1 = noiseScale1;
        _noiseScale2 = noiseScale2;
        _warpStrength = warpStrength;
        _warpScale = warpScale;
        _warpSpeed = warpSpeed;
        _heatTurbulence = heatTurbulence;
        _heatMix = heatMix;
        _warpRadial = warpRadial;
        _warpSwirl = warpSwirl;
        _hasValues = true;

        var graphicsDevice = _effect.GraphicsDevice;
        var previousBlend = graphicsDevice.BlendState;
        var previousDepth = graphicsDevice.DepthStencilState;
        var previousRasterizer = graphicsDevice.RasterizerState;

        graphicsDevice.BlendState = BlendState.NonPremultiplied;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
        graphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;   // the mask is authored for bilinear filtering

        quad.Draw(_effect);

        graphicsDevice.BlendState = previousBlend;
        graphicsDevice.DepthStencilState = previousDepth;
        graphicsDevice.RasterizerState = previousRasterizer;
    }
}
