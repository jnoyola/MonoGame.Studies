using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Effects;

public sealed class FireEffect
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

    private bool _hasValues;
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
    private Texture2D? _maskTexture;

    public FireEffect(ContentManager content)
    {
        _effect = content.Load<Effect>("Effects/FireBillboardEffect");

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
        float noiseScale2)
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
        _maskTexture = maskTexture;
        _hasValues = true;

        var graphicsDevice = _effect.GraphicsDevice;
        var previousBlend = graphicsDevice.BlendState;
        var previousDepth = graphicsDevice.DepthStencilState;
        var previousRasterizer = graphicsDevice.RasterizerState;

        graphicsDevice.BlendState = BlendState.NonPremultiplied;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;

        quad.Draw(_effect);

        graphicsDevice.BlendState = previousBlend;
        graphicsDevice.DepthStencilState = previousDepth;
        graphicsDevice.RasterizerState = previousRasterizer;
    }
}
