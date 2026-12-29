using Microsoft.Xna.Framework;
using Study6.ContentFramework.Math;

namespace Study6.ContentFramework.Models;

public struct Bone
{
    public required string Name;
    public required int ParentIndex;
    public required Transform LocalTransform;
    public required Matrix InverseBindMatrix;
}
