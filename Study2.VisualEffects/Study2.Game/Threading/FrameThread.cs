using System.Runtime.ExceptionServices;

namespace Study2.Game.Threading;

/// <summary>
/// A dedicated thread that runs one piece of work per frame, started and waited on by another thread: the
/// game thread of a game-thread / render-thread split. The render thread starts frame N's simulation, draws
/// frame N - 1 meanwhile, then waits for frame N before starting N + 1, so the two overlap by one frame
/// (Unreal's game and render threads, a frame apart; Unity's main and render threads). An exception on
/// this thread is rethrown by the next <see cref="Wait"/>. Nothing is allocated per frame.
/// </summary>
public sealed class FrameThread : IDisposable
{
    private readonly Thread _thread;
    private readonly Action _work;
    private readonly SemaphoreSlim _start = new(0);
    private readonly SemaphoreSlim _done = new(0);
    private ExceptionDispatchInfo? _error;
    private bool _running;
    private volatile bool _disposed;

    public FrameThread(Action work, string name)
    {
        _work = work;
        _thread = new Thread(Loop) { IsBackground = true, Name = name };
        _thread.Start();
    }

    /// <summary>Whether work was started and not yet waited for.</summary>
    public bool Running => _running;

    /// <summary>Starts one run of the work. The last run must have been waited for.</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_running)
            throw new InvalidOperationException("The last run hasn't been waited for.");
        _running = true;
        _start.Release();
    }

    /// <summary>Waits for the run started last, if any, and rethrows its exception.</summary>
    public void Wait()
    {
        if (!_running)
            return;
        _done.Wait();
        _running = false;
        if (_error is { } error)
        {
            _error = null;
            error.Throw();
        }
    }

    private void Loop()
    {
        while (true)
        {
            _start.Wait();
            if (_disposed)
                return;
            try
            {
                _work();
            }
            catch (Exception e)
            {
                _error = ExceptionDispatchInfo.Capture(e);
            }
            _done.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        if (_running)
        {
            _done.Wait();   // let the run finish; its exception no longer matters
            _running = false;
        }
        _disposed = true;
        _start.Release();
        _thread.Join();
        _start.Dispose();
        _done.Dispose();
    }
}
