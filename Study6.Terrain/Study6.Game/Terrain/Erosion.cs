namespace Study6.Game.Terrain;

/// <summary>
/// Shapes a coarse height grid the way rivers do. Each pass routes water downhill, gathers the area each
/// cell drains, and cuts every cell toward its outlet in proportion to that area (the stream power law of
/// geomorphology, solved implicitly in one sweep: Braun and Willett 2013; used for terrain synthesis by
/// Cordonnier et al., "Large Scale Terrain Generation from Tectonic Uplift and Fluvial Erosion", 2016).
/// A few dozen passes give branching valleys and ridges that noise alone never does, with every valley
/// draining to the sea, and leave behind the flow map that rivers, wetness and vegetation use.
/// </summary>
public sealed class Erosion
{
    private static readonly int[] StepX = [-1, 0, 1, -1, 1, -1, 0, 1];
    private static readonly int[] StepY = [-1, -1, -1, 0, 0, 1, 1, 1];

    private readonly int _size;
    private readonly float _cell;
    // A binary heap of (height, cell) for the flood, as two arrays.
    private readonly float[] _heapKey;
    private readonly int[] _heapCell;
    private int _heapCount;
    private readonly bool[] _seen;

    /// <summary>Heights with every hollow filled to its outlet: where it's above the ground, a lake would stand.</summary>
    public readonly float[] Filled;
    /// <summary>The cell each cell's water runs to; itself at the sea and the map's edge.</summary>
    public readonly int[] Receiver;
    /// <summary>Ground area draining through each cell, square metres.</summary>
    public readonly float[] Area;
    /// <summary>Cells from the sea upward: every cell comes after its receiver.</summary>
    public readonly int[] Order;

    public Erosion(int size, float cell)
    {
        _size = size;
        _cell = cell;
        var count = size * size;
        _heapKey = new float[count + 1];
        _heapCell = new int[count + 1];
        _seen = new bool[count];
        Filled = new float[count];
        Receiver = new int[count];
        Area = new float[count];
        Order = new int[count];
    }

    /// <summary>
    /// Routes water over the surface: Barnes, Lehman and Mulla's Priority-Flood (2014), which grows inland
    /// from the sea, lowest cell first, so water in a hollow finds the way out over its lowest rim.
    /// </summary>
    public void Route(float[] height, float seaLevel)
    {
        const float epsilon = 1e-3f;
        Array.Clear(_seen);
        _heapCount = 0;
        for (int y = 0; y < _size; ++y)
        {
            for (int x = 0; x < _size; ++x)
            {
                var i = y * _size + x;
                if (x != 0 && y != 0 && x != _size - 1 && y != _size - 1 && height[i] > seaLevel)
                    continue;
                _seen[i] = true;
                Filled[i] = height[i];
                Receiver[i] = i;
                Push(height[i], i);
            }
        }
        var ordered = 0;
        while (_heapCount > 0)
        {
            var i = Pop();
            Order[ordered++] = i;
            int cx = i % _size, cy = i / _size;
            for (int k = 0; k < 8; ++k)
            {
                int x = cx + StepX[k], y = cy + StepY[k];
                if (x < 0 || y < 0 || x >= _size || y >= _size)
                    continue;
                var j = y * _size + x;
                if (_seen[j])
                    continue;
                _seen[j] = true;
                Filled[j] = MathF.Max(height[j], Filled[i] + epsilon);
                Receiver[j] = i;
                Push(Filled[j], j);
            }
        }

        // Out of hollows, water takes the steepest way down.
        for (int y = 1; y < _size - 1; ++y)
        {
            for (int x = 1; x < _size - 1; ++x)
            {
                var i = y * _size + x;
                if (Receiver[i] == i)
                    continue;
                var steepest = 0f;
                for (int k = 0; k < 8; ++k)
                {
                    var j = (y + StepY[k]) * _size + x + StepX[k];
                    var slope = (Filled[i] - Filled[j]) * ((k is 0 or 2 or 5 or 7) ? 0.70710678f : 1f);
                    if (slope > steepest)
                    {
                        steepest = slope;
                        Receiver[i] = j;
                    }
                }
            }
        }

        Array.Fill(Area, _cell * _cell);
        for (int n = Order.Length - 1; n >= 0; --n)
        {
            var i = Order[n];
            if (Receiver[i] != i)
                Area[Receiver[i]] += Area[i];
        }
    }

    /// <summary>
    /// Raises the land by <paramref name="uplift"/> and cuts it back, <paramref name="passes"/> times along
    /// the current routes. <paramref name="strength"/> is the stream power constant; slopes steeper than
    /// <paramref name="talus"/> (rise over run) collapse.
    /// </summary>
    public void Carve(float[] height, float[] uplift, float strength, float talus, int passes)
    {
        for (int pass = 0; pass < passes; ++pass)
        {
            for (int n = 0; n < Order.Length; ++n)
            {
                var i = Order[n];
                var r = Receiver[i];
                if (r == i)
                    continue;
                var step = i - r;
                var distance = (step == 1 || step == -1 || step == _size || step == -_size) ? _cell : _cell * 1.41421356f;
                var power = strength * MathF.Sqrt(Area[i]) / distance;   // the usual exponent, m = 0.5
                var h = (height[i] + uplift[i] + power * height[r]) / (1f + power);
                height[i] = MathF.Min(h, height[r] + talus * distance);
            }
        }
    }

    /// <summary>
    /// Softens the ground as creeping soil does, and more where much water passes: rivers fill their valley
    /// floors with sediment, which turns the cut V into ground one can walk and build on.
    /// </summary>
    public void Settle(float[] height, float seaLevel, float creep, float deposit, int passes)
    {
        var next = Filled;   // spare until the next Route
        for (int pass = 0; pass < passes; ++pass)
        {
            Array.Copy(height, next, height.Length);
            for (int y = 1; y < _size - 1; ++y)
            {
                for (int x = 1; x < _size - 1; ++x)
                {
                    var i = y * _size + x;
                    if (height[i] <= seaLevel)
                        continue;
                    var mean = (height[i - 1] + height[i + 1] + height[i - _size] + height[i + _size]) * 0.25f;
                    var amount = Math.Clamp(creep + deposit * MathF.Log2(Area[i] / (_cell * _cell)) * 0.1f, 0f, 0.9f);
                    next[i] = height[i] + (mean - height[i]) * amount;
                }
            }
            Array.Copy(next, height, height.Length);
        }
    }

    private void Push(float key, int cell)
    {
        var i = ++_heapCount;
        while (i > 1 && _heapKey[i >> 1] > key)
        {
            _heapKey[i] = _heapKey[i >> 1];
            _heapCell[i] = _heapCell[i >> 1];
            i >>= 1;
        }
        _heapKey[i] = key;
        _heapCell[i] = cell;
    }

    private int Pop()
    {
        var top = _heapCell[1];
        var key = _heapKey[_heapCount];
        var cell = _heapCell[_heapCount--];
        var i = 1;
        while (true)
        {
            var child = i * 2;
            if (child > _heapCount)
                break;
            if (child < _heapCount && _heapKey[child + 1] < _heapKey[child])
                ++child;
            if (_heapKey[child] >= key)
                break;
            _heapKey[i] = _heapKey[child];
            _heapCell[i] = _heapCell[child];
            i = child;
        }
        _heapKey[i] = key;
        _heapCell[i] = cell;
        return top;
    }
}
