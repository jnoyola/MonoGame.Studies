using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>
/// What each fighter is doing: turns presses into actions, runs the current one along its timeline, and
/// says how the body moves for it. One small state machine; everything particular to an attack is in its
/// <see cref="MoveDefinition"/>.
/// <list type="bullet">
/// <item>A press waits a moment for its chance (the buffer), so a chain can be tapped ahead of itself.</item>
/// <item>A move's recovery can be cut short into the next attack, a dodge, a block or a step (cancels), so
/// the fighter answers as soon as the blow has landed.</item>
/// </list>
/// </summary>
public sealed class ActionSystem(CombatStore store)
{
    public void Step(float dt)
    {
        foreach (ref var chunk in store.World.Query(in store.Fighters).GetChunkIterator())
        {
            var actions = chunk.GetSpan<ActionState>();
            var intents = chunk.GetSpan<FighterIntent>();
            var bodies = chunk.GetSpan<CharacterBody>();
            var commands = chunk.GetSpan<CharacterCommand>();
            var fighters = chunk.GetSpan<Fighter>();
            for (int i = 0; i < chunk.Count; ++i)
                Advance(fighters[i].Definition, ref actions[i], in intents[i], in bodies[i], ref commands[i], dt);
        }
    }

    private void Advance(FighterDefinition definition, ref ActionState action, in FighterIntent intent, in CharacterBody body, ref CharacterCommand command, float dt)
    {
        var settings = store.Settings;
        action.PreviousTime = action.Time;
        action.PreviousPose = action.Pose;

        var press = intent.Dodge ? BufferedPress.Dodge : intent.Heavy ? BufferedPress.Heavy : intent.Light ? BufferedPress.Light : BufferedPress.None;
        if (press != BufferedPress.None)
        {
            action.Buffered = press;
            action.BufferTime = settings.Buffering ? settings.BufferTime : 0f;
        }

        action.Time += dt;
        Interrupt(ref action, in intent, in body);

        switch (action.Kind)
        {
            case ActionKind.Attack:
                Attack(definition, ref action, in intent, in body, ref command, dt);
                break;
            case ActionKind.Dodge:
                var progress = MathHelper.Clamp(action.Time / settings.DodgeTime, 0f, 1f);
                Drive(ref command, action.LungeDirection * (settings.DodgeSpeed * MathF.Pow(1f - progress, 0.9f)));
                action.Pose = WeaponPose.Blend(in action.Pose, in MoveLibrary.Dash, Approach(18f, dt));
                if (action.Time >= settings.DodgeTime)
                    Free(ref action);
                break;
            case ActionKind.Block:
                command.Walk = true;
                command.Sprint = false;
                action.Pose = WeaponPose.Blend(in action.Pose, in MoveLibrary.Block, Approach(32f, dt));
                if (!intent.BlockHeld)
                    Free(ref action);
                break;
            default:
                action.Pose = WeaponPose.Blend(in action.Pose, in definition.Guard, Approach(10f, dt));
                break;
        }

        // After its chance: a press lives at least the step it arrived in, buffered or not.
        action.BufferTime -= dt;
        if (action.BufferTime < 0f)
            action.Buffered = BufferedPress.None;
    }

    /// <summary>Starts what the player pressed, if the current action allows it now.</summary>
    private void Interrupt(ref ActionState action, in FighterIntent intent, in CharacterBody body)
    {
        var settings = store.Settings;
        var move = action.Kind == ActionKind.Attack ? action.Move : null;
        var time = action.Time;
        bool attack, dodge, block;
        switch (action.Kind)
        {
            case ActionKind.Attack:
                attack = settings.Cancels && time >= move!.CancelToAttack;
                // The wind-up can always be abandoned, so a swing never traps the player.
                dodge = settings.Cancels && (time < move!.ActiveStart * 0.8f || time >= move.CancelToDodge);
                block = dodge;
                break;
            case ActionKind.Dodge:
                attack = time >= 0.17f;
                dodge = time >= settings.DodgeTime * 0.85f;
                block = time >= 0.3f;
                break;
            default:
                attack = dodge = block = true;
                break;
        }

        switch (action.Buffered)
        {
            case BufferedPress.Dodge when dodge:
                Dodge(ref action, in intent, in body);
                return;
            case BufferedPress.Light when attack:
                Begin(ref action, in intent, in body, action.Kind == ActionKind.Dodge ? MoveLibrary.Thrust : move?.NextLight ?? MoveLibrary.Slash);
                return;
            case BufferedPress.Heavy when attack:
                Begin(ref action, in intent, in body, move?.NextHeavy ?? MoveLibrary.Overhead);
                return;
        }
        if (intent.BlockHeld && block && action.Kind != ActionKind.Block)
        {
            Begin(ref action, ActionKind.Block);
            return;
        }
        if (move is not null && settings.Cancels && time >= move.CancelToMove && intent.Direction.LengthSquared() > 0.1f)
            Free(ref action);
    }

    private static void Begin(ref ActionState action, ActionKind kind)
    {
        action.Kind = kind;
        action.Move = null;
        action.Time = action.PreviousTime = 0f;
        // The turn of a finished spin is the same as none; anything else would unwind it.
        action.Pose.Spin = MathHelper.WrapAngle(action.Pose.Spin);
        action.PreviousPose = action.Pose;
        action.From = action.Pose;
        action.Buffered = BufferedPress.None;
        action.Charge = 0f;
        action.ChargeReleased = false;
    }

    private static void Free(ref ActionState action) => Begin(ref action, ActionKind.Free, action.Buffered);

    private static void Begin(ref ActionState action, ActionKind kind, BufferedPress keep)
    {
        Begin(ref action, kind);
        action.Buffered = keep;
    }

    private static void Begin(ref ActionState action, in FighterIntent intent, in CharacterBody body, MoveDefinition move)
    {
        Begin(ref action, ActionKind.Attack);
        action.Move = move;
        Aim(ref action, in intent, in body);
    }

    private void Dodge(ref ActionState action, in FighterIntent intent, in CharacterBody body)
    {
        Begin(ref action, ActionKind.Dodge);
        // Back, away from trouble, unless the player says where.
        action.LungeDirection = intent.Direction.LengthSquared() > 0.04f ? Vector2.Normalize(intent.Direction) : -CombatStore.Heading(body.Yaw);
        store.AddCue(new Cue { Kind = CueKind.Dodge, Position = body.Position });
    }

    /// <summary>Points the attack the way the player pushes, or else ahead.</summary>
    private static void Aim(ref ActionState action, in FighterIntent intent, in CharacterBody body)
    {
        action.LungeDirection = intent.Direction.LengthSquared() > 0.04f ? Vector2.Normalize(intent.Direction) : CombatStore.Heading(body.Yaw);
        action.LungeDistance = action.Move!.Lunge;
    }

    private void Attack(FighterDefinition definition, ref ActionState action, in FighterIntent intent, in CharacterBody body, ref CharacterCommand command, float dt)
    {
        var move = action.Move!;

        // Charging holds the wind-up while the button is down.
        if (move.ChargeAt >= 0f && !action.ChargeReleased && action.Time >= move.ChargeAt)
        {
            if (intent.HeavyHeld && action.Charge < 1.6f)
            {
                var before = action.Charge;
                action.Charge += dt / move.ChargeTime;
                action.Time = move.ChargeAt;
                if (before < 1f && action.Charge >= 1f)
                    store.AddCue(new Cue { Kind = CueKind.Charged, Position = body.Position + Vector3.Up * 1.9f });
            }
            else
                action.ChargeReleased = true;
        }

        var turning = action.Time <= move.TurnUntil;
        if (turning)
            Aim(ref action, in intent, in body);

        var velocity = Vector2.Zero;
        if (action.Time > move.LungeStart && action.Time <= move.LungeEnd)
        {
            // Speeds up into the strike and is spent by its end; the integral over the window is the distance.
            var span = move.LungeEnd - move.LungeStart;
            var u = (action.Time - move.LungeStart) / span;
            velocity = action.LungeDirection * (action.LungeDistance / span * 6f * u * (1f - u));
        }
        Drive(ref command, velocity);
        if (turning || (action.Time <= move.TurnUntil + 0.05f))
        {
            command.Face = true;
            command.FaceYaw = CombatStore.YawOf(action.LungeDirection);
            command.FaceRateDegrees = move.TurnRateDegrees;
        }

        action.Pose = WeaponPath.Sample(move.Keys, in action.From, action.Time);

        if (Crossed(in action, move.ActiveStart))
            store.AddCue(new Cue { Kind = move.Heavy ? CueKind.HeavySwing : CueKind.Swing, Position = body.Position + Vector3.Up * 1.2f });
        if (Crossed(in action, move.ShockAt))
        {
            var ahead = CombatStore.Heading(body.Yaw) * (move.ShockAhead * definition.Scale);
            store.AddCue(new Cue
            {
                Kind = CueKind.Shock, Position = body.Position + new Vector3(ahead.X, 0f, ahead.Y), Trauma = 0.35f,
                // A charged blow shakes a wider circle.
                Amount = move.ShockRadius * (1f + 0.35f * MathF.Min(action.Charge, 1f)),
            });
        }
        if (action.Time >= move.Duration)
            Free(ref action);
    }

    private static bool Crossed(in ActionState action, float time) => time >= 0f && action.PreviousTime < time && action.Time >= time;

    private static void Drive(ref CharacterCommand command, Vector2 velocity)
    {
        command.Driven = true;
        command.DrivenVelocity = velocity;
        command.Move = Vector2.Zero;
    }

    /// <summary>How far to blend in one step to close on a moving goal at a rate, whatever the step's length.</summary>
    private static float Approach(float rate, float dt) => 1f - MathF.Exp(-rate * dt);
}
