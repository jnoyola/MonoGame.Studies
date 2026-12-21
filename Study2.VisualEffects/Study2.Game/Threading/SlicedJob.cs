namespace Study2.Game.Threading;

/// <summary>
/// A job over a range of items (particles, strips), one slice of <see cref="SliceSize"/> per index, run on
/// <see cref="ParallelWorkers"/>. Each slice touches only its own items, so the result is the same on any
/// number of threads. Jobs are made once at load and reused: no per-frame allocation.
/// </summary>
public abstract class SlicedJob(int sliceSize) : ISlicedWork
{
    public int SliceSize { get; set; } = sliceSize;
    public int Count { get; private set; }

    public void RunSlice(int slice)
    {
        var start = slice * SliceSize;
        Run(start, Math.Min(start + SliceSize, Count));
    }

    protected abstract void Run(int start, int end);

    /// <summary>Runs the job over <paramref name="count"/> items in slices, on <paramref name="workers"/> (here, without), and waits for it.</summary>
    public void Run(ParallelWorkers? workers, int count)
    {
        Count = count;
        var slices = (count + SliceSize - 1) / SliceSize;
        if (workers is null)
        {
            for (int slice = 0; slice < slices; ++slice)
                RunSlice(slice);
            return;
        }
        workers.Run(this, slices);
    }
}
