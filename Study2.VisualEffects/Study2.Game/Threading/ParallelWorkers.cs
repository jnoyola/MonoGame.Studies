using System.Diagnostics;

namespace Study2.Game.Threading;

/// <summary>Work split into numbered slices that can run on any thread, in any order, each exactly once.</summary>
public interface ISlicedWork
{
    void RunSlice(int slice);
}

/// <summary>
/// A parallel-for over persistent worker threads, for short bursts of per-frame work (particle simulation,
/// vertex building). One run at a time, from one thread (the game thread), which also takes slices while it
/// waits. Slices are handed out from one counter, so the split is the same on any number of threads.
/// Idle workers spin for a moment before they sleep, so work that follows soon after (the next job in the
/// frame) starts without waking them; a burst after a longer gap wakes the sleepers. This is the shape of
/// Unity's job system (workers spin before sleeping on a semaphore; JobHandle.Complete runs jobs on the
/// waiting thread) and of Unreal's task graph (the waiting thread helps). Nothing is allocated per run.
/// </summary>
public sealed class ParallelWorkers : IDisposable
{
    // How long an idle worker spins before it sleeps: long enough to bridge the gaps between one frame's jobs.
    private static readonly long SpinTicks = Stopwatch.Frequency / 2000;   // 0.5 ms

    private readonly Thread[] _threads;
    private readonly SemaphoreSlim[] _wake;
    private readonly int[] _sleeping;
    private volatile bool _disposed;

    // The current run: its work and slice count, then its state: the run's number (high 32 bits) and the
    // next slice to hand out (low 32 bits). Claiming a slice checks the run number, so a worker still
    // finishing one run can never take a slice of the next.
    private ISlicedWork? _work;
    private int _slices;
    private long _state;
    private int _done;

    /// <summary>Threads that run slices, counting the calling thread.</summary>
    public int ThreadCount => _threads.Length + 1;

    /// <param name="workerCount">Worker threads besides the caller; by default one per other hardware thread.</param>
    public ParallelWorkers(int workerCount = -1, string name = "Worker")
    {
        if (workerCount < 0)
            workerCount = Math.Max(0, Environment.ProcessorCount - 1);
        _threads = new Thread[workerCount];
        _wake = new SemaphoreSlim[workerCount];
        _sleeping = new int[workerCount];
        for (int i = 0; i < workerCount; ++i)
        {
            _wake[i] = new SemaphoreSlim(0);
            var index = i;
            _threads[i] = new Thread(() => WorkerLoop(index)) { IsBackground = true, Name = $"{name}{i}" };
            _threads[i].Start();
        }
    }

    /// <summary>Runs slices [0, <paramref name="slices"/>) of <paramref name="work"/> across the threads and waits for all of them.</summary>
    public void Run(ISlicedWork work, int slices)
    {
        if (slices <= 0)
            return;
        if (slices == 1 || _threads.Length == 0)
        {
            for (int slice = 0; slice < slices; ++slice)
                work.RunSlice(slice);
            return;
        }

        _work = work;
        _slices = slices;
        Volatile.Write(ref _done, 0);
        var run = (Volatile.Read(ref _state) >> 32) + 1;
        Volatile.Write(ref _state, run << 32);   // publishes the run (after its work and count)
        for (int i = 0; i < _threads.Length; ++i)
        {
            if (Interlocked.Exchange(ref _sleeping[i], 0) == 1)
                _wake[i].Release();
        }

        RunSlices(run, work, slices);
        var spin = new SpinWait();
        while (Volatile.Read(ref _done) < slices)
            spin.SpinOnce(sleep1Threshold: -1);   // never Sleep(1): the rest is moments away
        _work = null;
    }

    private void RunSlices(long run, ISlicedWork work, int slices)
    {
        while (true)
        {
            var state = Volatile.Read(ref _state);
            if (state >> 32 != run)
                return;
            var slice = (int)(state & 0xFFFFFFFF);
            if (slice >= slices)
                return;
            if (Interlocked.CompareExchange(ref _state, state + 1, state) != state)
                continue;
            work.RunSlice(slice);
            Interlocked.Increment(ref _done);
        }
    }

    private void WorkerLoop(int index)
    {
        long seen = 0;
        while (!_disposed)
        {
            // Wait for a new run: spin a while, then sleep until woken.
            var spinStart = Stopwatch.GetTimestamp();
            var spin = new SpinWait();
            long run;
            while ((run = Volatile.Read(ref _state) >> 32) == seen && !_disposed)
            {
                if (Stopwatch.GetTimestamp() - spinStart < SpinTicks)
                {
                    spin.SpinOnce(sleep1Threshold: -1);
                    continue;
                }
                // A full fence (not a volatile write), so this flag is set before the run number is read
                // again; with the caller's publish-then-check below, one side always sees the other.
                Interlocked.Exchange(ref _sleeping[index], 1);
                if (Volatile.Read(ref _state) >> 32 != seen || _disposed)
                {
                    // A run arrived while going to sleep: take back the flag, unless the caller already did
                    // (then a wake is on its way, and the next sleep returns at once: harmless).
                    Interlocked.Exchange(ref _sleeping[index], 0);
                    continue;
                }
                _wake[index].Wait();
                spinStart = Stopwatch.GetTimestamp();
            }
            if (_disposed)
                return;
            seen = run;
            var work = _work;
            var slices = _slices;
            if (work != null)
                RunSlices(run, work, slices);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        for (int i = 0; i < _threads.Length; ++i)
            _wake[i].Release();
        foreach (var thread in _threads)
            thread.Join();
        foreach (var wake in _wake)
            wake.Dispose();
    }
}
