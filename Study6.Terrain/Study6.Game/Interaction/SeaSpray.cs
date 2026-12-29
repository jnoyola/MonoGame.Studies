using Microsoft.Xna.Framework;
using Study6.Game.Terrain;

namespace Study6.Game.Interaction;

/// <summary>
/// Throws spray where the sea breaks near the camera: off crests in a wind, along breakers as they turn over, and
/// high up where one meets rock. Looks at a few places picked at random each step, so its cost is fixed.
/// </summary>
public sealed class SeaSpray(Puffs puffs)
{
    private const int Looks = 48;
    private const float Reach = 110f;
    private static readonly Color White = new(236, 243, 247);
    private XorShiftRandom _random = new(2);

    public void Update(TerrainScene scene, Vector3 eye)
    {
        var sea = scene.Sea;
        if (sea.Breakers < 0.7f && sea.Whitecaps < 0.2f || eye.Y > Reach)
            return;
        var wind = new Vector3(Sea.WindDirection.X, 0f, Sea.WindDirection.Y);
        for (int i = 0; i < Looks; ++i)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            var far = Reach * MathF.Sqrt(_random.NextSingle());
            float x = eye.X + MathF.Cos(angle) * far, z = eye.Z + MathF.Sin(angle) * far;
            var coast = scene.World.Map.CoastAt(x, z);
            if (coast.X < 0f)
                continue;
            // Half of them look at rock along the coast or at the nearest breaker; the rest where they fell.
            var kind = sea.Breakers > 0.7f && coast.X < 160f ? i % 4 : 3;
            if (kind < 2)
            {
                var to = kind == 0 ? 2.5f : sea.CrestNear(x, z, coast.X);
                if (to < 0f)
                    continue;
                x -= coast.Y * (coast.X - to);
                z -= coast.Z * (coast.X - to);
                coast = scene.World.Map.CoastAt(x, z);
            }
            var ground = scene.Ground.Sample(x, z);
            if (ground.Depth < 0.3f || MathF.Abs(ground.Water - WorldRecipe.SeaLevel) > 0.01f)
                continue;
            if (kind == 0)
            {
                // Deep right up to the land: nothing has slowed the wave down.
                var t = sea.Phase(x, z, coast.X);
                t -= MathF.Floor(t);
                if (ground.Depth > 1.1f && t is > 0.06f and < 0.13f)
                {
                    var high = MathF.Sqrt(sea.Breakers * MathF.Min(ground.Depth, 3f)) * (0.6f + 0.6f * _random.NextSingle());
                    var at = new Vector3(x - coast.Y, ground.Water + 0.5f, z - coast.Z);
                    var back = new Vector3(coast.Y, 0f, coast.Z) * 1.5f;
                    puffs.Burst(at, 9, White, 2.4f, 5.4f * high, 0.35f, 0.9f, 1.7f, 9f, 0.75f, back);
                    puffs.Burst(at, 3, White, 1.8f, 3f * high, 0.9f, 1.8f, 2.2f, 4f, 0.3f, back + wind);
                }
                continue;
            }
            var here = sea.At(x, z, ground.Depth, ground.Water, coast);
            var top = new Vector3(x, ground.Water + here.Height, z);
            if (here.Crashing > 0.6f)
            {
                var toShore = new Vector3(-coast.Y, 0f, -coast.Z);
                var lift = MathF.Sqrt(here.Crashing);
                // Thrown ahead a little faster than the wave runs.
                toShore *= MathF.Sqrt(coast.X + 0.6f) / 1.45f * 1.15f;
                top += toShore * 0.15f;
                // Drops off a small one; a high one also throws a mist, along its whole length.
                var big = MathF.Max(here.Crashing / 3f, 1f);
                var along = new Vector3(-coast.Z, 0f, coast.Y);
                for (int k = here.Crashing > 2.5f ? 3 : 1; k > 0; --k)
                {
                    var from = top + along * ((_random.NextSingle() - 0.5f) * here.Crashing * (k - 1) * 2f);
                    puffs.Burst(from, 9, White, 2.2f * lift, 2.8f * lift, 0.11f * big, 0.32f, 1.1f, 8f, 0.8f, toShore);
                    puffs.Burst(from, 2, White, 1.6f * lift, 1.8f * lift, 0.45f * big, 1.1f * big, 1.2f, 4f, big > 1.2f ? 0.2f : 0.3f, toShore);
                }
            }
            else if (here.Fold > 0.48f && sea.Whitecaps > 0.7f && here.Height > 1f)
            {
                puffs.Burst(top, 8, White, 2f, 3f, 0.13f, 0.4f, 1.1f, 7f, 0.7f, wind * 12f);
                puffs.Burst(top, 2, White, 1.6f, 1.6f, 0.5f, 1.6f, 1.4f, 2f, 0.25f, wind * 14f);
            }
        }
    }
}
