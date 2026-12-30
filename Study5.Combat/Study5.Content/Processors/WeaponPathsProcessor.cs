using Microsoft.Xna.Framework.Content.Pipeline;
using Study5.Content.Baking;
using Study5.Content.Importers;
using Study5.ContentFramework.Models;
using Study5.Game.Characters;
using Study5.Game.Combat;
using Study5.Game.Presentation;

namespace Study5.Content.Processors;

/// <summary>
/// Works out the weapon paths of the moves that need the character for it: the ones a clip moves, and the
/// one-handed cuts, whose weapon trails the arm. Done here so that the game's simulation needs neither the
/// model nor a skeleton.
/// </summary>
[ContentProcessor(DisplayName = "Weapon Paths - MonoGame.Studies")]
public class WeaponPathsProcessor : ContentProcessor<WeaponPathsSource, WeaponPaths>
{
    /// <summary>The full path of the content's root, where the source's files are.</summary>
    public required string Root { get; set; }
    /// <summary>How the game's own animations are built, so that both are from the same clips.</summary>
    public required GlbAnimationSetProcessor Animations { get; set; }

    public override WeaponPaths Process(WeaponPathsSource input, ContentProcessorContext context)
    {
        // The moves are written in the game's code, so new code means new paths.
        context.AddDependency(typeof(MoveLibrary).Assembly.Location);

        var animations = Animations.Process(Load(input.Animations, context), context);
        var model = new Model([], GlbModelProcessor.BuildBones(Load(input.Model, context)), null);
        var locomotion = new LocomotionSettings();
        var rig = new FighterRig(model, animations, locomotion);
        var paths = new Dictionary<string, PoseKey[]>(StringComparer.Ordinal);
        foreach (var move in MoveLibrary.Moves.All)
        {
            if (move.Clip is { } clip)
                paths[move.Id] = ClipBaker.Bake(rig, model, animations, move, clip);
        }
        var poses = new FighterPoseSystem(rig, animations, locomotion);
        foreach (var (fighter, moves) in input.Cuts)
        {
            foreach (var id in moves)
            {
                var move = MoveLibrary.Moves[id];
                paths[id] = CutBaker.Bake(rig, poses, model, Roster.Fighters[fighter], move, paths.GetValueOrDefault(id, move.Keys));
            }
        }
        return new WeaponPaths(paths);
    }

    private SharpGLTF.Schema2.ModelRoot Load(string file, ContentProcessorContext context)
    {
        var path = Path.Combine(Root, file);
        context.AddDependency(path);
        return SharpGLTF.Schema2.ModelRoot.Load(path);
    }
}
