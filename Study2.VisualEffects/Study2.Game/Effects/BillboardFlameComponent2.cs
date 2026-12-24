using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Diagnostics;

namespace Study2.Game.Effects;

public enum FlameBillboardMode
{
    ViewAligned,
    CameraFacing,
}

public sealed class BillboardFlameComponent2
{
    private Texture2D? _mask;
    private float _time;
    private Vector3 _position;
    private Vector3 _up;

    public BillboardFlameComponent2()
    {
        Position = Vector3.Zero;
        Up = Vector3.Up;
        Scale = Vector2.One;
        ColorBase = new Vector3(0.025f, 0.85f, 0.95f);
        ColorScale = new Vector3(0.08f, -0.20f, 0.50f);
        NoiseScaleX = 1.0f;
        NoiseScaleY = 0.5f;
        NoiseScaleT = 3.0f;
        NoiseScale1 = 2.0f;
        NoiseScale2 = 4.0f;
        Steps = 3.0f;
        TimeScale = 1.0f;
        WarpStrength = Vector2.Zero;
    }

    public Vector3 Position
    {
        get => _position;
        set => _position = value;
    }

    public Vector3 Up
    {
        get => _up;
        set => _up = value;
    }

    /// <summary>Content path of the packed RGB mask (R solidity, G heat, B looseness; see FireBillboardEffect2.fx).</summary>
    public required string MaskAsset { get; init; }

    public FlameBillboardMode BillboardMode { get; set; }
    public Vector2 Scale { get; set; }
    public Vector3 ColorBase { get; set; }
    public Vector3 ColorScale { get; set; }
    public float NoiseScaleX { get; set; }
    public float NoiseScaleY { get; set; }
    public float NoiseScaleT { get; set; }
    public float NoiseScale1 { get; set; }
    public float NoiseScale2 { get; set; }
    public float Steps { get; set; }
    public float TimeScale { get; set; }
    public Vector2 WarpStrength { get; set; }
    public float WarpScale { get; set; }
    public float WarpSpeed { get; set; }
    public float HeatTurbulence { get; set; }
    public float HeatMix { get; set; }
    public float WarpRadial { get; set; }
    public float WarpSwirl { get; set; }

    public void Initialize(ContentManager content)
    {
        _mask = content.Load<Texture2D>(MaskAsset);
    }

    public void Reset()
    {
        _time = 0;
    }

    public void Update(float deltaTime)
    {
        _time += deltaTime;
    }

    /// <summary>Records this frame's flame, billboarded for the camera, into <paramref name="flames"/> for the render thread.</summary>
    public void Record(FlameList flames, Vector3 cameraPosition, Matrix view)
    {
        Debug.Assert(_mask is not null);
        if (!flames.TryAdd(_mask!, out var index))
            return;

        Matrix world;
        if (BillboardMode == FlameBillboardMode.CameraFacing)
        {
            Matrix.CreateConstrainedBillboard(ref _position, ref cameraPosition, ref _up, view.Forward, null, out world);
        }
        else
        {
            var cameraBillboardPosition = _position + view.Backward;
            Matrix.CreateConstrainedBillboard(ref _position, ref cameraBillboardPosition, ref _up, view.Forward, null, out world);
        }

        world.Translation += Up * Scale.Y * 0.5f;
        world = Matrix.CreateScale(Scale.X, Scale.Y, 1) * world;
        ref var flame = ref flames.At(index);
        flame.SetWorld(in world);
        flame.Time = _time * TimeScale;
        flame.Steps = Steps;
        flame.ColorBase = ColorBase;
        flame.ColorScale = ColorScale;
        flame.NoiseScaleX = Scale.X * NoiseScaleX;
        flame.NoiseScaleY = Scale.Y * NoiseScaleY;
        flame.NoiseScaleT = NoiseScaleT;
        flame.NoiseScale1 = NoiseScale1;
        flame.NoiseScale2 = NoiseScale2;
        flame.WarpStrength = WarpStrength;
        flame.WarpScale = WarpScale;
        flame.WarpSpeed = WarpSpeed;
        flame.HeatTurbulence = HeatTurbulence;
        flame.HeatMix = HeatMix;
        flame.WarpRadial = WarpRadial;
        flame.WarpSwirl = WarpSwirl;
    }
}
