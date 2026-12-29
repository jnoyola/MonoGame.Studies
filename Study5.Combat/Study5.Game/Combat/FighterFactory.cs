using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;
using Study5.Game.Combat.Systems;
using Study5.Game.Presentation;
using Model = Study5.ContentFramework.Models.Model;

namespace Study5.Game.Combat;

/// <summary>Makes and removes fighter entities. Call only between queries: these move entities about in memory.</summary>
public sealed class FighterFactory(CombatStore store, Model model)
{
    private int _seed;

    public Entity CreatePlayer(Vector3 position, float yaw)
    {
        var definition = Roster.Hero;
        var body = CharacterBody.At(position, yaw);
        store.Player = store.World.Create(
            new Fighter { Definition = definition, Side = 0 },
            new ActionState { Pose = definition.Guard, PreviousPose = definition.Guard, From = definition.Guard },
            new FighterIntent(), body, new PreviousBody { Value = body }, new CharacterCommand(), new LocalClock(),
            new Vitals { Health = definition.Health, MaxHealth = definition.Health, Poise = definition.Poise, MaxPoise = definition.Poise },
            new Knockback(), new Energy { Value = 1f, Max = 3f }, new LockOn(),
            new Visual { Data = new FighterVisual(model, definition) });
        return store.Player;
    }

    public Entity CreateEnemy(FighterDefinition definition, Vector3 position, float yaw, bool idle = false)
    {
        var random = new XorShiftRandom(++_seed);
        var body = CharacterBody.At(position, yaw);
        var entity = store.World.Create(
            new Fighter { Definition = definition, Side = 1 },
            new ActionState { Pose = definition.Guard, PreviousPose = definition.Guard, From = definition.Guard },
            new FighterIntent(), body, new PreviousBody { Value = body }, new CharacterCommand(), new LocalClock(),
            new Vitals { Health = definition.Health, MaxHealth = definition.Health, Poise = definition.Poise, MaxPoise = definition.Poise, Mercy = 0.5f },
            new Knockback(),
            new EnemyBrain
            {
                State = idle ? BrainState.Idle : BrainState.Waiting,
                Rest = 0.8f + random.NextSingle() * 1.5f,
                Random = random,
            },
            new Visual { Data = new FighterVisual(model, definition) });
        store.AddCue(new Cue { Kind = CueKind.Spawn, Subject = entity, Position = position });
        return entity;
    }

    public void Remove(Entity entity) => store.World.Destroy(entity);

    /// <summary>Starts the brains' random sequences over, so a restarted fight plays out the same from the same input.</summary>
    public void ResetSeeds() => _seed = 0;
}
