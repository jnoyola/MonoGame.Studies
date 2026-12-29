using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>Moves every fighter by its command, through Study 3's capsule movement.</summary>
public sealed class MovementSystem(CombatStore store, CharacterMovementSystem movement)
{
    public void Step(float dt)
    {
        foreach (ref var chunk in store.World.Query(in store.Fighters).GetChunkIterator())
        {
            var bodies = chunk.GetSpan<CharacterBody>();
            var previous = chunk.GetSpan<PreviousBody>();
            var commands = chunk.GetSpan<CharacterCommand>();
            var fighters = chunk.GetSpan<Fighter>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                previous[i].Value = bodies[i];
                movement.Step(ref bodies[i], in commands[i], fighters[i].Definition.Movement, dt);
            }
        }
    }
}
