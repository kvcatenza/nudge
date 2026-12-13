namespace Nudge.Core;

/// <summary>The OS side of Nudge. The real one uses SendInput; tests use a fake.</summary>
public interface IInputDriver
{
    (int X, int Y) GetCursor();
    /// <summary>Move the cursor to an absolute screen point.</summary>
    void MoveTo(int x, int y);
    /// <summary>Nudge the cursor by an offset as real mouse input (resets the Windows idle timer). The driver may restore the position afterwards.</summary>
    void MoveBy(int dx, int dy);
    void Click(ClickButton button, bool doubleClick);
    /// <summary>Time since any input (user or injected) was last seen.</summary>
    TimeSpan GetIdleTime(DateTime now);
    void SetKeepAwake(bool on);
}

public enum EngineState { Stopped, Running, PausedByUser, OutsideSchedule }

/// <summary>
/// Drives clicking and jiggling. Pure logic: call <see cref="Tick"/> often with the current time.
/// Not thread safe; callers lock around it.
/// </summary>
public sealed class Engine
{
    const int MoveTolerancePx = 2;
    static readonly TimeSpan InjectGrace = TimeSpan.FromMilliseconds(100);

    readonly IInputDriver _io;
    readonly Random _rng;

    Profile _p = new();
    DateTime _startedAt;
    DateTime _nextClick, _nextJiggle, _pausedUntil;
    DateTime _lastInject = DateTime.MinValue;
    DateTime _lastUserInput;
    (int X, int Y) _ownPos;
    int _seqIndex;
    int _jiggleDir = 1;

    public EngineState State { get; private set; } = EngineState.Stopped;
    public int ClickCount { get; private set; }
    public int JiggleCount { get; private set; }
    public string? StopReason { get; private set; }
    public TimeSpan Elapsed(DateTime now) => State == EngineState.Stopped ? TimeSpan.Zero : now - _startedAt;

    public Engine(IInputDriver io, Random? rng = null)
    {
        _io = io;
        _rng = rng ?? new Random();
    }

    public void Start(Profile profile, DateTime now)
    {
        if (State != EngineState.Stopped) return;
        _p = profile.Clone();
        _startedAt = now;
        _nextClick = now;
        _nextJiggle = now;
        _pausedUntil = DateTime.MinValue;
        _lastInject = DateTime.MinValue;
        _lastUserInput = now - _io.GetIdleTime(now);
        _ownPos = _io.GetCursor();
        _seqIndex = 0;
        ClickCount = 0;
        JiggleCount = 0;
        StopReason = null;
        State = EngineState.Running;
        if (_p.KeepAwake) _io.SetKeepAwake(true);
    }

    /// <summary>
    /// Apply changed options to a running engine (for example one feature switched on or off).
    /// Counters, the start time and the user-activity tracking carry on.
    /// </summary>
    public void Update(Profile profile, DateTime now)
    {
        if (State == EngineState.Stopped) return;
        var next = profile.Clone();
        if (next.ClickEnabled && !_p.ClickEnabled) _nextClick = now;
        if (next.JiggleEnabled && !_p.JiggleEnabled) _nextJiggle = now;
        if (next.KeepAwake != _p.KeepAwake) _io.SetKeepAwake(next.KeepAwake);
        _p = next;
    }

    public void Stop(string reason = "Stopped")
    {
        if (State == EngineState.Stopped) return;
        State = EngineState.Stopped;
        StopReason = reason;
        if (_p.KeepAwake) _io.SetKeepAwake(false);
    }

    /// <summary>How long the user has been idle, ignoring input that Nudge itself injected.</summary>
    public TimeSpan UserIdle(DateTime now) => now - _lastUserInput;

    public void Tick(DateTime now)
    {
        if (State == EngineState.Stopped) return;

        if (_p.MaxRuntimeMin > 0 && now - _startedAt >= TimeSpan.FromMinutes(_p.MaxRuntimeMin))
        {
            Stop("Time limit reached");
            return;
        }

        TrackUserInput(now);

        if (!Schedule.IsActive(_p, now))
        {
            State = EngineState.OutsideSchedule;
            return;
        }

        if (_p.PauseOnUserMove)
        {
            var pos = _io.GetCursor();
            if (Math.Abs(pos.X - _ownPos.X) > MoveTolerancePx || Math.Abs(pos.Y - _ownPos.Y) > MoveTolerancePx)
            {
                _pausedUntil = now + TimeSpan.FromSeconds(Math.Max(_p.ResumeAfterSec, 0));
                _ownPos = pos;
            }
            if (now < _pausedUntil)
            {
                State = EngineState.PausedByUser;
                return;
            }
        }

        State = EngineState.Running;

        if (_p.ClickEnabled && now >= _nextClick) DoClick(now);
        if (State == EngineState.Stopped) return;
        if (_p.JiggleEnabled && now >= _nextJiggle) DoJiggle(now);
    }

    void TrackUserInput(DateTime now)
    {
        var lastAny = now - _io.GetIdleTime(now);
        // Input newer than our last injection (plus grace) came from the user.
        if (lastAny > _lastInject + InjectGrace && lastAny > _lastUserInput) _lastUserInput = lastAny;
    }

    void MarkInjected(DateTime now)
    {
        _lastInject = now;
        _ownPos = _io.GetCursor();
    }

    void DoClick(DateTime now)
    {
        if (_p.Mode != ClickMode.AtCursor)
        {
            var target = PickPoint();
            int j = Math.Max(_p.PositionJitterPx, 0);
            int x = target.X + (j > 0 ? _rng.Next(-j, j + 1) : 0);
            int y = target.Y + (j > 0 ? _rng.Next(-j, j + 1) : 0);
            _io.MoveTo(x, y);
        }
        _io.Click(_p.Button, _p.DoubleClick);
        MarkInjected(now);
        ClickCount++;
        _nextClick = now + TimeSpan.FromMilliseconds(Timing.NextIntervalMs(_p, _rng));

        if (_p.MaxClicks > 0 && ClickCount >= _p.MaxClicks) Stop("Click limit reached");
    }

    ClickPoint PickPoint()
    {
        if (_p.Mode == ClickMode.FixedPoint || _p.Sequence.Count == 0) return _p.FixedPoint;
        var pt = _p.Sequence[_seqIndex % _p.Sequence.Count];
        _seqIndex = (_seqIndex + 1) % _p.Sequence.Count;
        return pt;
    }

    void DoJiggle(DateTime now)
    {
        if (_p.JiggleOnlyWhenIdle && UserIdle(now) < TimeSpan.FromSeconds(Math.Max(_p.IdleThresholdSec, 0)))
            return; // user is active: check again next tick
        int px = Math.Max(_p.JigglePixels, 1) * _jiggleDir;
        _jiggleDir = -_jiggleDir;
        _io.MoveBy(px, 0);
        MarkInjected(now);
        JiggleCount++;
        _nextJiggle = now + TimeSpan.FromSeconds(Math.Max(_p.JiggleIntervalSec, 1));
    }
}
