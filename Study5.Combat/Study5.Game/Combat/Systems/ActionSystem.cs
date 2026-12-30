using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>
/// What each fighter is doing: turns presses into actions, runs the current one along its timeline, and
/// says how the body moves for it. One small state machine for players and enemies alike; everything
/// particular to an attack is in its <see cref="MoveDefinition"/>.
/// <list type="bullet">
/// <item>A press waits a moment for its chance (the buffer), so a chain can be tapped ahead of itself.</item>
/// <item>A move's recovery can be cut short into the next attack, a dodge, a block or a step (cancels), so
/// the fighter answers as soon as the blow has landed.</item>
/// <item>An attack turns to its target and stretches its step to reach them (Unreal's motion warping).</item>
/// </list>
/// </summary>
public sealed class ActionSystem(CombatStore store)
{
    public void Step()
    {
        foreach (ref var chunk in store.World.Query(in store.Living).GetChunkIterator())
        {
            var actions = chunk.GetSpan<ActionState>();
            var intents = chunk.GetSpan<FighterIntent>();
            var bodies = chunk.GetSpan<CharacterBody>();
            var commands = chunk.GetSpan<CharacterCommand>();
            var clocks = chunk.GetSpan<LocalClock>();
            var fighters = chunk.GetSpan<Fighter>();
            var isPlayer = chunk.Has<PlayerControlled>();
            var energies = chunk.Has<Energy>() ? chunk.GetSpan<Energy>() : default;
            for (int i = 0; i < chunk.Count; ++i)
            {
                var self = new Self
                {
                    Entity = chunk.Entity(i),
                    Fighter = fighters[i],
                    Dt = clocks[i].Dt,
                    IsPlayer = isPlayer,
                };
                var none = new Energy();
                Advance(in self, ref actions[i], in intents[i], in bodies[i], ref commands[i], ref energies.IsEmpty ? ref none : ref energies[i]);
            }
        }
    }

    private struct Self
    {
        public Entity Entity;
        public Fighter Fighter;
        public float Dt;
        public bool IsPlayer;
    }

    private void Advance(in Self self, ref ActionState action, in FighterIntent intent, in CharacterBody body, ref CharacterCommand command, ref Energy energy)
    {
        var settings = store.Settings;
        var dt = self.Dt;
        action.PreviousTime = action.Time;
        action.PreviousPose = action.Pose;

        // The buffer listens even while hit stop holds the fighter: that is when most presses come.
        var press = intent.Dodge ? BufferedPress.Dodge : intent.Nova ? BufferedPress.Nova : intent.Bolt ? BufferedPress.Bolt
            : intent.Heavy ? BufferedPress.Heavy : intent.Light ? BufferedPress.Light : BufferedPress.None;
        if (press != BufferedPress.None)
        {
            action.Buffered = press;
            action.BufferTime = settings.Buffering ? settings.BufferTime : 0f;
        }
        if (dt <= 0f)
            return;

        action.Time += dt;
        Interrupt(in self, ref action, in intent, in body, ref energy);

        switch (action.Kind)
        {
            case ActionKind.Attack:
                Attack(in self, ref action, in intent, in body, ref command);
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
                if (intent.HasTarget || PickTarget(in self, in intent, in body, 4f, 180f, out action.Target))
                    Face(ref command, in body, intent.HasTarget ? intent.Target : action.Target, 900f);
                action.Pose = WeaponPose.Blend(in action.Pose, in MoveLibrary.Block, Approach(32f, dt));
                if (!intent.BlockHeld)
                    Free(ref action);
                break;
            case ActionKind.Stagger:
                Drive(ref command, Vector2.Zero);
                action.Pose = action.Time < action.Length * 0.6f
                    ? WeaponPose.Blend(in action.Pose, in MoveLibrary.Reeling, Approach(24f, dt))
                    : WeaponPose.Blend(in action.Pose, in self.Fighter.Definition.Guard, Approach(9f, dt));
                if (action.Time >= action.Length)
                    Free(ref action);
                break;
            case ActionKind.Held:
                Drive(ref command, Vector2.Zero);
                if (!IsHeldBy(action.Target, self.Entity))
                {
                    Stagger(ref action, 0.6f);
                    break;
                }
                Face(ref command, in body, action.Target, 900f);
                ref var theirs = ref store.World.Get<ActionState>(action.Target);
                if (theirs.Time >= theirs.Move!.StabAt)
                    action.Pose = WeaponPose.Blend(in action.Pose, in MoveLibrary.Skewered, Approach(26f, dt));
                break;
            default:
                action.Pose = WeaponPose.Blend(in action.Pose, in self.Fighter.Definition.Guard, Approach(10f, dt));
                break;
        }

        // After its chance: a press lives at least the step it arrived in, buffered or not.
        action.BufferTime -= dt;
        if (action.BufferTime < 0f)
            action.Buffered = BufferedPress.None;
    }

    /// <summary>Starts what the player pressed, or the brain chose, if the current action allows it now.</summary>
    private void Interrupt(in Self self, ref ActionState action, in FighterIntent intent, in CharacterBody body, ref Energy energy)
    {
        var settings = store.Settings;
        var move = action.Kind == ActionKind.Attack ? action.Move : null;
        var time = action.Time;
        bool attack, dodge, block;
        switch (action.Kind)
        {
            case ActionKind.Attack:
                attack = settings.Cancels && time >= move!.CancelToAttack;
                // The wind-up can always be abandoned, so a swing never traps the player in front of a blow.
                dodge = settings.Cancels && (time < move!.ActiveStart * 0.8f || time >= move.CancelToDodge);
                block = dodge;
                break;
            case ActionKind.Dodge:
                attack = time >= 0.17f;
                dodge = time >= settings.DodgeTime * 0.85f;
                block = time >= 0.3f;
                break;
            case ActionKind.Stagger:
                attack = false;
                block = false;
                dodge = self.IsPlayer && time >= action.Length * 0.6f;
                break;
            case ActionKind.Held:
                attack = dodge = block = false;
                break;
            default:
                attack = dodge = block = true;
                break;
        }

        if (intent.Move is { } chosen && action.Kind == ActionKind.Free)
        {
            Begin(in self, ref action, in intent, in body, chosen);
            return;
        }
        switch (action.Buffered)
        {
            case BufferedPress.Dodge when dodge:
                Dodge(in self, ref action, in intent, in body);
                return;
            case BufferedPress.Light when attack:
                Begin(in self, ref action, in intent, in body, action.Kind == ActionKind.Dodge ? MoveLibrary.Thrust : move?.NextLight ?? MoveLibrary.Slash);
                return;
            case BufferedPress.Heavy when attack && self.IsPlayer && TryFinish(in self, ref action, in intent, in body):
                return;
            case BufferedPress.Heavy when attack:
                Begin(in self, ref action, in intent, in body, move?.NextHeavy ?? MoveLibrary.Overhead);
                return;
            case BufferedPress.Bolt when attack:
                Cast(in self, ref action, in intent, in body, ref energy, MoveLibrary.CastBolt, 1f);
                return;
            case BufferedPress.Nova when attack:
                Cast(in self, ref action, in intent, in body, ref energy, MoveLibrary.Nova, 2f);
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

    /// <summary>
    /// Catches someone left open, the locked target first, and holds them until the move is done with them:
    /// two fighters in one animation, as Unreal's paired montages do it.
    /// </summary>
    private bool TryFinish(in Self self, ref ActionState action, in FighterIntent intent, in CharacterBody body)
    {
        var reach = store.Settings.FinisherReach;
        var target = intent.Target;
        var locked = intent.HasTarget && store.IsOpen(target)
            && CombatStore.Flat(store.World.Get<CharacterBody>(target).Position - body.Position).Length() <= reach;
        var direction = intent.Direction.LengthSquared() > 0.04f ? Vector2.Normalize(intent.Direction) : CombatStore.Heading(body.Yaw);
        if (!locked && !Targeting.PickOpen(store, body.Position, self.Fighter.Side, direction, reach, out target))
            return false;

        Begin(ref action, ActionKind.Attack);
        action.Move = MoveLibrary.Finisher;
        action.HasTarget = true;
        action.Target = target;
        Aim(ref action, in intent, in body);

        ref var theirs = ref store.World.Get<ActionState>(target);
        Begin(ref theirs, ActionKind.Held);
        theirs.HasTarget = true;
        theirs.Target = self.Entity;
        store.World.Get<Vitals>(target).Open = 0f;
        store.World.Get<Knockback>(target).Velocity = Vector2.Zero;
        store.World.Get<Knockback>(self.Entity).Velocity = Vector2.Zero;
        store.AddCue(new Cue { Kind = CueKind.Finisher, Subject = target, Position = body.Position + Vector3.Up * 1.2f, ByPlayer = true });
        return true;
    }

    private bool IsHeldBy(Entity attacker, Entity victim)
    {
        if (!store.IsAlive(attacker))
            return false;
        ref var theirs = ref store.World.Get<ActionState>(attacker);
        return CombatStore.IsFinishing(in theirs) && theirs.Target == victim;
    }

    /// <summary>The two beats of a finisher: the blade goes in, and the last blow, which the damage system settles.</summary>
    private void Finish(in Self self, in ActionState action, MoveDefinition move)
    {
        if (!store.IsAlive(action.Target))
            return;
        var ahead = new Vector3(action.LungeDirection.X, 0f, action.LungeDirection.Y);
        var victim = store.World.Get<CharacterBody>(action.Target).Position;
        var scale = store.World.Get<Fighter>(action.Target).Definition.Scale;
        if (Crossed(in action, move.StabAt))
        {
            if (store.Settings.HitStop)
            {
                store.World.Get<LocalClock>(self.Entity).Freeze = 0.11f;
                store.World.Get<LocalClock>(action.Target).Freeze = 0.11f;
            }
            store.AddCue(new Cue
            {
                Kind = CueKind.FinisherStab, Subject = action.Target, Position = victim - ahead * 0.2f + Vector3.Up * 1.2f,
                Direction = ahead, Swing = ahead, Trauma = 0.45f, ByPlayer = true,
            });
        }
        if (Crossed(in action, move.BlowAt))
        {
            // The turn is to the left, so the blade crosses from right to left as the player sees it.
            var across = new Vector3(ahead.Z, 0f, -ahead.X);
            store.AddHit(new HitEvent
            {
                Attacker = self.Entity, Victim = action.Target, Profile = move.Hit, Point = victim - ahead * 0.2f + Vector3.Up * (1.2f * scale),
                Direction = ahead, Swing = Vector3.Normalize(across + ahead * 0.4f + Vector3.Up * 0.25f), DamageScale = 1f,
            });
        }
    }

    private void Cast(in Self self, ref ActionState action, in FighterIntent intent, in CharacterBody body, ref Energy energy, MoveDefinition spell, float cost)
    {
        if (energy.Value + 1e-3f < cost)
        {
            action.Buffered = BufferedPress.None;
            store.AddCue(new Cue { Kind = CueKind.NoEnergy, Subject = self.Entity, Position = body.Position, ByPlayer = self.IsPlayer });
            return;
        }
        energy.Value -= cost;
        Begin(in self, ref action, in intent, in body, spell);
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
        action.HitCount = 0;
        action.ShockDone = action.CastDone = action.TelegraphDone = action.Rewarded = false;
        action.Charge = 0f;
        action.ChargeReleased = false;
        action.DamageScale = 1f;
        action.HasTarget = false;
    }

    private static void Free(ref ActionState action) => Begin(ref action, ActionKind.Free, action.Buffered);

    private static void Begin(ref ActionState action, ActionKind kind, BufferedPress keep)
    {
        Begin(ref action, kind);
        action.Buffered = keep;
    }

    private void Begin(in Self self, ref ActionState action, in FighterIntent intent, in CharacterBody body, MoveDefinition move)
    {
        Begin(ref action, ActionKind.Attack);
        action.Move = move;
        action.HasTarget = PickTarget(in self, in intent, in body, move.CastAt >= 0f ? 16f : MathF.Max(2.4f, move.LungeMax + move.StandOff + 0.6f), 70f, out action.Target);
        Aim(ref action, in intent, in body);
    }

    private void Dodge(in Self self, ref ActionState action, in FighterIntent intent, in CharacterBody body)
    {
        Begin(ref action, ActionKind.Dodge);
        action.DodgedFrom = body.Position;
        // Back, away from trouble, unless the player says where.
        action.LungeDirection = intent.Direction.LengthSquared() > 0.04f ? Vector2.Normalize(intent.Direction) : -CombatStore.Heading(body.Yaw);
        store.AddCue(new Cue
        {
            Kind = CueKind.Dodge, Subject = self.Entity, Position = body.Position,
            Direction = new Vector3(action.LungeDirection.X, 0f, action.LungeDirection.Y), ByPlayer = self.IsPlayer,
        });
    }

    /// <summary>The locked target if there is one; else, with aim assist, whoever fits the way the player pushes.</summary>
    private bool PickTarget(in Self self, in FighterIntent intent, in CharacterBody body, float reach, float cone, out Entity target)
    {
        if (intent.HasTarget)
        {
            target = intent.Target;
            return true;
        }
        target = default;
        if (!store.Settings.AimAssist)
            return false;
        var direction = intent.Direction.LengthSquared() > 0.04f ? Vector2.Normalize(intent.Direction) : CombatStore.Heading(body.Yaw);
        return Targeting.Pick(store, body.Position, self.Fighter.Side, direction, reach, cone, out target);
    }

    /// <summary>Points the attack at its target and sizes its step to arrive at striking distance.</summary>
    private void Aim(ref ActionState action, in FighterIntent intent, in CharacterBody body)
    {
        var move = action.Move!;
        if (action.HasTarget && store.IsAlive(action.Target))
        {
            var to = CombatStore.Flat(store.World.Get<CharacterBody>(action.Target).Position - body.Position);
            var distance = to.Length();
            if (distance > 0.05f)
                action.LungeDirection = to / distance;
            var standOff = move.StandOff;
            if (move.Finisher)
                standOff += store.World.Get<Fighter>(action.Target).Definition.HurtRadius - 0.32f;   // room for a brute
            action.LungeDistance = MathHelper.Clamp(distance - standOff, 0f, move.LungeMax);
            // Too far to reach: a swing at the air, stepping only as far as it would have.
            if (distance > move.LungeMax + move.StandOff + 1.5f)
                action.LungeDistance = move.Lunge;
            return;
        }
        action.LungeDirection = intent.Direction.LengthSquared() > 0.04f ? Vector2.Normalize(intent.Direction) : CombatStore.Heading(body.Yaw);
        action.LungeDistance = move.Lunge;
    }

    private void Attack(in Self self, ref ActionState action, in FighterIntent intent, in CharacterBody body, ref CharacterCommand command)
    {
        var move = action.Move!;

        // Charging holds the wind-up while the button is down.
        if (move.ChargeAt >= 0f && self.IsPlayer && !action.ChargeReleased && action.Time >= move.ChargeAt)
        {
            if (intent.HeavyHeld && action.Charge < 1.6f)
            {
                var before = action.Charge;
                action.Charge += self.Dt / move.ChargeTime;
                action.Time = move.ChargeAt;
                if (before < 1f && action.Charge >= 1f)
                    store.AddCue(new Cue { Kind = CueKind.Charged, Subject = self.Entity, Position = body.Position + Vector3.Up * 1.9f, ByPlayer = true });
            }
            else
            {
                action.ChargeReleased = true;
                action.DamageScale = MathHelper.Lerp(1f, move.ChargeDamage, MathHelper.Clamp(action.Charge, 0f, 1f));
            }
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

        action.Pose = WeaponPath.Sample(move.Path, in action.From, action.Time);

        if (move.Finisher)
            Finish(in self, in action, move);
        if (Crossed(in action, move.TelegraphAt) && !action.TelegraphDone)
        {
            action.TelegraphDone = true;
            var tip = Tip(in self, in action, in body);
            store.AddCue(new Cue { Kind = move.Hit.Unblockable ? CueKind.TelegraphUnblockable : CueKind.Telegraph, Subject = self.Entity, Position = tip });
        }
        if (move.ActiveEnd > 0f && Crossed(in action, move.ActiveStart))
        {
            store.AddCue(new Cue
            {
                Kind = move.Hit.HitStop > 0.1f ? CueKind.HeavySwing : CueKind.Swing,
                Subject = self.Entity, Position = body.Position + Vector3.Up * 1.2f, ByPlayer = self.IsPlayer,
            });
        }
        if (move.Shot is not null && Crossed(in action, move.CastAt) && !action.CastDone)
        {
            action.CastDone = true;
            Shoot(in self, in action, in body, move);
        }
        if (action.Time >= move.Duration)
            Free(ref action);
    }

    private void Shoot(in Self self, in ActionState action, in CharacterBody body, MoveDefinition move)
    {
        var shot = move.Shot!;
        var turn = Matrix.CreateRotationY(body.Yaw);
        var scale = self.Fighter.Definition.Scale;
        var from = shot.FromFreeHand ? action.Pose.OffHand : action.Pose.Hand + action.Pose.Blade * 0.6f;
        var origin = body.Position + Vector3.TransformNormal(from, turn) * scale;
        var direction = new Vector3(action.LungeDirection.X, 0f, action.LungeDirection.Y);
        if (action.HasTarget && store.IsAlive(action.Target))
        {
            var aim = store.World.Get<CharacterBody>(action.Target).Position + Vector3.Up * 1.1f - origin;
            if (aim.LengthSquared() > 0.01f)
                direction = Vector3.Normalize(aim);
        }
        store.AddShot(new Projectile
        {
            Position = origin,
            PreviousPosition = origin,
            Velocity = direction * shot.Speed,
            Owner = self.Entity,
            Target = action.Target,
            HasTarget = action.HasTarget,
            Side = self.Fighter.Side,
            Move = move,
        });
        store.AddCue(new Cue { Kind = CueKind.Cast, Subject = self.Entity, Position = origin, Direction = direction, ByPlayer = self.IsPlayer });
    }

    private static Vector3 Tip(in Self self, in ActionState action, in CharacterBody body)
    {
        action.Pose.InWorld(body.Position, body.Yaw, self.Fighter.Definition.Scale, self.Fighter.Definition.WeaponLength, out _, out var tip);
        return tip;
    }

    private static bool Crossed(in ActionState action, float time) => time >= 0f && action.PreviousTime < time && action.Time >= time;

    private static void Drive(ref CharacterCommand command, Vector2 velocity)
    {
        command.Driven = true;
        command.DrivenVelocity = velocity;
        command.Move = Vector2.Zero;
    }

    private void Face(ref CharacterCommand command, in CharacterBody body, Entity target, float rate)
    {
        if (!store.IsAlive(target))
            return;
        var to = CombatStore.Flat(store.World.Get<CharacterBody>(target).Position - body.Position);
        if (to.LengthSquared() < 0.01f)
            return;
        command.Face = true;
        command.FaceYaw = CombatStore.YawOf(to);
        command.FaceRateDegrees = rate;
    }

    /// <summary>How far to blend in one step to close on a moving goal at a rate, whatever the step's length.</summary>
    private static float Approach(float rate, float dt) => 1f - MathF.Exp(-rate * dt);

    /// <summary>Knocks a fighter out of whatever it was doing.</summary>
    public static void Stagger(ref ActionState action, float seconds)
    {
        Begin(ref action, ActionKind.Stagger);
        action.Length = seconds;
    }
}
