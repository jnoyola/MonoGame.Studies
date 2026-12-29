using System.Collections.Concurrent;

namespace Study6.Game.Threading;

/// <summary>Work done on a background thread, then finished on the game thread (uploading what it built).</summary>
public interface IBackgroundJob
{
    void Run();
}

/// <summary>
/// Persistent low-priority threads that take jobs in order, for work that may span frames: building
/// terrain and foliage as the camera moves. Callers keep few jobs in flight and pick the most urgent each
/// frame, so a turn of the camera is never stuck behind old requests.
/// </summary>
public sealed class JobQueue : IDisposable
{
    private readonly ConcurrentQueue<IBackgroundJob> _waiting = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly Thread[] _threads;
    private volatile bool _disposed;
    private volatile Exception? _failure;
    private int _active;

    /// <summary>Jobs waiting or running.</summary>
    public int Pending => Volatile.Read(ref _active);

    public JobQueue()
    {
        // Leaves a core each for the game and the driver.
        _threads = new Thread[Math.Max(1, Environment.ProcessorCount - 2)];
        for (int i = 0; i < _threads.Length; ++i)
        {
            _threads[i] = new Thread(Loop) { IsBackground = true, Name = $"Terrain{i}", Priority = ThreadPriority.BelowNormal };
            _threads[i].Start();
        }
    }

    public void Add(IBackgroundJob job)
    {
        if (_failure is { } failure)
            throw new InvalidOperationException("A background job failed.", failure);
        Interlocked.Increment(ref _active);
        _waiting.Enqueue(job);
        _signal.Release();
    }

    /// <summary>Waits for every job, for a loading screen or a run that must repeat exactly.</summary>
    public void Wait()
    {
        var spin = new SpinWait();
        while (Pending > 0)
            spin.SpinOnce();
        if (_failure is { } failure)
            throw new InvalidOperationException("A background job failed.", failure);
    }

    private void Loop()
    {
        while (true)
        {
            _signal.Wait();
            if (_disposed)
                return;
            if (!_waiting.TryDequeue(out var job))
                continue;
            try
            {
                job.Run();
            }
            catch (Exception exception)
            {
                _failure = exception;   // surfaces on the game thread
            }
            Interlocked.Decrement(ref _active);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _signal.Release(_threads.Length);
        foreach (var thread in _threads)
            thread.Join();
        _signal.Dispose();
    }
}
