using MonoGame.Framework.Content.Pipeline.Builder;

namespace Study6.Content;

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

        content.Include("Effects/Terrain.fx");
        content.Include("Effects/MapWrite.fx");
        content.Include("Effects/Water.fx");
        content.Include("Effects/Sky.fx");
        content.Include("Effects/Lens.fx");
        content.Include("Effects/Foliage.fx");
        content.Include("Effects/Puffs.fx");

        content.Include("Fonts/Tahoma_14.spritefont");
        return content;
    }
}
