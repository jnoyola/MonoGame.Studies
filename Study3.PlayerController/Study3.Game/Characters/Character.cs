using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study3.ContentFramework.Models;
using Study3.Game.Animations;
using Study3.Game.Cameras;
using Study3.Game.Physics;
using Study3.Game.Rendering;
using Model = Study3.ContentFramework.Models.Model;

namespace Study3.Game.Characters;

/// <summary>
/// The player's character: the body the movement system steps, and the animated model drawn for it.
/// Unreal's Character pairs the same two (its movement component's state, and its skeletal mesh with the
/// animation and IK). The work stays in the systems; this holds their data and calls them in order.
/// </summary>
public sealed class Character
{
    /// <summary>The capsule, as of the last fixed step.</summary>
    public CharacterBody Body;
    /// <summary>The capsule one step earlier: frames draw between the two.</summary>
    public CharacterBody PreviousBody;

    public readonly LocomotionSettings Locomotion = new();

    private CollisionWorld _world = null!;
    private Model _model = null!;
    private AnimationSet _animations;
    private SkeletonPose _pose = null!;
    private SkinnedVertexColoredEffect _effect = null!;
    private SkinnedModelRenderer _renderer = null!;
    private BlobShadow _shadow = null!;
    private LocomotionState _locomotion;
    private float _modelYaw;
    private float _slopeDrop, _slopeDropVelocity;
    private float _yaw;

    /// <summary>Where the capsule is drawn this frame: between the last two steps.</summary>
    public Vector3 RenderPosition { get; private set; }

    public void Load(GraphicsDevice device, ContentManager content, CollisionWorld world, Vector3 sun)
    {
        _world = world;
        _model = content.Load<Model>("Models/man");
        _animations = content.Load<AnimationSet>("Models/man_anims");
        _pose = new SkeletonPose(_model);
        _effect = new SkinnedVertexColoredEffect(content, "Effects/SkinnedVertexColoredEffect")
        {
            DiffuseColor = Vector4.One,
            AmbientColor = new Vector3(0.4f),
            SpecularPower = 16,
            DirLight0Direction = sun,
            DirLight0DiffuseColor = new Vector3(0.6f),
            DirLight0SpecularColor = Vector3.Zero,
        };
        _renderer = new SkinnedModelRenderer(device, _model, _effect);
        _shadow = new BlobShadow(device);

        // Match the run's playback to the ground speed, and turn the model to face +Z, from the clip itself.
        StrideAnalysis.Measure(_model, _animations, Locomotion.RunClip, "mixamorig:LeftFoot", "mixamorig:RightFoot", out var runSpeed, out var forward);
        if (runSpeed > 0.5f)
            Locomotion.RunClipSpeed = runSpeed;
        _modelYaw = MathF.Atan2(forward.X, forward.Y);
    }

    /// <summary>Puts the character at a position and facing, at rest.</summary>
    public void Place(Vector3 position, float yaw)
    {
        Body = CharacterBody.At(position, yaw);
        PreviousBody = Body;
    }

    /// <summary>
    /// Sets where the capsule is drawn: <paramref name="alpha"/> of the way from the previous step to the
    /// last. Without it the character moves in step-sized jumps whenever frames and steps don't line up.
    /// </summary>
    public void Interpolate(float alpha)
    {
        RenderPosition = Vector3.Lerp(PreviousBody.Position, Body.Position, alpha);
        _yaw = PreviousBody.Yaw + MathHelper.WrapAngle(Body.Yaw - PreviousBody.Yaw) * alpha;
    }

    /// <summary>Picks and advances the animation from the movement; called once a frame while playing.</summary>
    public void Animate(float capsuleRadius, float dt)
    {
        CharacterAnimationSystem.Update(ref _locomotion, ref _animations, in Body, Locomotion, dt);

        // Without foot placement: on a slope the capsule touches downhill of its centre, so its bottom
        // floats above the ground under the feet by r/cos(slope) - r, and the mesh is drawn that much
        // lower. Experimental; foot placement (Unreal's and Unity's foot IK) is the standard, per foot.
        var drop = Body.IsGrounded && Body.GroundNormal.Y > 0.1f
            ? capsuleRadius * (1f / Body.GroundNormal.Y - 1f)
            : 0f;
        _slopeDrop = FollowCameraSystem.SmoothDamp(_slopeDrop, drop, ref _slopeDropVelocity, 0.08f, dt);
    }

    /// <summary>
    /// Poses the model, turns it to its facing and draws it with its shadow. <paramref name="fade"/> below 1
    /// dithers it out (0 skips it).
    /// </summary>
    public void Draw(Matrix view, Matrix projection, Viewport viewport, float fade)
    {
        _pose.Sample(ref _locomotion.Animation, ref _animations);
        var orientation = Matrix.CreateRotationY(_yaw - _modelYaw);
        var world = orientation * Matrix.CreateTranslation(RenderPosition - Vector3.Up * _slopeDrop);
        _pose.ComputeSkinning();
        if (fade > 0f)
        {
            _effect.Fade = fade;
            _effect.ViewportSize = new Vector2(viewport.Width, viewport.Height);
            _renderer.Draw(world, view, projection, _pose.Skinning);
        }

        if (_world.Raycast(RenderPosition + Vector3.Up * 0.5f, Vector3.Down, 40f, out var ground))
            _shadow.Draw(ground.Point, ground.Normal, RenderPosition.Y - ground.Point.Y, 0.42f, view, projection);
    }
}
