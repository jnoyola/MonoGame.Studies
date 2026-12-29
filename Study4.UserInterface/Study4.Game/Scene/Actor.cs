using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study4.ContentFramework.Models;
using Study4.Game.Animations;
using Model = Study4.ContentFramework.Models.Model;

namespace Study4.Game.Scene;

/// <summary>A character standing in the arena: Study 1's animated model, with a tint to tell sides apart.</summary>
public sealed class Actor
{
    /// <summary>Where a nameplate or a damage number starts, above the feet.</summary>
    public const float Height = 1.95f;

    private readonly SkeletonPose _pose;
    private readonly SkinnedVertexColoredEffect _effect;
    private readonly SkinnedModelRenderer _renderer;
    private AnimationSet _animations;
    private AnimationState _state;

    public Vector3 Position;
    public float Yaw;
    public Vector3 Head => Position + Vector3.Up * Height;

    public Actor(GraphicsDevice device, ContentManager content, Vector3 position, float yaw, Color tint, float phase)
    {
        Position = position;
        Yaw = yaw;
        var model = content.Load<Model>("Models/man");
        _animations = content.Load<AnimationSet>("Models/man_anims");
        _pose = new SkeletonPose(model);
        _effect = new SkinnedVertexColoredEffect(content, "Effects/SkinnedVertexColoredEffect")
        {
            AmbientColor = new Vector3(0.42f, 0.4f, 0.46f),
            SpecularPower = 16,
            DirLight0Direction = Arena.Sun,
            DirLight0DiffuseColor = new Vector3(0.8f, 0.7f, 0.58f),
            DirLight0SpecularColor = Vector3.Zero,
        };
        Tint = tint.ToVector4();
        _renderer = new SkinnedModelRenderer(device, model, _effect);
        AnimationPlayer.Play(ref _state, _animations, AnimationLayer.Base, "idle", transitionDuration: 0f);
        AnimationPlayer.UpdateTime(ref _state, phase);
    }

    private Vector4 Tint { get; }

    public bool IsRunning
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            AnimationPlayer.Play(ref _state, _animations, AnimationLayer.Base, value ? "run_forward" : "idle", transitionDuration: 0.18f);
        }
    }

    /// <summary>Turns towards a yaw, quickly but not at once.</summary>
    public void TurnTo(float yaw, float dt) =>
        Yaw = MathHelper.WrapAngle(Yaw + MathHelper.WrapAngle(yaw - Yaw) * (1f - MathF.Exp(-12f * dt)));

    public void Update(float dt)
    {
        AnimationPlayer.UpdateTime(ref _state, dt);
        _pose.Sample(ref _state, ref _animations);
        _pose.ComputeSkinning();
    }

    public void Draw(Matrix view, Matrix projection, Viewport viewport) =>
        Draw(Matrix.CreateRotationY(Yaw) * Matrix.CreateTranslation(Position), view, projection, viewport);

    /// <summary>Draws the actor, as it is posed now, somewhere else.</summary>
    public void Draw(Matrix world, Matrix view, Matrix projection, Viewport viewport)
    {
        // The effect is one shared asset: each actor sets what is its own.
        _effect.DiffuseColor = Tint;
        _effect.Fade = 1f;
        _effect.ViewportSize = new Vector2(viewport.Width, viewport.Height);
        _renderer.Draw(world, view, projection, _pose.Skinning);
    }
}
