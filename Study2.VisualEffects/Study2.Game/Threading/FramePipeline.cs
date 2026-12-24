namespace Study2.Game.Threading;

/// <summary>
/// The game thread and the render thread, a frame apart. Each frame's simulation and the preparation of
/// everything its drawing needs go into one packet while the render thread (the caller, MonoGame's main
/// thread) draws the frame before from the other; then the two swap. So the frame costs the longer of the
/// two threads rather than their sum, one frame later on screen. The simulation itself is single-copy and
/// owned by the game thread: the render thread changes it only between <see cref="Sync"/> and
/// <see cref="Run"/>, while the game thread is idle. Two packets, made once: nothing is allocated per frame.
/// <para>
/// The game thread is a setting (<see cref="UseGameThread"/>), as engines make it one (Unreal's
/// <c>-onethread</c>, Unity's Multithreaded Rendering player setting, Godot's rendering thread model). Off,
/// each frame is simulated, prepared and drawn in turn on the caller's thread, through the same packets: the
/// same image, one frame sooner, at the cost of the two threads' sum. It is off by default (as Godot's is):
/// a game opts in once it is bound by the CPU and can afford the frame of latency, so no game gets latency
/// or concurrency it didn't choose. Verify changes to drawing in both modes, so the threaded path can't
/// quietly break while it's off.
/// </para>
/// <para>
/// Use it where the frame is bound by the CPU and both halves have real work: busy scenes, many effects (at
/// 1000 effects it took the frame from 14.9 to 11.5 ms at 720p). Turn it off where the added frame of
/// latency matters more than throughput (fighting, rhythm and competitive games, VR, unless the camera and
/// input are re-read late), where the scene is light enough that overlap saves nothing (the showcase alone
/// costs about 1.3 ms), where the GPU is the limit (the gain shrank to 5% at 4K while the latency stayed),
/// on machines with few cores (the particle workers already use every core), on platforms without threads,
/// and when debugging, to step a frame on one thread. Whichever it is, drawing reads only the packet.
/// </para>
/// </summary>
public sealed class FramePipeline<TPacket> : IDisposable where TPacket : class
{
    private readonly FrameThread _thread;
    private readonly Action _work;
    private bool _prepared;   // whether the packet in preparation holds a finished frame

    /// <param name="work">One frame's simulation and preparation into <see cref="Preparing"/>.</param>
    public FramePipeline(TPacket first, TPacket second, Action work, string threadName)
    {
        Preparing = first;
        Drawn = second;
        _work = work;
        _thread = new FrameThread(work, threadName);
    }

    /// <summary>The packet being simulated and prepared: the game thread's.</summary>
    public TPacket Preparing { get; private set; }

    /// <summary>The packet being drawn: the render thread's.</summary>
    public TPacket Drawn { get; private set; }

    /// <summary>
    /// Whether the work runs on the game thread, a frame ahead of drawing, or in turn with it on the caller's
    /// thread; see the class summary for when to use which. Off by default. Change it between
    /// <see cref="Sync"/> and <see cref="Run"/> only.
    /// </summary>
    public bool UseGameThread { get; set; }

    /// <summary>
    /// Waits for the frame started last, which becomes the one drawn. Until <see cref="Run"/>, the game
    /// thread is idle: the caller may change the simulation (input).
    /// </summary>
    public void Sync()
    {
        _thread.Wait();
        if (_prepared)
            Swap();
        _prepared = false;
    }

    /// <summary>
    /// Starts the next frame's work. With the game thread it runs there while the caller draws the frame
    /// before; without, it runs here and is the frame drawn. Switching from one to the other skips or
    /// repeats one frame on screen; the work itself runs exactly once per call either way.
    /// </summary>
    public void Run()
    {
        if (UseGameThread)
        {
            _thread.Start();
            _prepared = true;
            return;
        }
        _work();
        Swap();
    }

    /// <summary>
    /// Makes the packet prepared on the caller's thread the one drawn: for work done outside
    /// <see cref="Run"/> while no frame is in flight (at load).
    /// </summary>
    public void Swap() => (Drawn, Preparing) = (Preparing, Drawn);

    public void Dispose() => _thread.Dispose();
}
