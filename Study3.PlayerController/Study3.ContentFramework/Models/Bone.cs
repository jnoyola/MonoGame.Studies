using Microsoft.Xna.Framework;
using Study3.ContentFramework.Math;

namespace Study3.ContentFramework.Models;

public struct Bone
{
    public required string Name;
    public required int ParentIndex;
    public required Transform LocalTransform;
    public required Matrix InverseBindMatrix;
}
