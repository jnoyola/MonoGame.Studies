using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

public readonly struct FloatCurve
{
    public readonly struct Key(float t, float v)
    {
        public readonly float T = t;
        public readonly float V = v;
    }

    public FloatCurve(float v0)
    {
        Count = 1;
        V0 = v0;
    }

    public FloatCurve(float v0, float v3)
    {
        Count = 2;
        V0 = v0;
        V3 = v3;
    }

    public FloatCurve(float v0, Key k1, float v3)
    {
        Count = 3;
        V0 = v0;
        K1 = k1;
        V3 = v3;
    }

    public FloatCurve(float v0, Key k1, Key k2, float v3)
    {
        Count = 4;
        V0 = v0;
        K1 = k1;
        K2 = k2;
        V3 = v3;
    }

    public int Count { get; }
    public float V0 { get; }
    public Key K1 { get; }
    public Key K2 { get; }
    public float V3 { get; }

    public static implicit operator FloatCurve(float v) => new(v);

    public float Evaluate(float t)
    {
        return Count switch
        {
            1 => V0,
            2 => MathHelper.Lerp(V0, V3, t),
            3 => t <= K1.T
                ? MathHelper.Lerp(V0, K1.V, t / K1.T)
                : MathHelper.Lerp(K1.V, V3, (t - K1.T) / (1.0f - K1.T)),
            4 => t <= K1.T
                ? MathHelper.Lerp(V0, K1.V, t / K1.T)
                : t <= K2.T
                    ? MathHelper.Lerp(K1.V, K2.V, (t - K1.T) / (K2.T - K1.T))
                    : MathHelper.Lerp(K2.V, V3, (t - K2.T) / (1.0f - K2.T)),
            _ => default,
        };
    }
}

public readonly struct ColorCurve
{
    public readonly struct Key(float t, Color v)
    {
        public readonly float T = t;
        public readonly Color V = v;
    }

    public ColorCurve(Color v0)
    {
        Count = 1;
        V0 = v0;
    }

    public ColorCurve(Color v0, Color v3)
    {
        Count = 2;
        V0 = v0;
        V3 = v3;
    }

    public ColorCurve(Color v0, Key k1, Color v3)
    {
        Count = 3;
        V0 = v0;
        K1 = k1;
        V3 = v3;
    }

    public ColorCurve(Color v0, Key k1, Key k2, Color v3)
    {
        Count = 4;
        V0 = v0;
        K1 = k1;
        K2 = k2;
        V3 = v3;
    }

    public int Count { get; }
    public Color V0 { get; }
    public Key K1 { get; }
    public Key K2 { get; }
    public Color V3 { get; }

    public static implicit operator ColorCurve(Color v) => new(v);

    public Color Evaluate(float t)
    {
        return Count switch
        {
            1 => V0,
            2 => Color.Lerp(V0, V3, t),
            3 => t <= K1.T
                ? Color.Lerp(V0, K1.V, t / K1.T)
                : Color.Lerp(K1.V, V3, (t - K1.T) / (1.0f - K1.T)),
            4 => t <= K1.T
                ? Color.Lerp(V0, K1.V, t / K1.T)
                : t <= K2.T
                    ? Color.Lerp(K1.V, K2.V, (t - K1.T) / (K2.T - K1.T))
                    : Color.Lerp(K2.V, V3, (t - K2.T) / (1.0f - K2.T)),
            _ => default,
        };
    }
}

public readonly struct Vector2Curve
{
    public readonly struct Key(float t, Vector2 v)
    {
        public readonly float T = t;
        public readonly Vector2 V = v;
    }

    public Vector2Curve(Vector2 v0)
    {
        Count = 1;
        V0 = v0;
    }

    public Vector2Curve(Vector2 v0, Vector2 v3)
    {
        Count = 2;
        V0 = v0;
        V3 = v3;
    }

    public Vector2Curve(Vector2 v0, Key k1, Vector2 v3)
    {
        Count = 3;
        V0 = v0;
        K1 = k1;
        V3 = v3;
    }

    public Vector2Curve(Vector2 v0, Key k1, Key k2, Vector2 v3)
    {
        Count = 4;
        V0 = v0;
        K1 = k1;
        K2 = k2;
        V3 = v3;
    }

    public int Count { get; }
    public Vector2 V0 { get; }
    public Key K1 { get; }
    public Key K2 { get; }
    public Vector2 V3 { get; }

    public static implicit operator Vector2Curve(Vector2 v) => new(v);

    public Vector2 Evaluate(float t)
    {
        return Count switch
        {
            1 => V0,
            2 => Vector2.Lerp(V0, V3, t),
            3 => t <= K1.T
                ? Vector2.Lerp(V0, K1.V, t / K1.T)
                : Vector2.Lerp(K1.V, V3, (t - K1.T) / (1.0f - K1.T)),
            4 => t <= K1.T
                ? Vector2.Lerp(V0, K1.V, t / K1.T)
                : t <= K2.T
                    ? Vector2.Lerp(K1.V, K2.V, (t - K1.T) / (K2.T - K1.T))
                    : Vector2.Lerp(K2.V, V3, (t - K2.T) / (1.0f - K2.T)),
            _ => default,
        };
    }
}
