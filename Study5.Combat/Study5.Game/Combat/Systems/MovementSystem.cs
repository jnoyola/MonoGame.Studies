using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>
/// Moves every living fighter by its command and the push it still carries from hits, each on its own
/// clock, through Study 3's capsule movement; then keeps fighters from standing in each other.
/// </summary>
public sealed class MovementSystem(CombatStore store, CharacterMovementSystem movement)
{
    private const float KnockbackDecay = 7f;
    /// <summary>Metres per second under which a push no longer shows.</summary>
    private const float LeastPush = 0.5f;

    public void Step()
    {
        foreach (ref var chunk in store.World.Query(in store.Living).GetChunkIterator())
        {
            var bodies = chunk.GetSpan<CharacterBody>();
            var previous = chunk.GetSpan<PreviousBody>();
            var commands = chunk.GetSpan<CharacterCommand>();
            var clocks = chunk.GetSpan<LocalClock>();
            var fighters = chunk.GetSpan<Fighter>();
            var knockbacks = chunk.GetSpan<Knockback>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                previous[i].Value = bodies[i];
                var dt = clocks[i].Dt;
                if (dt <= 0f)
                    continue;
                ref var push = ref knockbacks[i].Velocity;
                var command = commands[i];
                var settings = fighters[i].Definition.Movement;
                if (!command.Driven && push.LengthSquared() > LeastPush * LeastPush)
                {
                    // Walking, or behind a block: carried along at its own pace, so the push shows.
                    command.Driven = true;
                    command.DrivenVelocity = command.Move * (command.Walk ? settings.WalkSpeed : command.Sprint ? settings.SprintSpeed : settings.RunSpeed);
                }
                if (command.Driven)
                    command.DrivenVelocity += push;
                push *= MathF.Exp(-KnockbackDecay * dt);
                movement.Step(ref bodies[i], in command, settings, dt);
            }
        }
        Separate();
    }

    /// <summary>
    /// Pushes overlapping fighters apart, the lighter one further. A dodge passes through: slipping past
    /// someone is what it is for.
    /// </summary>
    private void Separate()
    {
        var world = store.World;
        for (int a = 0; a < store.FighterCount; ++a)
        {
            var first = store.Fighters[a];
            if (world.Get<ActionState>(first).Kind == ActionKind.Dodge)
                continue;
            ref var bodyA = ref world.Get<CharacterBody>(first);
            var definitionA = world.Get<Fighter>(first).Definition;
            for (int b = a + 1; b < store.FighterCount; ++b)
            {
                var second = store.Fighters[b];
                ref var bodyB = ref world.Get<CharacterBody>(second);
                var definitionB = world.Get<Fighter>(second).Definition;
                var between = CombatStore.Flat(bodyB.Position - bodyA.Position);
                var reach = definitionA.HurtRadius + definitionB.HurtRadius;
                var squared = between.LengthSquared();
                if (squared >= reach * reach || world.Get<ActionState>(second).Kind == ActionKind.Dodge)
                    continue;
                var distance = MathF.Sqrt(squared);
                var direction = distance > 1e-4f ? between / distance : Vector2.UnitX;
                // Half the overlap a step: firm, without a pop when a dodge ends on top of someone.
                var push = direction * ((reach - distance) * 0.5f);
                var shareA = definitionB.Mass / (definitionA.Mass + definitionB.Mass);
                bodyA.Position -= new Vector3(push.X, 0f, push.Y) * shareA;
                bodyB.Position += new Vector3(push.X, 0f, push.Y) * (1f - shareA);
            }
        }
    }
}
