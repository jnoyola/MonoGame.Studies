using MonoGame.Framework.Content.Pipeline.Builder;

namespace Study2.Content;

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

        content.Include("Effects/Particle.fx");
        content.Include("Effects/FireBillboardEffect2.fx");
        content.Include("Effects/Ground.fx");
        content.Include("Effects/LitModel.fx");
        content.Include("Effects/PostProcess.fx");
        content.Include("Effects/MeshParticle.fx");
        content.Include("Effects/DataWrite.fx");
        content.Include("Effects/LightingVolume.fx");
        content.Include("Effects/DeferredLighting.fx");

        content.Include("Masks/fireball_mask.png");
        content.Include("Masks/campfire_mask.png");
        content.Include("Masks/smoke_masks.png");
        content.Include("Masks/ripple_mask.png");
        content.Include("Masks/shock_mask.png");
        content.Include("Masks/crack_mask.png");
        content.Include("Masks/scorch_mask.png");
        content.Include("Masks/toon_scorch_mask.png");
        content.Include("Masks/frost_mask.png");

        content.Include("Models/campfire_logs.fbx");
        content.Include("Models/rocks.fbx");
        content.Include("Models/ice.fbx");

        return content;
    }
}
