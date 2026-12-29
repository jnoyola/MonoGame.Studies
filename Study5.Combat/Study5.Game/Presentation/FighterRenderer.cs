using Arch.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study5.ContentFramework.Models;
using Study5.Game.Characters;
using Study5.Game.Combat;
using Study5.Game.Combat.Systems;
using Study5.Game.Rendering;
using Model = Study5.ContentFramework.Models.Model;

namespace Study5.Game.Presentation;

/// <summary>
/// Draws every fighter entity: reads its simulation state between the last two steps, poses its visual, and
/// draws body, weapon and shadow. Reads components and never writes them.
/// </summary>
public sealed class FighterRenderer(GraphicsDevice device, CombatStore store, Model model, Texture2D skin, FighterPoseSystem poses, StaticMesh[] weapons, Vector3 sun)
{
    private const float TrailLife = 0.17f;
    private const float AlertDistance = 9f;
    private const float FadeTime = 1f;

    /// <summary>One darkening per pixel, however many of a body's triangles fold onto it.</summary>
    private static readonly DepthStencilState ShadowOnce = new()
    {
        DepthBufferWriteEnable = false,
        StencilEnable = true,
        StencilFunction = CompareFunction.Equal,
        ReferenceStencil = 0,
        StencilPass = StencilOperation.Increment,
    };

    private readonly QueryDescription _all = new QueryDescription().WithAll<Visual, Fighter, CharacterBody, PreviousBody, ActionState, LocalClock>();
    private readonly FighterVisual[] _drawn = new FighterVisual[CombatStore.MaxFighters];
    private int _count;

    public bool Trails = true;

    private static bool Cuts(MoveDefinition move, float time) => move.Finisher
        ? time > move.StabAt - 0.05f && time < move.StabAt + 0.02f || time > move.BlowAt - 0.13f && time < move.BlowAt + 0.12f
        : move.ActiveEnd > 0f && time >= move.ActiveStart - 0.03f && time <= move.ActiveEnd + 0.05f;

    /// <summary>After each step: lays the weapon's trail along the path the simulation swept, finer than frames.</summary>
    public void SampleTrails()
    {
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            if (!store.IsAlive(entity))
                continue;
            var visual = store.World.Get<Visual>(entity).Data;
            ref var action = ref store.World.Get<ActionState>(entity);
            if (!Trails || action.Kind != ActionKind.Attack || action.Move is not { } move || !Cuts(move, action.Time))
            {
                visual.Trail.Break();
                continue;
            }
            if (store.World.Get<LocalClock>(entity).Dt <= 0f)
                continue;
            ref var body = ref store.World.Get<CharacterBody>(entity);
            ref var previous = ref store.World.Get<PreviousBody>(entity).Value;
            var definition = visual.Definition;
            for (int s = 1; s <= 2; ++s)
            {
                var t = s / 2f;
                WeaponPose.Blend(in action.PreviousPose, in action.Pose, t).InWorld(Vector3.Lerp(previous.Position, body.Position, t),
                    previous.Yaw + MathHelper.WrapAngle(body.Yaw - previous.Yaw) * t, definition.Scale, definition.WeaponLength, out var grip, out var tip);
                visual.Trail.Add(Vector3.Lerp(grip, tip, 0.3f), tip);
            }
        }
    }

    /// <summary>Poses everyone for the frame. <paramref name="alpha"/> is how far it lies between the last two steps.</summary>
    public void Pose(float alpha, float simulatedTime, float realTime)
    {
        _count = 0;
        var hasPlayer = store.World.IsAlive(store.Player);
        var player = hasPlayer ? store.World.Get<CharacterBody>(store.Player).Position : Vector3.Zero;
        var nearest = float.MaxValue;
        for (int i = 0; i < store.FighterCount; ++i)
        {
            if (store.Fighters[i] != store.Player && store.World.IsAlive(store.Fighters[i]))
                nearest = MathF.Min(nearest, Vector3.Distance(player, store.World.Get<CharacterBody>(store.Fighters[i]).Position));
        }

        foreach (ref var chunk in store.World.Query(in _all).GetChunkIterator())
        {
            var visuals = chunk.GetSpan<Visual>();
            var fighters = chunk.GetSpan<Fighter>();
            var bodies = chunk.GetSpan<CharacterBody>();
            var previous = chunk.GetSpan<PreviousBody>();
            var actions = chunk.GetSpan<ActionState>();
            var clocks = chunk.GetSpan<LocalClock>();
            for (int i = 0; i < chunk.Count && _count < _drawn.Length; ++i)
            {
                var visual = visuals[i].Data;
                _drawn[_count++] = visual;
                visual.Flash *= MathF.Exp(-15f * realTime);
                visual.Trail.Update(simulatedTime, TrailLife);
                if (visual.Fallen)
                {
                    poses.UpdateFallen(visual, alpha, simulatedTime);
                    continue;
                }
                ref readonly var body = ref bodies[i];
                ref readonly var was = ref previous[i].Value;
                ref readonly var action = ref actions[i];
                var isPlayer = fighters[i].Side == 0;
                var frozen = clocks[i].Freeze > 0f;
                var view = new FighterView
                {
                    Position = Vector3.Lerp(was.Position, body.Position, alpha),
                    Yaw = was.Yaw + MathHelper.WrapAngle(body.Yaw - was.Yaw) * alpha,
                    Velocity = body.Velocity,
                    Pose = WeaponPose.Blend(in action.PreviousPose, in action.Pose, alpha),
                    Kind = action.Kind,
                    Time = action.Time,
                    Length = action.Length,
                    Move = action.Move,
                    Heading = action.LungeDirection,
                    ClipTime = MathHelper.Lerp(action.PreviousTime, action.Time, alpha),
                    StepAhead = StepAhead(in action),
                    Alert = !isPlayer || nearest < AlertDistance,
                    Dt = frozen ? 0f : store.WitchTime > 0f && !isPlayer ? simulatedTime * CombatStore.WitchRate : simulatedTime,
                };
                poses.Update(visual, in view, realTime);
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
        for (int i = 0; i < _count; ++i)
        {
            var visual = _drawn[i];
            lit.Look(Vector3.One, Vector3.Zero, Vector4.Zero, visual.Fade * MathHelper.Clamp(visual.Age * 2.5f, 0f, 1f));
            lit.ApplySkinned(visual.World * flatten, visual.Pose.Skinning, LitPass.Shadow);
            DrawModel();
            lit.ApplyStatic(visual.Weapon * flatten, LitPass.Shadow);
            weapons[(int)visual.Definition.Weapon].Draw(device);
        }
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    /// <summary>
    /// Draws a body in every pass at load, shrunk to nothing: the driver finishes a shader when it is first
    /// drawn with, which otherwise falls on the frame the first fighter appears.
    /// </summary>
    public void Warm(LitEffect lit)
    {
        var bones = new Matrix[model.Bones.Length];
        lit.Look(Vector3.One, Vector3.Zero, Vector4.Zero, 1f);
        lit.Paint(skin, Vector3.Zero);
        foreach (var pass in Enum.GetValues<LitPass>())
        {
            lit.ApplySkinned(Matrix.CreateScale(0f), bones, pass);
            DrawModel();
        }
    }

    public void Draw(LitEffect lit, FighterVisual? hero, float heroFade)
    {
        device.SamplerStates[0] = SamplerState.AnisotropicClamp;
        for (int i = 0; i < _count; ++i)
        {
            var visual = _drawn[i];
            var isHero = visual == hero;
            var fade = visual.Fade * MathHelper.Clamp(visual.Age * 2.5f, 0f, 1f) * (isHero ? heroFade : 1f);
            if (fade <= 0f)
                continue;
            var pass = fade < 1f ? LitPass.Faded : LitPass.Solid;
            var rim = isHero ? new Vector3(0.20f, 0.34f, 0.62f) : new Vector3(0.52f, 0.22f, 0.14f);
            var flash = new Vector4(visual.FlashColor, visual.Flash > 0.02f ? visual.Flash : 0f);
            lit.Look(visual.Definition.Tint, rim, flash, fade);
            lit.Paint(skin, visual.Definition.Glow);
            lit.ApplySkinned(in visual.World, visual.Pose.Skinning, pass);
            DrawModel();
            lit.Look(Vector3.One, rim, Vector4.Zero, fade);
            lit.ApplyStatic(in visual.Weapon, pass);
            weapons[(int)visual.Definition.Weapon].Draw(device);
        }
    }

    public void AddTrails(VfxRenderer vfx)
    {
        for (int i = 0; i < _count; ++i)
            vfx.Trail(_drawn[i].Trail, _drawn[i].Definition == Roster.Hero ? FeedbackSystem.HeroColor * 1.3f : FeedbackSystem.EnemyColor, TrailLife);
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

    /// <summary>One step of every falling body, and its fading away before it is removed.</summary>
    public void StepFallen(float dt)
    {
        foreach (ref var chunk in store.World.Query(in store.Fallen).GetChunkIterator())
        {
            var visuals = chunk.GetSpan<Visual>();
            var fighters = chunk.GetSpan<Fighter>();
            var clocks = chunk.GetSpan<LocalClock>();
            var dead = chunk.GetSpan<Dead>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                var visual = visuals[i].Data;
                if (fighters[i].Side != 0)
                    visual.Fade = MathHelper.Clamp((EncounterSystem.GoneAfter - dead[i].Age) / FadeTime, 0f, 1f);
                if (visual.Fallen)
                    visual.Ragdoll.Step(clocks[i].Freeze > 0f ? 0f : dt, Arena.Radius - 0.1f);
            }
        }
    }
}
