using System.Runtime.InteropServices;
using Nudge.Core;

namespace Nudge.App;

/// <summary>Real Windows input: SendInput, GetLastInputInfo, SetThreadExecutionState.</summary>
sealed class WinInputDriver : IInputDriver
{
    const uint INPUT_MOUSE = 0;
    const uint MOUSEEVENTF_MOVE = 0x0001;
    const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004;
    const uint MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010;
    const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020, MOUSEEVENTF_MIDDLEUP = 0x0040;
    const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public MOUSEINPUT mi;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct LASTINPUTINFO { public uint cbSize, dwTime; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    [DllImport("kernel32.dll")] static extern uint GetTickCount();

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    public (int X, int Y) GetCursor() { GetCursorPos(out var p); return (p.X, p.Y); }

    public void MoveTo(int x, int y) => SetCursorPos(x, y);

    /// <summary>
    /// A real mouse-move event (this is what resets the Windows idle timer), then the cursor is put back
    /// exactly where it was. Windows mouse acceleration makes relative moves inexact, so without the
    /// restore the cursor would slowly drift.
    /// </summary>
    public void MoveBy(int dx, int dy)
    {
        GetCursorPos(out var before);
        Send(Mouse(MOUSEEVENTF_MOVE, dx, dy));
        GetCursorPos(out var moved);
        Thread.Sleep(150); // hold so the move can be seen
        // glide back in small steps
        const int steps = 6;
        for (int i = 1; i <= steps; i++)
        {
            SetCursorPos(moved.X + (before.X - moved.X) * i / steps, moved.Y + (before.Y - moved.Y) * i / steps);
            Thread.Sleep(15);
        }
    }

    public void Click(ClickButton b, bool doubleClick)
    {
        var (down, up) = b switch
        {
            ClickButton.Right => (MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP),
            ClickButton.Middle => (MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP),
            _ => (MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP),
        };
        if (doubleClick)
            Send(Mouse(down), Mouse(up), Mouse(down), Mouse(up));
        else
            Send(Mouse(down), Mouse(up));
    }

    public TimeSpan GetIdleTime(DateTime now)
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        // Must be GetTickCount, the same clock as dwTime. Environment.TickCount can differ by hours on
        // machines that have slept or hibernated.
        return TimeSpan.FromMilliseconds(unchecked(GetTickCount() - info.dwTime));
    }

    // SetThreadExecutionState is per thread, so hold it on a dedicated thread that lives while it is on.
    Thread? _awakeThread;
    ManualResetEventSlim? _awakeStop;

    public void SetKeepAwake(bool on)
    {
        if (on && _awakeThread == null)
        {
            var stop = _awakeStop = new ManualResetEventSlim(false);
            _awakeThread = new Thread(() =>
            {
                SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
                stop.Wait();
                SetThreadExecutionState(ES_CONTINUOUS);
            }) { IsBackground = true, Name = "Nudge keep-awake" };
            _awakeThread.Start();
        }
        else if (!on && _awakeThread != null)
        {
            _awakeStop!.Set();
            _awakeThread.Join(1000);
            _awakeThread = null;
            _awakeStop = null;
        }
    }

    static INPUT Mouse(uint flags, int dx = 0, int dy = 0) => new()
    {
        type = INPUT_MOUSE,
        mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags },
    };

    static void Send(params INPUT[] inputs) =>
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
}
