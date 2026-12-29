using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study6.ContentFramework.Models;
using Study6.Game.Animations;
using Study6.Game.Cameras;
using Study6.Game.Physics;
using Study6.Game.Rendering;
using Model = Study6.ContentFramework.Models.Model;

namespace Study6.Game.Characters;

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
    public StepSmoothingState StepSmoothing;

    public readonly LocomotionSettings Locomotion = new();
    public readonly StepSmoothingSettings StepSmoothingSettings = new();
    public readonly FootPlacementSettings FootPlacement = new();

    private CollisionWorld _world = null!;
    private Model _model = null!;
    private AnimationSet _animations;
    private SkeletonPose _pose = null!;
    private SkinnedModelRenderer _renderer = null!;
    private FootPlacementRig _footRig = null!;
    private LocomotionState _locomotion;
    private FootPlacementState _feet;
    private float _modelYaw;
    private float _slopeDrop, _slopeDropVelocity;
    private float _alpha, _yaw;
    private Matrix _worldMatrix;
    private float _lean;
    /// <summary>Afloat: the body leans forward as it swims.</summary>
    public bool Swimming;

    /// <summary>Where the capsule is drawn this frame: between the last two steps.</summary>
    public Vector3 RenderPosition { get; private set; }

    /// <summary>What the feet stand on; changes with the world.</summary>
    public void Enter(CollisionWorld world) => _world = world;

    public void Load(GraphicsDevice device, ContentManager content)
    {
        _model = content.Load<Model>("Models/man");
        _animations = content.Load<AnimationSet>("Models/man_anims");
        _pose = new SkeletonPose(_model);
        _renderer = new SkinnedModelRenderer(device, _model, new SceneEffect(content.Load<Effect>("Effects/Character")));

        // Match the run's playback to the ground speed, and turn the model to face +Z, from the clip itself.
        StrideAnalysis.Measure(_model, _animations, Locomotion.RunClip, "mixamorig:LeftFoot", "mixamorig:RightFoot", out var runSpeed, out var forward);
        if (runSpeed > 0.5f)
            Locomotion.RunClipSpeed = runSpeed;
        _modelYaw = MathF.Atan2(forward.X, forward.Y);
        _footRig = new FootPlacementRig(_model, _animations, Locomotion.IdleClip,
            ["mixamorig:LeftUpLeg", "mixamorig:LeftLeg", "mixamorig:LeftFoot"],
            ["mixamorig:RightUpLeg", "mixamorig:RightLeg", "mixamorig:RightFoot"]);
    }

    /// <summary>Puts the character at a position and facing, at rest.</summary>
    public void Place(Vector3 position, float yaw)
    {
        Body = CharacterBody.At(position, yaw);
        PreviousBody = Body;
        StepSmoothing = default;
    }

    /// <summary>
    /// Sets where the capsule is drawn: <paramref name="alpha"/> of the way from the previous step to the
    /// last. Without it the character moves in step-sized jumps whenever frames and steps don't line up.
    /// </summary>
    public void Interpolate(float alpha)
    {
        _alpha = alpha;
        RenderPosition = Vector3.Lerp(PreviousBody.Position, Body.Position, alpha);
        _yaw = PreviousBody.Yaw + MathHelper.WrapAngle(Body.Yaw - PreviousBody.Yaw) * alpha;
    }

    /// <summary>Picks and advances the animation from the movement; called once a frame while playing.</summary>
    public void Animate(float capsuleRadius, float dt)
    {
        CharacterAnimationSystem.Update(ref _locomotion, ref _animations, in Body, Locomotion, dt);

        // Without foot placement: on a slope the capsule touches downhill of its centre, so its bottom
        // floats above the ground under the feet by r/cos(slope) - r, and the mesh is drawn that much
        // lower. Experimental; foot placement is the standard, and does this per foot.
        var drop = Body.IsGrounded && Body.GroundNormal.Y > 0.1f
            ? capsuleRadius * (1f / Body.GroundNormal.Y - 1f)
            : 0f;
        _slopeDrop = FollowCameraSystem.SmoothDamp(_slopeDrop, drop, ref _slopeDropVelocity, 0.08f, dt);
    }

    /// <summary>
    /// Poses the model, turns it to its facing and places its feet on the ground under them (the hips
    /// lowered for the lower foot, each leg solved). Once a frame, before its shadow is drawn.
    /// </summary>
    public void Pose(float dt)
    {
        _pose.Sample(ref _locomotion.Animation, ref _animations);
        var orientation = Matrix.CreateRotationY(_yaw - _modelYaw);
        // No swimming clip in Study 1's set: afloat, the run leans into the water with speed.
        var speed = new Vector2(Body.Velocity.X, Body.Velocity.Z).Length();
        _lean += ((Swimming ? 0.35f + 0.75f * MathF.Min(1f, speed / 3f) : 0f) - _lean) * (1f - MathF.Exp(-dt * 6f));
        if (_lean > 0.001f)
        {
            // About the chest, which stays at the surface.
            var across = new Vector3(MathF.Cos(_yaw), 0f, -MathF.Sin(_yaw));
            orientation *= Matrix.CreateTranslation(0f, -1.35f, 0f) * Matrix.CreateFromAxisAngle(across, _lean) * Matrix.CreateTranslation(0f, 1.35f, 0f);
        }
        // The mesh's base: the capsule's, trailing it after steps (step smoothing).
        var meshBase = RenderPosition + Vector3.Up * StepSmoothing.At(_alpha);
        var pelvis = FootPlacementSystem.Update(ref _feet, _footRig, _pose, _world, orientation * Matrix.CreateTranslation(meshBase),
            meshBase, Body.Velocity, Body.IsGrounded, FootPlacement, dt);
        var lower = FootPlacement.Enabled ? -pelvis : _slopeDrop;
        _worldMatrix = orientation * Matrix.CreateTranslation(meshBase - Vector3.Up * lower);
        FootPlacementSystem.Solve(ref _feet, _footRig, _pose, _worldMatrix, FootPlacement, dt);
        _pose.ComputeSkinning();
    }

    /// <summary><paramref name="fade"/> below 1 dithers it out (0 skips it).</summary>
    public void Draw(SceneFrame frame, float fade)
    {
        if (fade > 0f)
            _renderer.Draw(frame, _worldMatrix, _pose.Skinning, fade);
    }

    public void DrawShadow(SceneFrame frame, Matrix cascade) => _renderer.DrawShadow(frame, cascade, _worldMatrix, _pose.Skinning);
}
