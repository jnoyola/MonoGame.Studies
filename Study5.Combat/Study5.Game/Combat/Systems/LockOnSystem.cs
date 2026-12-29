using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>
/// Keeps the player's lock: taken on the enemy nearest the middle of the view, moved by a flick of the
/// look, handed to the next enemy when one falls, and let go when far away (Dark Souls, with God of War's
/// hand-over so a fight never stops to re-target).
/// </summary>
public sealed class LockOnSystem(CombatStore store)
{
    private const float Reach = 18f;

    public void Update(bool toggled, Vector2 lookStick, Vector2 lookMouseDegrees, Vector3 cameraPosition, float cameraYaw)
    {
        if (!store.IsAlive(store.Player))
            return;
        ref var lockOn = ref store.World.Get<LockOn>(store.Player);
        if (toggled)
        {
            lockOn.Active = !lockOn.Active && Best(cameraPosition, CombatStore.Heading(cameraYaw), default, 0f, out lockOn.Target);
            return;
        }
        if (!lockOn.Active)
            return;

        var player = store.World.Get<CharacterBody>(store.Player).Position;
        if (!store.IsAlive(lockOn.Target))
        {
            lockOn.Active = Best(cameraPosition, CombatStore.Heading(cameraYaw), default, 0f, out lockOn.Target);
            return;
        }
        if (Vector3.Distance(player, store.World.Get<CharacterBody>(lockOn.Target).Position) > Reach)
        {
            lockOn.Active = false;
            return;
        }

        var flick = MathF.Abs(lookStick.X) > 0.7f ? MathF.Sign(lookStick.X) : MathF.Abs(lookMouseDegrees.X) > 6f ? MathF.Sign(lookMouseDegrees.X) : 0;
        if (flick != 0 && !lockOn.Flicked && Best(cameraPosition, CombatStore.Heading(cameraYaw), lockOn.Target, flick, out var next))
            lockOn.Target = next;
        lockOn.Flicked = flick != 0 || (lockOn.Flicked && MathF.Abs(lookStick.X) > 0.3f);
    }

    /// <summary>The enemy nearest the middle of the view; or, given a side, the next one over on it.</summary>
    private bool Best(Vector3 camera, Vector2 view, Entity except, float side, out Entity best)
    {
        best = default;
        var bestScore = float.MaxValue;
        var player = store.World.Get<CharacterBody>(store.Player).Position;
        var from = side == 0f ? view : Vector2.Normalize(CombatStore.Flat(store.World.Get<CharacterBody>(except).Position - camera));
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            // The list is a step old: whoever has just been killed is still in it.
            if (entity == store.Player || !store.IsAlive(entity) || (side != 0f && entity == except))
                continue;
            var position = store.World.Get<CharacterBody>(entity).Position;
            var distance = Vector3.Distance(position, player);
            if (distance > Reach)
                continue;
            var to = Vector2.Normalize(CombatStore.Flat(position - camera));
            // Positive to the view's right.
            var angle = MathF.Atan2(-(from.Y * to.X - from.X * to.Y), Vector2.Dot(from, to));
            if (side != 0f && angle * side <= 0f)
                continue;
            var score = MathF.Abs(angle) * 6f + distance * (side == 0f ? 0.6f : 0.1f);
            if (score < bestScore)
            {
                bestScore = score;
                best = entity;
            }
        }
        return bestScore < float.MaxValue;
    }
}
