namespace Nudge.Core;

public static class Timing
{
    public const int MinIntervalMs = 1;

    /// <summary>Next wait in ms: base interval plus a random spread of +/- jitter. Never below 1 ms.</summary>
    public static int NextIntervalMs(Profile p, Random rng)
    {
        long ms = Math.Max(p.IntervalMs, MinIntervalMs);
        int j = Math.Max(p.RandomJitterMs, 0);
        if (j > 0) ms += rng.Next(-j, j + 1);
        return (int)Math.Clamp(ms, MinIntervalMs, int.MaxValue);
    }

    public static Days DayFlag(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => Days.Mon,
        DayOfWeek.Tuesday => Days.Tue,
        DayOfWeek.Wednesday => Days.Wed,
        DayOfWeek.Thursday => Days.Thu,
        DayOfWeek.Friday => Days.Fri,
        DayOfWeek.Saturday => Days.Sat,
        _ => Days.Sun,
    };
}

public static class Schedule
{
    /// <summary>
    /// True when the profile may run at <paramref name="now"/>. With the schedule off, always true.
    /// A start later than the end means an overnight window; the day flag is the day the window starts.
    /// Start equal to end means all day.
    /// </summary>
    public static bool IsActive(Profile p, DateTime now)
    {
        if (!p.ScheduleEnabled) return true;
        var t = now.TimeOfDay;
        var start = p.ScheduleStart;
        var end = p.ScheduleEnd;
        bool Day(DateTime d) => (p.ScheduleDays & Timing.DayFlag(d.DayOfWeek)) != 0;

        if (start == end) return Day(now);
        if (start < end) return Day(now) && t >= start && t < end;
        // overnight
        if (t >= start) return Day(now);
        if (t < end) return Day(now.AddDays(-1));
        return false;
    }
}
