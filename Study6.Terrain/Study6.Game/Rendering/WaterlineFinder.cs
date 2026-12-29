using Microsoft.Xna.Framework;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>The water the camera is in or at, if any.</summary>
public struct CameraWater
{
    /// <summary>Close enough to the surface, or under it, for the lens to be wet.</summary>
    public bool Near;
    /// <summary>Height of the surface, waves and all, and how it leans.</summary>
    public float Level;
    public Vector2 Lean;
}

/// <summary>Finds the water at the camera, by the same waves that are drawn, for the lens to show as much of it as is there.</summary>
public sealed class WaterlineFinder(TerrainScene scene)
{
    // Seconds left under a wave that folded, how far over the eye it was and how it leaned.
    private float _covered;
    private Vector2 _coveredBy;

    public CameraWater Find(Vector3 eye, float dt)
    {
        _covered -= dt;
        var landscape = scene.Landscape;
        var over = 1f + scene.Sea.Highest;
        var half = landscape.Size * 0.5f;
        if (MathF.Abs(eye.X) >= half || MathF.Abs(eye.Z) >= half)
            return new CameraWater { Near = eye.Y < WorldRecipe.SeaLevel + over, Level = WorldRecipe.SeaLevel };
        foreach (var node in landscape.Active)
        {
            if (eye.X < node.X || eye.Z < node.Z || eye.X >= node.X + node.Size || eye.Z >= node.Z + node.Size)
                continue;
            // The node's highest water rules most frames out for nothing.
            if (!node.HasWater || eye.Y > node.WaterLevel + over)
                return default;
            var here = scene.Ground.Sample(eye.X, eye.Z);
            var level = scene.WaterHeight(eye.X, eye.Z, in here, out var lean);
            if (here.Depth > 0f && MathF.Abs(here.Water - WorldRecipe.SeaLevel) < 0.01f)
                UnderBreaker(eye, ref level, ref lean);
            return new CameraWater { Near = here.Depth > 0f && eye.Y < level + 0.5f, Level = level, Lean = lean };
        }
        return default;
    }

    /// <summary>
    /// Where a breaker folds over, a plumb line meets the sea three times: the lip, its underside and the water below.
    /// The eye is in water if an odd number of them are above it. Follows the water from the shore outward to find
    /// them all, and takes the one that matters.
    /// </summary>
    private void UnderBreaker(Vector3 eye, ref float level, ref Vector2 lean)
    {
        var coast = scene.World.Map.CoastAt(eye.X, eye.Z);
        var sea = scene.Sea;
        var tall = sea.Breakers;
        if (tall < 0.3f || coast.X <= 0f || coast.X > 70f + tall * 22f)
            return;
        var shore = new Vector2(coast.Y, coast.Z);
        var step = MathF.Max(tall * 0.07f, 0.15f);
        // A wall of water reaches the lens a little before the eye, so walls are looked for that much sooner.
        var ahead = tall * 0.09f;
        int above = 0, met = 0;
        float nextAbove = float.MaxValue, nextBelow = float.MinValue, leanAbove = 0f, leanBelow = 0f;
        float lastX = 0f, lastHeight = 0f;
        // The open sea's own waves carry water both ways, breakers only in.
        var reach = 3f + sea.Highest * 0.25f;
        var count = (int)((reach * 2f + tall * 1.2f) / step);
        for (int i = 0; i <= count; ++i)
        {
            var d = i * step - reach;
            float x = eye.X + shore.X * d, z = eye.Z + shore.Y * d;
            var moved = sea.Moved(x, z, scene.Ground.Sample(x, z).Depth, scene.World.Map.CoastAt(x, z));
            var at = d + moved.X * shore.X + moved.Z * shore.Y - ahead;
            var height = WorldRecipe.SeaLevel + moved.Y;
            if (i > 0 && lastX < 0f != at < 0f)
            {
                ++met;
                var surface = MathHelper.Lerp(lastHeight, height, lastX / (lastX - at));
                var slope = Math.Clamp((height - lastHeight) / (at - lastX), -2f, 2f);
                if (MathF.Abs(slope) < 1f)
                    surface -= slope * ahead;       // not a wall: its height here
                if (surface > eye.Y)
                {
                    ++above;
                    if (surface < nextAbove)
                        (nextAbove, leanAbove) = (surface, slope);
                }
                else if (surface > nextBelow)
                    (nextBelow, leanBelow) = (surface, slope);
            }
            (lastX, lastHeight) = (at, height);
        }
        var inWater = above % 2 == 1;
        // In the instant it folds the count can flicker: once it has the eye, it keeps it for a moment.
        if (inWater && met > 1)
            (_covered, _coveredBy) = (0.1f, new Vector2(nextAbove - eye.Y, leanAbove));
        else if (!inWater && _covered > 0f)
            (inWater, nextAbove, leanAbove) = (true, eye.Y + _coveredBy.X, _coveredBy.Y);
        if (inWater ? nextAbove == float.MaxValue : nextBelow == float.MinValue)
            return;
        level = inWater ? nextAbove : nextBelow;
        lean += shore * ((inWater ? leanAbove : leanBelow) - Vector2.Dot(lean, shore));
    }
}
