using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using MonoGame.Framework.Content.Pipeline.Builder;
using Study5.Content.Importers;
using Study5.Content.Processors;
using Study5.ContentFramework.Models;
using Study5.Game.Combat;

namespace Study5.Content;

public class Builder : ContentBuilder
{
    public static int Main(string[] args)
    {
        var builder = new Builder();

        if (args is not null && args.Length > 0)
        {
            builder.Run(args);
        }
        else
        {
            builder.Run(
                new ContentBuilderParams
                {
                    Mode = ContentBuilderMode.Builder,
                    WorkingDirectory = $"{AppContext.BaseDirectory}../../../",
                    SourceDirectory = "Assets",
                }
            );
        }

        return builder.FailedToBuild > 0 ? -1 : 0;
    }

    public override IContentCollection GetContentCollection()
    {
        var content = new ContentCollection();

        content.Include("Effects/Lit.fx");
        content.Include("Effects/Vfx.fx");
        content.Include("Effects/PostProcess.fx");

        content.Include("Fonts/Tahoma_14.spritefont");
        content.Include("Fonts/Tahoma_Bold_36.spritefont");

        content.Include(
            "Models/duelist.glb",
            contentProcessor: new GlbModelProcessor { ReverseIndexWinding = true, ColoringStyle = GlbModelProcessor.ColoringStyleOption.Texture }
        );
        content.Include(
            "Models/duelist_skin.png",
            contentProcessor: new TextureProcessor { GenerateMipmaps = true, PremultiplyAlpha = false, ColorKeyEnabled = false, TextureFormat = TextureProcessorOutputFormat.DxtCompressed }
        );

        var animations = new GlbAnimationSetProcessor
        {
            Animations =
            [
                new() { Name = "idle", WrapMode = WrapMode.Loop },
                new() { Name = "run_forward", WrapMode = WrapMode.Loop },
                new() { Name = "slash", WrapMode = WrapMode.Clamp },
                new() { Name = "backhand", WrapMode = WrapMode.Clamp },
                new() { Name = "overhead", WrapMode = WrapMode.Clamp },
                new() { Name = "roll", WrapMode = WrapMode.Clamp },
                new() { Name = "hit_reaction", WrapMode = WrapMode.Clamp },
                new() { Name = "cast_right", WrapMode = WrapMode.Clamp },
                new() { Name = "cast_left", WrapMode = WrapMode.Clamp },
                new() { Name = "ground_slam", WrapMode = WrapMode.Clamp },
                new() { Name = "hand_closed_left", WrapMode = WrapMode.Clamp },
                new() { Name = "hand_closed_right", WrapMode = WrapMode.Clamp },
            ],
            AnimationLayerDefinitions =
            [
                new(AnimationLayer.Base),
                new(AnimationLayer.Action),
                new(AnimationLayer.AdditiveBase),
            ],
        };
        content.Include("Models/duelist_anims.glb", contentProcessor: animations);
        content.Include(
            WeaponPaths.Asset + ".json",
            contentImporter: new WeaponPathsImporter(),
            contentProcessor: new WeaponPathsProcessor { Root = Parameters.RootedSourceDirectory, Animations = animations }
        );
        return content;
    }
}
