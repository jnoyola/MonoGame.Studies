using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Serialization.Compiler;
using Study5.Game.Combat;

namespace Study5.Content.Writers;

[ContentTypeWriter]
public class WeaponPathsWriter : ContentTypeWriter<WeaponPaths>
{
    public override string GetRuntimeReader(TargetPlatform targetPlatform) =>
        typeof(WeaponPathsReader).AssemblyQualifiedName ?? throw new Exception("Failed to find WeaponPathsReader.");

    protected override void Write(ContentWriter output, WeaponPaths value)
    {
        output.Write(value.ByMove.Count);
        foreach (var (id, path) in value.ByMove)
        {
            output.Write(id);
            output.Write(path.Length);
            foreach (ref readonly var key in path.AsSpan())
            {
                output.Write(key.Time);
                output.Write((byte)key.Ease);
                Write(output, in key.Pose);
            }
        }
    }

    private static void Write(ContentWriter output, in WeaponPose pose)
    {
        output.Write(pose.Hand);
        output.Write(pose.Blade);
        output.Write(pose.OffHand);
        output.Write(pose.Grip);
        output.Write(pose.Twist);
        output.Write(pose.Lean);
        output.Write(pose.Roll);
        output.Write(pose.Drop);
        output.Write(pose.Spin);
        output.Write(pose.Shift);
        output.Write(pose.LeftFoot);
        output.Write(pose.RightFoot);
    }
}
