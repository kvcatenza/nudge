namespace Nudge.Core;

public enum ClickButton { Left, Right, Middle }

public enum ClickMode
{
    /// <summary>Click wherever the cursor currently is.</summary>
    AtCursor,
    /// <summary>Click one fixed screen point.</summary>
    FixedPoint,
    /// <summary>Click a list of points in order, looping.</summary>
    Sequence,
}

[Flags]
public enum Days
{
    None = 0, Mon = 1, Tue = 2, Wed = 4, Thu = 8, Fri = 16, Sat = 32, Sun = 64,
    Weekdays = Mon | Tue | Wed | Thu | Fri,
    All = Weekdays | Sat | Sun,
}

public sealed class ClickPoint
{
    public int X { get; set; }
    public int Y { get; set; }
    public ClickPoint() { }
    public ClickPoint(int x, int y) { X = x; Y = y; }
}

/// <summary>A named, saveable set of options.</summary>
public sealed class Profile
{
    public string Name { get; set; } = "Default";

    // Clicking
    public bool ClickEnabled { get; set; } = true;
    public ClickButton Button { get; set; } = ClickButton.Left;
    public ClickMode Mode { get; set; } = ClickMode.AtCursor;
    public bool DoubleClick { get; set; }
    public int IntervalMs { get; set; } = 1000;
    /// <summary>Random +/- spread added to each interval, in ms.</summary>
    public int RandomJitterMs { get; set; }
    /// <summary>Stop after this many clicks. 0 = no limit.</summary>
    public int MaxClicks { get; set; }
    /// <summary>Random +/- pixel offset on FixedPoint / Sequence clicks.</summary>
    public int PositionJitterPx { get; set; }
    public ClickPoint FixedPoint { get; set; } = new();
    public List<ClickPoint> Sequence { get; set; } = new();

    // Jiggle
    public bool JiggleEnabled { get; set; }
    public int JiggleIntervalSec { get; set; } = 30;
    public int JigglePixels { get; set; } = 12;
    public bool JiggleOnlyWhenIdle { get; set; } = true;
    public int IdleThresholdSec { get; set; } = 10;

    // Safety
    public bool PauseOnUserMove { get; set; } = true;
    public int ResumeAfterSec { get; set; } = 3;
    /// <summary>Stop after this many minutes. 0 = no limit.</summary>
    public int MaxRuntimeMin { get; set; }
    /// <summary>Keep the PC and screen awake without moving the mouse.</summary>
    public bool KeepAwake { get; set; }

    // Schedule
    public bool ScheduleEnabled { get; set; }
    public TimeSpan ScheduleStart { get; set; } = new(9, 0, 0);
    public TimeSpan ScheduleEnd { get; set; } = new(17, 0, 0);
    public Days ScheduleDays { get; set; } = Days.Weekdays;

    public Profile Clone()
    {
        var p = (Profile)MemberwiseClone();
        p.FixedPoint = new ClickPoint(FixedPoint.X, FixedPoint.Y);
        p.Sequence = Sequence.Select(s => new ClickPoint(s.X, s.Y)).ToList();
        return p;
    }

    public override string ToString() => Name;
}
