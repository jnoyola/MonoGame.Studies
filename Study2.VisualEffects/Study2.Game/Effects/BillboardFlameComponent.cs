using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Diagnostics;

namespace Study2.Game.Effects; // TODO: Does this make sense, or will it be thought of as MonoGame "Effects"? Same thing I guess.

public enum FlameBillboardMode
{
    ViewAligned,
    CameraFacing,
}

public class BillboardFlameComponent
{

    private FireEffect? _effect;
    private QuadMesh _quad;
    private Texture2D? _mask;
    private float _time;
    private Vector3 _position;
    private Vector3 _up;

    public BillboardFlameComponent(QuadMesh quad)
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
        BillboardMode = FlameBillboardMode.ViewAligned;

        _quad = quad;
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
    public FlameBillboardMode BillboardMode { get; set; }
    public Vector2 Scale
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public Vector3 ColorBase
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public Vector3 ColorScale
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public float NoiseScaleX
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public float NoiseScaleY
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public float NoiseScaleT
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public float NoiseScale1
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public float NoiseScale2
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public float Steps
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
        }
    }

    public float TimeScale { get; set; }

    public void Initialize(ContentManager content, FireEffect effect)
    {
        _effect = effect;
        _mask = content.Load<Texture2D>("Masks/fire_mask");
    }

    public void Reset()
    {
        _time = 0;
    }

    public void Update(float deltaTime)
    {
        _time += deltaTime;
    }

    public void Draw(Vector3 cameraPosition, Matrix view, Matrix projection)
    {
        Debug.Assert(_effect is not null);
        Debug.Assert(_mask is not null);

        var viewProjection = view * projection;

        // Build billboard world matrix facing the camera.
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

        // Offset the quad upward by half its scaled height so Position is the base edge.
        world.Translation += Up * Scale.Y * 0.5f;
        world = Matrix.CreateScale(Scale.X, Scale.Y, 1) * world;
        _effect.Draw(
            _quad,
            _mask,
            world,
            viewProjection,
            _time * TimeScale,
            Steps,
            ColorBase,
            ColorScale,
            Scale.X * NoiseScaleX,
            Scale.Y * NoiseScaleY,
            NoiseScaleT,
            NoiseScale1,
            NoiseScale2);
    }
}
