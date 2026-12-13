using System.Runtime.InteropServices;
using Nudge.Core;

namespace Nudge.App;

/// <summary>Owns the engine and ticks it on a background thread (about every millisecond).</summary>
sealed class Runner : IDisposable
{
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    readonly object _gate = new();
    readonly Engine _engine;
    Thread? _thread;
    volatile bool _quit;

    public Runner(IInputDriver driver) => _engine = new Engine(driver);

    public EngineState State { get { lock (_gate) return _engine.State; } }
    public int Clicks { get { lock (_gate) return _engine.ClickCount; } }
    public int Jiggles { get { lock (_gate) return _engine.JiggleCount; } }
    public string? StopReason { get { lock (_gate) return _engine.StopReason; } }
    public TimeSpan Elapsed { get { lock (_gate) return _engine.Elapsed(DateTime.Now); } }
    public bool IsRunning => State != EngineState.Stopped;

    public void Start(Profile p)
    {
        lock (_gate)
        {
            _engine.Start(p, DateTime.Now);
            if (_thread != null) return; // loop still alive; it sees the new state
            _quit = false;
            _thread = new Thread(Loop) { IsBackground = true, Name = "Nudge engine" };
            _thread.Start();
        }
    }

    public void Update(Profile p)
    {
        lock (_gate) _engine.Update(p, DateTime.Now);
    }

    public void Stop(string reason = "Stopped")
    {
        lock (_gate) _engine.Stop(reason);
    }

    void Loop()
    {
        timeBeginPeriod(1);
        try
        {
            while (!_quit)
            {
                lock (_gate)
                {
                    if (_engine.State == EngineState.Stopped) { _thread = null; break; }
                    _engine.Tick(DateTime.Now);
                }
                Thread.Sleep(1);
            }
        }
        finally { timeEndPeriod(1); }
    }

    public void Dispose()
    {
        _quit = true;
        Stop("Exit");
        Thread? t; lock (_gate) t = _thread;
        t?.Join(500);
    }
}
