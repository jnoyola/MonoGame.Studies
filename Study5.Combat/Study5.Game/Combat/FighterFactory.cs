using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;
using Study5.Game.Presentation;
using Model = Study5.ContentFramework.Models.Model;

namespace Study5.Game.Combat;

/// <summary>Makes and removes fighter entities. Call only between queries: these move entities about in memory.</summary>
public sealed class FighterFactory(CombatStore store, Model model)
{
    public Entity CreatePlayer(Vector3 position, float yaw)
    {
        var definition = Roster.Hero;
        var body = CharacterBody.At(position, yaw);
        store.Player = store.World.Create(
            new Fighter { Definition = definition },
            new ActionState { Pose = definition.Guard, PreviousPose = definition.Guard, From = definition.Guard },
            new FighterIntent(), body, new PreviousBody { Value = body }, new CharacterCommand(),
            new Visual { Data = new FighterVisual(model, definition) });
        return store.Player;
    }

    public void Remove(Entity entity) => store.World.Destroy(entity);
}
