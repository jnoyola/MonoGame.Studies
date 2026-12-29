using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>Who an attack is meant for, when the player hasn't said by locking on.</summary>
public static class Targeting
{
    /// <summary>
    /// The living enemy that best fits a direction: near, and close to the way the player is pushing or
    /// facing. Angle weighs most, as pushing toward someone is how a player says who they mean (Batman:
    /// Arkham's freeflow, God of War's soft lock).
    /// </summary>
    public static bool Pick(CombatStore store, Vector3 position, byte side, Vector2 direction, float reach, float coneDegrees, out Entity best)
    {
        best = default;
        var bestScore = float.MaxValue;
        var minDot = MathF.Cos(MathHelper.ToRadians(coneDegrees));
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            if (store.World.Get<Fighter>(entity).Side == side)
                continue;
            var to = CombatStore.Flat(store.World.Get<CharacterBody>(entity).Position - position);
            var distance = to.Length();
            if (distance > reach || distance < 1e-3f)
                continue;
            var dot = Vector2.Dot(to / distance, direction);
            // Someone within arm's length is a target wherever they stand.
            if (dot < minDot && distance > 1.6f)
                continue;
            var score = distance + (1f - dot) * 3f;
            if (score < bestScore)
            {
                bestScore = score;
                best = entity;
            }
        }
        return bestScore < float.MaxValue;
    }

    /// <summary>The nearest enemy open to a finisher, those the player faces or pushes toward first.</summary>
    public static bool PickOpen(CombatStore store, Vector3 position, byte side, Vector2 direction, float reach, out Entity best)
    {
        best = default;
        var bestScore = float.MaxValue;
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            if (!store.IsOpen(entity) || store.World.Get<Fighter>(entity).Side == side)
                continue;
            var to = CombatStore.Flat(store.World.Get<CharacterBody>(entity).Position - position);
            var distance = to.Length();
            if (distance > reach)
                continue;
            var score = distance + (distance > 1e-3f ? 1f - Vector2.Dot(to / distance, direction) : 0f) * 2f;
            if (score < bestScore)
            {
                bestScore = score;
                best = entity;
            }
        }
        return bestScore < float.MaxValue;
    }
}
