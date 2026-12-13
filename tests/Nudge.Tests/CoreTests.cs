using Nudge.Core;
using Xunit;

namespace Nudge.Tests;

sealed class FakeDriver : IInputDriver
{
    public DateTime Now;
    public (int X, int Y) Pos = (100, 100);
    public DateTime LastInput;
    public List<string> Log = new();
    public bool KeepAwake;
    public int Clicks => Log.Count(l => l.StartsWith("click"));
    public int Moves => Log.Count(l => l.StartsWith("by"));

    public FakeDriver(DateTime now) { Now = now; LastInput = now - TimeSpan.FromHours(1); }
    public (int X, int Y) GetCursor() => Pos;
    public void MoveTo(int x, int y) { Pos = (x, y); LastInput = Now; Log.Add($"to {x},{y}"); }
    public void MoveBy(int dx, int dy) { Pos = (Pos.X + dx, Pos.Y + dy); LastInput = Now; Log.Add($"by {dx},{dy}"); }
    public void Click(ClickButton b, bool d) { LastInput = Now; Log.Add($"click {b} {d}"); }
    public TimeSpan GetIdleTime(DateTime now) => now - LastInput;
    public void SetKeepAwake(bool on) { KeepAwake = on; }
    /// <summary>Simulates the user moving the mouse.</summary>
    public void UserMoves(int x, int y) { Pos = (x, y); LastInput = Now; }
}

public class TimingTests
{
    [Fact]
    public void FixedInterval_NoJitter() =>
        Assert.Equal(250, Timing.NextIntervalMs(new Profile { IntervalMs = 250 }, new Random(1)));

    [Fact]
    public void Jitter_StaysInRange()
    {
        var p = new Profile { IntervalMs = 1000, RandomJitterMs = 200 };
        var rng = new Random(42);
        var seen = new HashSet<int>();
        for (int i = 0; i < 2000; i++)
        {
            int v = Timing.NextIntervalMs(p, rng);
            Assert.InRange(v, 800, 1200);
            seen.Add(v);
        }
        Assert.True(seen.Count > 50); // actually random
    }

    [Fact]
    public void Interval_NeverBelowOneMs()
    {
        var p = new Profile { IntervalMs = 5, RandomJitterMs = 500 };
        var rng = new Random(3);
        for (int i = 0; i < 500; i++) Assert.True(Timing.NextIntervalMs(p, rng) >= 1);
    }
}

public class ScheduleTests
{
    static Profile P(string s, string e, Days d) => new()
    {
        ScheduleEnabled = true, ScheduleStart = TimeSpan.Parse(s), ScheduleEnd = TimeSpan.Parse(e), ScheduleDays = d,
    };
    // 2026-12-14 is a Monday
    static DateTime At(int dayOffset, int h, int m = 0) => new DateTime(2026, 12, 14).AddDays(dayOffset).AddHours(h).AddMinutes(m);

    [Fact] public void Disabled_AlwaysActive() => Assert.True(Schedule.IsActive(new Profile(), At(5, 3)));

    [Fact]
    public void DaytimeWindow()
    {
        var p = P("09:00", "17:00", Days.Weekdays);
        Assert.True(Schedule.IsActive(p, At(0, 9)));
        Assert.True(Schedule.IsActive(p, At(0, 16, 59)));
        Assert.False(Schedule.IsActive(p, At(0, 17)));
        Assert.False(Schedule.IsActive(p, At(0, 8, 59)));
        Assert.False(Schedule.IsActive(p, At(5, 12))); // Saturday
    }

    [Fact]
    public void OvernightWindow_UsesStartDay()
    {
        var p = P("22:00", "06:00", Days.Mon);
        Assert.True(Schedule.IsActive(p, At(0, 23)));      // Mon 23:00
        Assert.True(Schedule.IsActive(p, At(1, 5)));       // Tue 05:00 (window began Mon)
        Assert.False(Schedule.IsActive(p, At(1, 23)));     // Tue 23:00 not allowed
        Assert.False(Schedule.IsActive(p, At(0, 5)));      // Mon 05:00 began Sunday
        Assert.False(Schedule.IsActive(p, At(0, 12)));
    }

    [Fact]
    public void EqualTimes_MeansAllDay()
    {
        var p = P("00:00", "00:00", Days.All);
        Assert.True(Schedule.IsActive(p, At(3, 13)));
    }
}

public class HotkeyTests
{
    [Theory]
    [InlineData("F6", 0u, 0x75u)]
    [InlineData("ctrl+alt+f8", 3u, 0x77u)]
    [InlineData("Ctrl + Shift + .", 6u, 0xBEu)]
    [InlineData("Win+A", 8u, (uint)'A')]
    public void Parses(string text, uint mods, uint vk)
    {
        Assert.True(Hotkey.TryParse(text, out var m, out var k));
        Assert.Equal(mods, m);
        Assert.Equal(vk, k);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl")]
    [InlineData("F6+F7")]
    [InlineData("F99")]
    [InlineData("Banana")]
    public void Rejects(string text) => Assert.False(Hotkey.TryParse(text, out _, out _));
}

public class EngineTests
{
    static readonly DateTime T0 = new(2026, 12, 14, 12, 0, 0);

    static (Engine e, FakeDriver d) Make(Profile p, DateTime? t = null)
    {
        var d = new FakeDriver(t ?? T0);
        var e = new Engine(d, new Random(7));
        e.Start(p, t ?? T0);
        return (e, d);
    }

    /// <summary>Tick every 10 ms for the given number of ms.</summary>
    static void Run(Engine e, FakeDriver d, DateTime from, int ms)
    {
        for (int t = 0; t <= ms; t += 10)
        {
            d.Now = from + TimeSpan.FromMilliseconds(t);
            e.Tick(d.Now);
        }
    }

    [Fact]
    public void Clicks_AtInterval()
    {
        var (e, d) = Make(new Profile { IntervalMs = 100, PauseOnUserMove = false });
        Run(e, d, T0, 1000);
        Assert.Equal(11, d.Clicks); // t = 0,100..1000
        Assert.Equal(11, e.ClickCount);
    }

    [Fact]
    public void ButtonAndDoubleClick_Passed()
    {
        var (e, d) = Make(new Profile { Button = ClickButton.Right, DoubleClick = true });
        Run(e, d, T0, 0);
        Assert.Contains("click Right True", d.Log);
    }

    [Fact]
    public void MaxClicks_StopsEngine()
    {
        var (e, d) = Make(new Profile { IntervalMs = 20, MaxClicks = 3, PauseOnUserMove = false });
        Run(e, d, T0, 1000);
        Assert.Equal(3, d.Clicks);
        Assert.Equal(EngineState.Stopped, e.State);
        Assert.Equal("Click limit reached", e.StopReason);
    }

    [Fact]
    public void RuntimeLimit_StopsEngine()
    {
        var (e, d) = Make(new Profile { IntervalMs = 1000, MaxRuntimeMin = 1, PauseOnUserMove = false });
        d.Now = T0.AddMinutes(1); e.Tick(d.Now);
        Assert.Equal(EngineState.Stopped, e.State);
        Assert.Equal("Time limit reached", e.StopReason);
    }

    [Fact]
    public void FixedPoint_ClicksThere_WithJitterBound()
    {
        var (e, d) = Make(new Profile
        {
            Mode = ClickMode.FixedPoint, FixedPoint = new ClickPoint(500, 400), IntervalMs = 10,
            PositionJitterPx = 5, PauseOnUserMove = false,
        });
        Run(e, d, T0, 500);
        var targets = d.Log.Where(l => l.StartsWith("to ")).Select(l => l[3..].Split(',').Select(int.Parse).ToArray()).ToList();
        Assert.NotEmpty(targets);
        Assert.All(targets, t => { Assert.InRange(t[0], 495, 505); Assert.InRange(t[1], 395, 405); });
    }

    [Fact]
    public void Sequence_CyclesInOrder()
    {
        var (e, d) = Make(new Profile
        {
            Mode = ClickMode.Sequence, IntervalMs = 10, PauseOnUserMove = false,
            Sequence = { new(1, 1), new(2, 2), new(3, 3) },
        });
        Run(e, d, T0, 50);
        var to = d.Log.Where(l => l.StartsWith("to ")).Take(5).ToList();
        Assert.Equal(new[] { "to 1,1", "to 2,2", "to 3,3", "to 1,1", "to 2,2" }, to);
    }

    [Fact]
    public void PauseOnUserMove_PausesThenResumes()
    {
        var (e, d) = Make(new Profile { IntervalMs = 100, PauseOnUserMove = true, ResumeAfterSec = 2 });
        Run(e, d, T0, 300);
        int before = d.Clicks;
        Assert.True(before >= 3);

        var t = T0.AddMilliseconds(310);
        d.Now = t; d.UserMoves(400, 300); e.Tick(t);
        Assert.Equal(EngineState.PausedByUser, e.State);

        Run(e, d, t, 1500); // still inside the 2 s pause
        Assert.Equal(before, d.Clicks);

        Run(e, d, t.AddMilliseconds(2000), 300); // after pause
        Assert.True(d.Clicks > before);
        Assert.Equal(EngineState.Running, e.State);
    }

    [Fact]
    public void PauseOff_IgnoresUserMove()
    {
        var (e, d) = Make(new Profile { IntervalMs = 100, PauseOnUserMove = false });
        d.UserMoves(400, 300);
        Run(e, d, T0, 300);
        Assert.True(d.Clicks >= 3);
    }

    [Fact]
    public void Jiggle_Alternates_AndKeepsDrift()
    {
        var (e, d) = Make(new Profile
        {
            ClickEnabled = false, JiggleEnabled = true, JiggleIntervalSec = 1, JigglePixels = 3,
            JiggleOnlyWhenIdle = false, PauseOnUserMove = false,
        });
        Run(e, d, T0, 3500);
        Assert.Equal(4, e.JiggleCount);
        Assert.Equal(new[] { "by 3,0", "by -3,0", "by 3,0", "by -3,0" }, d.Log);
        Assert.Equal(100, d.Pos.X);
    }

    [Fact]
    public void Jiggle_IdleOnly_SkipsWhileUserActive_ThenFiresOnceIdle()
    {
        var p = new Profile
        {
            ClickEnabled = false, JiggleEnabled = true, JiggleIntervalSec = 1,
            JiggleOnlyWhenIdle = true, IdleThresholdSec = 5, PauseOnUserMove = false,
        };
        var d = new FakeDriver(T0) { LastInput = T0 }; // user just did something
        var e = new Engine(d, new Random(1));
        e.Start(p, T0);

        // 4 s: user idle < 5 s, no jiggle
        for (int ms = 0; ms <= 4000; ms += 10) { d.Now = T0.AddMilliseconds(ms); e.Tick(d.Now); }
        Assert.Equal(0, e.JiggleCount);

        // 5 s idle reached: jiggles
        for (int ms = 4010; ms <= 5100; ms += 10) { d.Now = T0.AddMilliseconds(ms); e.Tick(d.Now); }
        Assert.Equal(1, e.JiggleCount);

        // our own jiggle must not count as user activity: next one fires 1 s later
        for (int ms = 5110; ms <= 6300; ms += 10) { d.Now = T0.AddMilliseconds(ms); e.Tick(d.Now); }
        Assert.Equal(2, e.JiggleCount);
    }

    [Fact]
    public void Jiggle_IdleOnly_RealUserInput_BlocksAgain()
    {
        var p = new Profile
        {
            ClickEnabled = false, JiggleEnabled = true, JiggleIntervalSec = 1,
            JiggleOnlyWhenIdle = true, IdleThresholdSec = 5, PauseOnUserMove = false,
        };
        var d = new FakeDriver(T0);   // idle for an hour
        var e = new Engine(d, new Random(1));
        e.Start(p, T0);
        d.Now = T0; e.Tick(T0);
        Assert.Equal(1, e.JiggleCount);

        var t = T0.AddSeconds(2);
        d.Now = t; d.LastInput = t; e.Tick(t);        // user types
        for (int ms = 0; ms <= 4000; ms += 10) { d.Now = t.AddMilliseconds(ms); e.Tick(d.Now); }
        Assert.Equal(1, e.JiggleCount);                // blocked for 5 s
    }

    [Fact]
    public void Schedule_OutsideWindow_DoesNothing_ThenRuns()
    {
        var p = new Profile
        {
            IntervalMs = 10, PauseOnUserMove = false, ScheduleEnabled = true,
            ScheduleStart = new TimeSpan(13, 0, 0), ScheduleEnd = new TimeSpan(14, 0, 0), ScheduleDays = Days.All,
        };
        var (e, d) = Make(p);  // 12:00
        Run(e, d, T0, 200);
        Assert.Equal(0, d.Clicks);
        Assert.Equal(EngineState.OutsideSchedule, e.State);

        var later = T0.AddHours(1);
        Run(e, d, later, 100);
        Assert.True(d.Clicks > 0);
        Assert.Equal(EngineState.Running, e.State);
    }

    [Fact]
    public void KeepAwake_OnAtStart_OffAtStop()
    {
        var (e, d) = Make(new Profile { KeepAwake = true, ClickEnabled = false });
        Assert.True(d.KeepAwake);
        e.Stop();
        Assert.False(d.KeepAwake);
        Assert.Equal(EngineState.Stopped, e.State);
    }

    [Fact]
    public void Update_TurnsFeaturesOnAndOffWhileRunning()
    {
        var (e, d) = Make(new Profile { ClickEnabled = true, IntervalMs = 100, PauseOnUserMove = false });
        Run(e, d, T0, 300);
        int clicks = d.Clicks;
        Assert.True(clicks >= 3);

        e.Update(new Profile { ClickEnabled = false, JiggleEnabled = true, JiggleOnlyWhenIdle = false, JiggleIntervalSec = 1, PauseOnUserMove = false }, T0.AddMilliseconds(310));
        Run(e, d, T0.AddMilliseconds(310), 500);
        Assert.Equal(clicks, d.Clicks);          // clicking is off now
        Assert.Equal(1, e.JiggleCount);          // jiggle started at once
        Assert.Equal(EngineState.Running, e.State);
        Assert.Equal(clicks, e.ClickCount);      // counters carried on
    }

    [Fact]
    public void Update_KeepAwakeFollowsProfile()
    {
        var (e, d) = Make(new Profile { KeepAwake = false });
        e.Update(new Profile { KeepAwake = true }, T0);
        Assert.True(d.KeepAwake);
    }

    [Fact]
    public void Stopped_DoesNothing()
    {
        var d = new FakeDriver(T0);
        var e = new Engine(d);
        d.Now = T0; e.Tick(T0);
        Assert.Empty(d.Log);
    }
}

public class SettingsTests
{
    [Fact]
    public void RoundTrip_KeepsEverything()
    {
        var path = Path.Combine(Path.GetTempPath(), "nudge-test-" + Guid.NewGuid().ToString("N"), "s.json");
        try
        {
            var s = new Settings { Theme = ThemeChoice.Dark, ToggleHotkey = "Ctrl+F9", ActiveProfile = "Night" };
            s.Profiles.Add(new Profile
            {
                Name = "Night", Button = ClickButton.Middle, Mode = ClickMode.Sequence,
                Sequence = { new(5, 6), new(7, 8) }, ScheduleEnabled = true, ScheduleDays = Days.Sat | Days.Sun,
                ScheduleStart = new TimeSpan(22, 30, 0),
            });
            SettingsStore.Save(path, s);

            var r = SettingsStore.Load(path);
            Assert.Equal(ThemeChoice.Dark, r.Theme);
            Assert.Equal("Ctrl+F9", r.ToggleHotkey);
            var n = r.Active();
            Assert.Equal("Night", n.Name);
            Assert.Equal(ClickButton.Middle, n.Button);
            Assert.Equal(2, n.Sequence.Count);
            Assert.Equal(8, n.Sequence[1].Y);
            Assert.Equal(Days.Sat | Days.Sun, n.ScheduleDays);
            Assert.Equal(new TimeSpan(22, 30, 0), n.ScheduleStart);
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(path)!, true); } catch { } }
    }

    [Fact]
    public void MissingOrBrokenFile_GivesDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), "nudge-test-" + Guid.NewGuid().ToString("N") + ".json");
        Assert.Single(SettingsStore.Load(path).Profiles);
        File.WriteAllText(path, "{ not json");
        try { Assert.Single(SettingsStore.Load(path).Profiles); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Clone_IsDeep()
    {
        var a = new Profile { Sequence = { new(1, 2) } };
        var b = a.Clone();
        b.Sequence[0].X = 99;
        Assert.Equal(1, a.Sequence[0].X);
    }
}
