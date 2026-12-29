using Arch.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study5.ContentFramework.Models;
using Study5.Game.Characters;
using Study5.Game.Combat;
using Study5.Game.Rendering;
using Model = Study5.ContentFramework.Models.Model;

namespace Study5.Game.Presentation;

/// <summary>
/// Draws every fighter entity: reads its simulation state between the last two steps, poses its visual, and
/// draws body, weapon and shadow. Reads components and never writes them.
/// </summary>
public sealed class FighterRenderer(GraphicsDevice device, CombatStore store, Model model, Texture2D skin, FighterPoseSystem poses, StaticMesh weapon, Vector3 sun)
{
    private const float TrailLife = 0.17f;

    /// <summary>One darkening per pixel, however many of a body's triangles fold onto it.</summary>
    private static readonly DepthStencilState ShadowOnce = new()
    {
        DepthBufferWriteEnable = false,
        StencilEnable = true,
        StencilFunction = CompareFunction.Equal,
        ReferenceStencil = 0,
        StencilPass = StencilOperation.Increment,
    };

    private readonly QueryDescription _all = new QueryDescription().WithAll<Visual, Fighter, CharacterBody, PreviousBody, ActionState>();
    private readonly List<FighterVisual> _drawn = [];

    public bool Trails = true;

    private static bool Cuts(MoveDefinition move, float time) => time >= move.ActiveStart - 0.03f && time <= move.ActiveEnd + 0.05f;

    /// <summary>After each step: lays the weapon's trail along the path the simulation swept, finer than frames.</summary>
    public void SampleTrails()
    {
        foreach (ref var chunk in store.World.Query(in _all).GetChunkIterator())
        {
            var visuals = chunk.GetSpan<Visual>();
            var actions = chunk.GetSpan<ActionState>();
            var bodies = chunk.GetSpan<CharacterBody>();
            var previous = chunk.GetSpan<PreviousBody>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                var visual = visuals[i].Data;
                ref readonly var action = ref actions[i];
                if (!Trails || action.Kind != ActionKind.Attack || action.Move is not { } move || !Cuts(move, action.Time))
                {
                    visual.Trail.Break();
                    continue;
                }
                ref readonly var body = ref bodies[i];
                ref readonly var was = ref previous[i].Value;
                var definition = visual.Definition;
                for (int s = 1; s <= 2; ++s)
                {
                    var t = s / 2f;
                    WeaponPose.Blend(in action.PreviousPose, in action.Pose, t).InWorld(Vector3.Lerp(was.Position, body.Position, t),
                        was.Yaw + MathHelper.WrapAngle(body.Yaw - was.Yaw) * t, definition.Scale, definition.WeaponLength, out var grip, out var tip);
                    visual.Trail.Add(Vector3.Lerp(grip, tip, 0.3f), tip);
                }
            }
        }
    }

    /// <summary>Poses everyone for the frame. <paramref name="alpha"/> is how far it lies between the last two steps.</summary>
    public void Pose(float alpha, float dt)
    {
        _drawn.Clear();
        foreach (ref var chunk in store.World.Query(in _all).GetChunkIterator())
        {
            var visuals = chunk.GetSpan<Visual>();
            var bodies = chunk.GetSpan<CharacterBody>();
            var previous = chunk.GetSpan<PreviousBody>();
            var actions = chunk.GetSpan<ActionState>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                var visual = visuals[i].Data;
                _drawn.Add(visual);
                visual.Trail.Update(dt, TrailLife);
                ref readonly var body = ref bodies[i];
                ref readonly var was = ref previous[i].Value;
                ref readonly var action = ref actions[i];
                var view = new FighterView
                {
                    Position = Vector3.Lerp(was.Position, body.Position, alpha),
                    Yaw = was.Yaw + MathHelper.WrapAngle(body.Yaw - was.Yaw) * alpha,
                    Velocity = body.Velocity,
                    Pose = WeaponPose.Blend(in action.PreviousPose, in action.Pose, alpha),
                    Kind = action.Kind,
                    Move = action.Move,
                    Heading = action.LungeDirection,
                    ClipTime = MathHelper.Lerp(action.PreviousTime, action.Time, alpha),
                    StepAhead = StepAhead(in action),
                    Dt = dt,
                };
                poses.Update(visual, in view);
            }
        }
    }

    /// <summary>How much of an attack's step is left (the integral of ActionSystem's lunge speed).</summary>
    private static Vector3 StepAhead(in ActionState action)
    {
        if (action.Kind != ActionKind.Attack || action.Move is not { } move || action.Time >= move.LungeEnd || action.Time < move.LungeStart - 0.05f)
            return Vector3.Zero;
        var u = MathHelper.Clamp((action.Time - move.LungeStart) / (move.LungeEnd - move.LungeStart), 0f, 1f);
        var left = action.LungeDistance * (1f - u * u * (3f - 2f * u));
        return new Vector3(action.LungeDirection.X, 0f, action.LungeDirection.Y) * left;
    }

    public void DrawShadows(LitEffect lit)
    {
        // Straight down the sun's rays onto the floor, which is flat: exact, for the price of drawing again.
        var flatten = Matrix.Identity;
        flatten.M21 = -sun.X / sun.Y;
        flatten.M22 = 0f;
        flatten.M23 = -sun.Z / sun.Y;
        flatten.M42 = 0.012f;
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = ShadowOnce;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var visual in _drawn)
        {
            lit.Look(Vector3.Zero, MathHelper.Clamp(visual.Age * 2.5f, 0f, 1f));
            lit.ApplySkinned(visual.World * flatten, visual.Pose.Skinning, LitPass.Shadow);
            DrawModel();
            lit.ApplyStatic(visual.Weapon * flatten, LitPass.Shadow);
            weapon.Draw(device);
        }
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    /// <summary>Draws everyone; <paramref name="cameraFade"/> is below 1 when the camera is too close to see past them.</summary>
    public void Draw(LitEffect lit, float cameraFade)
    {
        device.SamplerStates[0] = SamplerState.AnisotropicClamp;
        foreach (var visual in _drawn)
        {
            var fade = MathHelper.Clamp(visual.Age * 2.5f, 0f, 1f) * cameraFade;
            if (fade <= 0f)
                continue;
            var pass = fade < 1f ? LitPass.Faded : LitPass.Solid;
            var rim = new Vector3(0.20f, 0.34f, 0.62f);
            lit.Look(rim, fade);
            lit.Paint(skin, visual.Definition.Glow);
            lit.ApplySkinned(in visual.World, visual.Pose.Skinning, pass);
            DrawModel();
            lit.ApplyStatic(in visual.Weapon, pass);
            weapon.Draw(device);
        }
    }

    public void AddTrails(VfxRenderer vfx)
    {
        foreach (var visual in _drawn)
            vfx.Trail(visual.Trail, FeedbackSystem.HeroColor * 1.3f, TrailLife);
    }

    private void DrawModel()
    {
        foreach (var mesh in model.Meshes)
        {
            device.SetVertexBuffer(mesh.VertexBuffer);
            device.Indices = mesh.IndexBuffer;
            device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.PrimitiveCount);
        }
    }
}
