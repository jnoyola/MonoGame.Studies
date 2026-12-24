using MonoGame.Framework.Content.Pipeline.Builder;
using Study3.Content.Processors;
using Study3.ContentFramework.Models;

namespace Study3.Content;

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

        content.Include("Effects/SkinnedVertexColoredEffect.fx");

        content.Include("Fonts/Tahoma_14.spritefont");

        content.Include(
            "Models/man.glb",
            contentProcessor: new GlbModelProcessor { ReverseIndexWinding = true, SrgbColorCorrection = true }
        );

        content.Include(
            "Models/man_anims.glb",
            contentProcessor: new GlbAnimationSetProcessor
            {
                Animations =
                [
                    new() { Name = "idle", WrapMode = WrapMode.Loop },
                    new() { Name = "run_forward", WrapMode = WrapMode.Loop },
                ],
                AnimationLayerDefinitions =
                [
                    new(AnimationLayer.Base),
                ],
            }
        );
        return content;
    }
}
