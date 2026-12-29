using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>How the enemies share the player out.</summary>
public sealed class EncounterSettings
{
    /// <summary>How many may be attacking at once, up close and from afar.</summary>
    public int MeleeTurns = 2, RangedTurns = 1;
    /// <summary>The least time between two attacks starting, so each can be read and answered.</summary>
    public float TurnGap = 0.55f;
}

/// <summary>
/// Decides what each enemy wants, into the same intents the player's buttons fill. A crowd that all
/// attacked at once would be unreadable, so enemies take turns: they circle at a distance, and a few
/// tickets let one or two of them in at a time, those the player can see first (the "kung fu circle" of
/// Kingdoms of Amalur in Game AI Pro; DOOM's and Batman: Arkham's attack tokens).
/// </summary>
public sealed class EnemyBrainSystem(CombatStore store)
{
    public readonly EncounterSettings Settings = new();
    private float _sinceTurn;

    /// <summary>For a new fight.</summary>
    public void Restart() => _sinceTurn = 0f;

    public void Step(float dt, float cameraYaw)
    {
        _sinceTurn += dt;
        var world = store.World;
        var hasPlayer = store.IsAlive(store.Player);
        var playerBody = world.IsAlive(store.Player) ? world.Get<CharacterBody>(store.Player) : default;
        GrantTurn(hasPlayer, in playerBody, cameraYaw);

        foreach (ref var chunk in world.Query(in store.Brains).GetChunkIterator())
        {
            var brains = chunk.GetSpan<EnemyBrain>();
            var fighters = chunk.GetSpan<Fighter>();
            var actions = chunk.GetSpan<ActionState>();
            var intents = chunk.GetSpan<FighterIntent>();
            var bodies = chunk.GetSpan<CharacterBody>();
            var commands = chunk.GetSpan<CharacterCommand>();
            var clocks = chunk.GetSpan<LocalClock>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                commands[i] = default;
                intents[i] = new FighterIntent { Target = store.Player, HasTarget = hasPlayer };
                Think(ref brains[i], fighters[i].Definition, in actions[i], in bodies[i], in playerBody, hasPlayer, chunk.Entity(i),
                    ref intents[i], ref commands[i], clocks[i].Dt);
            }
        }
    }

    /// <summary>Lets the best placed of those waiting have a turn, if there is room for one more.</summary>
    private void GrantTurn(bool hasPlayer, in CharacterBody player, float cameraYaw)
    {
        // Nobody starts on a player busy finishing one of them: it couldn't land, and the moment is theirs.
        if (!hasPlayer || _sinceTurn < Settings.TurnGap || CombatStore.IsFinishing(in store.World.Get<ActionState>(store.Player)))
            return;
        var world = store.World;
        int melee = 0, ranged = 0;
        Entity best = default;
        var bestScore = float.MaxValue;
        var view = CombatStore.Heading(cameraYaw);
        for (int pass = 0; pass < 2; ++pass)
        {
            for (int i = 0; i < store.FighterCount; ++i)
            {
                var entity = store.Fighters[i];
                if (!world.Has<EnemyBrain>(entity))
                    continue;
                ref var brain = ref world.Get<EnemyBrain>(entity);
                var definition = world.Get<Fighter>(entity).Definition;
                if (pass == 0)
                {
                    if (brain.State is BrainState.Engaging or BrainState.Attacking)
                    {
                        if (definition.Ranged) ++ranged; else ++melee;
                    }
                    continue;
                }
                if (brain.State != BrainState.Waiting || brain.Rest > 0f || definition.Moves.Length == 0
                    || (definition.Ranged ? ranged >= Settings.RangedTurns : melee >= Settings.MeleeTurns)
                    || world.Get<ActionState>(entity).Kind is ActionKind.Stagger or ActionKind.Held)
                    continue;
                var to = CombatStore.Flat(world.Get<CharacterBody>(entity).Position - player.Position);
                var distance = to.Length();
                var seen = distance > 1e-3f ? Vector2.Dot(to / distance, view) : 1f;
                // Out of sight counts as several metres further away; the longer it has waited, the nearer.
                var score = distance + (1f - seen) * 3f + brain.Rest;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = entity;
                }
            }
        }
        if (bestScore == float.MaxValue)
            return;
        ref var chosen = ref world.Get<EnemyBrain>(best);
        var moves = world.Get<Fighter>(best).Definition.Moves;
        chosen.State = BrainState.Engaging;
        chosen.Timer = 0f;
        chosen.Planned = moves[chosen.Random.Next(0, moves.Length)];
        _sinceTurn = 0f;
    }

    private void Think(ref EnemyBrain brain, FighterDefinition definition, in ActionState action, in CharacterBody body, in CharacterBody player, bool hasPlayer, Entity self,
        ref FighterIntent intent, ref CharacterCommand command, float dt)
    {
        if (brain.State == BrainState.Idle || dt <= 0f)
            return;
        brain.Timer += dt;
        var to = CombatStore.Flat(player.Position - body.Position);
        var distance = MathF.Max(to.Length(), 1e-3f);
        var toward = to / distance;
        command.Face = true;
        command.FaceYaw = CombatStore.YawOf(toward);

        if (action.Kind is ActionKind.Stagger or ActionKind.Held)
        {
            // Hurt: loses its turn, but not for long.
            if (brain.State != BrainState.Waiting)
                Rest(ref brain, definition, 0.5f);
            return;
        }

        switch (brain.State)
        {
            case BrainState.Engaging:
                if (!hasPlayer || brain.Timer > 4f)
                {
                    Rest(ref brain, definition, 0.5f);
                    break;
                }
                var strikes = distance <= definition.AttackRange;
                if (strikes && action.Kind == ActionKind.Free)
                {
                    intent.Move = brain.Planned;
                    brain.State = BrainState.Attacking;
                    brain.Timer = 0f;
                    return;
                }
                command.Move = toward;
                return;

            case BrainState.Attacking:
                // The move starts in this step's action system, so give it one before asking if it is over.
                if (brain.Timer > 0.05f && action.Kind != ActionKind.Attack)
                    Rest(ref brain, definition, 1f);
                return;
        }

        brain.Rest -= dt;
        brain.StrafeTime -= dt;
        if (brain.StrafeTime <= 0f)
        {
            brain.StrafeTime = MathHelper.Lerp(1.2f, 3.2f, brain.Random.NextSingle());
            var roll = brain.Random.NextSingle();
            brain.Strafe = roll < 0.4f ? -1f : roll < 0.8f ? 1f : 0f;
        }

        // Hold the ring: closer or further to its distance, and round it.
        var off = distance - definition.RingDistance;
        var side = new Vector2(-toward.Y, toward.X) * brain.Strafe;
        var move = toward * MathHelper.Clamp(off * 0.8f, -1f, 1f) + side * 0.75f + Crowding(self, body.Position);
        command.Walk = MathF.Abs(off) < 2.5f;
        if (move.LengthSquared() > 0.05f)
            command.Move = move.LengthSquared() > 1f ? Vector2.Normalize(move) : move;
    }

    private static void Rest(ref EnemyBrain brain, FighterDefinition definition, float share)
    {
        brain.State = BrainState.Waiting;
        brain.Timer = 0f;
        brain.Rest = MathHelper.Lerp(definition.RestMin, definition.RestMax, brain.Random.NextSingle()) * share;
        brain.Planned = null;
    }

    /// <summary>A push away from the others nearby, so a group spreads round the player instead of queueing (separation steering, Reynolds).</summary>
    private Vector2 Crowding(Entity self, Vector3 position)
    {
        const float reach = 2.4f;
        var push = Vector2.Zero;
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var other = store.Fighters[i];
            if (other == self || other == store.Player)
                continue;
            var away = CombatStore.Flat(position - store.World.Get<CharacterBody>(other).Position);
            var distance = away.Length();
            if (distance < reach && distance > 1e-3f)
                push += away / distance * (1f - distance / reach);
        }
        return push * 1.2f;
    }
}
