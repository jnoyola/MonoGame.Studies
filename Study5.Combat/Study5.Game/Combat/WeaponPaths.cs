using Microsoft.Xna.Framework.Content;

namespace Study5.Game.Combat;

/// <summary>
/// The weapon paths the content build worked out from the character's clips and arms, by move ID. Loads
/// without a graphics device, so a fight without a picture sweeps the same paths as one with.
/// </summary>
public sealed class WeaponPaths(IReadOnlyDictionary<string, PoseKey[]> byMove)
{
    public const string Asset = "Combat/weapon_paths";

    public IReadOnlyDictionary<string, PoseKey[]> ByMove => byMove;

    /// <summary>Gives each move its path.</summary>
    public void Apply()
    {
        foreach (var (id, path) in byMove)
            MoveLibrary.Moves[id].Path = path;
    }
}

/// <summary>Reads what the content project's WeaponPathsWriter wrote.</summary>
public sealed class WeaponPathsReader : ContentTypeReader<WeaponPaths>
{
    protected override WeaponPaths Read(ContentReader input, WeaponPaths existingInstance)
    {
        var moves = new Dictionary<string, PoseKey[]>(StringComparer.Ordinal);
        for (int left = input.ReadInt32(); left > 0; --left)
        {
            var id = input.ReadString();
            var path = new PoseKey[input.ReadInt32()];
            for (int i = 0; i < path.Length; ++i)
            {
                var time = input.ReadSingle();
                var ease = (Ease)input.ReadByte();
                path[i] = new PoseKey(time, ReadPose(input), ease);
            }
            moves.Add(id, path);
        }
        return new WeaponPaths(moves);
    }

    private static WeaponPose ReadPose(ContentReader input) => new()
    {
        Hand = input.ReadVector3(),
        Blade = input.ReadVector3(),
        OffHand = input.ReadVector3(),
        Grip = input.ReadSingle(),
        Twist = input.ReadSingle(),
        Lean = input.ReadSingle(),
        Roll = input.ReadSingle(),
        Drop = input.ReadSingle(),
        Spin = input.ReadSingle(),
        Shift = input.ReadVector2(),
        LeftFoot = input.ReadVector2(),
        RightFoot = input.ReadVector2(),
    };
}
