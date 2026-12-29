using Microsoft.Xna.Framework;

namespace Study5.Game.Presentation;

/// <summary>Where a weapon has just been, sampled from its simulated path: the ribbon behind a swing.</summary>
public sealed class WeaponTrail
{
    public const int Capacity = 72;
    public struct Point
    {
        public Vector3 Inner, Outer;
        public float Age;
        /// <summary>A new swing: not joined to the point before.</summary>
        public bool Starts;
    }

    public readonly Point[] Points = new Point[Capacity];
    public int Count;
    private bool _open;

    public void Clear()
    {
        Count = 0;
        _open = false;
    }

    public void Add(Vector3 inner, Vector3 outer)
    {
        if (Count == Capacity)
        {
            Array.Copy(Points, 1, Points, 0, Capacity - 1);
            --Count;
        }
        Points[Count++] = new Point { Inner = inner, Outer = outer, Starts = !_open };
        _open = true;
    }

    /// <summary>Ends the ribbon; the next point starts another.</summary>
    public void Break() => _open = false;

    public void Update(float dt, float life)
    {
        var kept = 0;
        for (int i = 0; i < Count; ++i)
        {
            Points[i].Age += dt;
            if (Points[i].Age < life)
                Points[kept++] = Points[i];
        }
        Count = kept;
        if (Count > 0)
            Points[0].Starts = true;
    }
}
