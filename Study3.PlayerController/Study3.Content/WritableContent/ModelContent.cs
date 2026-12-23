using Study3.ContentFramework.Models;

namespace Study3.Content.WritableContent;

/// <summary>
/// An intermediate data structure to store writable pipeline content for <see cref="Model"/>.
/// </summary>
public class WritableModel(IReadOnlyList<WritableMesh> meshes, IReadOnlyList<Bone> bones, AnimationSet? animations)
{
    public IReadOnlyList<WritableMesh> Meshes => meshes;
    public IReadOnlyList<Bone> Bones => bones;
    public AnimationSet? Animations => animations;
}
