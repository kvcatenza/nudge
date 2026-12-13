# Nudge

A free, open-source auto-clicker and mouse jiggler for Windows. No account, no ads, no time limit.

Nudge is an original project. It is not a copy of any other app.

## Features

**Auto-click**
- Left, right or middle button, single or double click.
- Interval from 1 ms up, in ms / seconds / minutes, with optional random spread (+/-).
- Click where the cursor is, at one fixed point, or through a recorded sequence of points (loops).
- Random pixel offset on fixed and sequence clicks.
- Stop after N clicks or after N minutes.

**Mouse jiggle**
- Small, alternating cursor nudge every N seconds.
- "Only when I am idle": jiggle skips while you are working. Nudge ignores its own input when it measures idle time.

**Safety and awake**
- Pause when you move the mouse, resume after a few seconds.
- Keep-awake without moving the mouse (`SetThreadExecutionState`): blocks sleep and screen-off.
- Global hotkeys: auto-click (F6), jiggle (F7), emergency stop (F9, always on), add a point (Ctrl+Alt+P). All configurable.
- Confirmation before very fast clicking (under 20 ms).

**Everyday**
- Profiles: save named setups and switch between them.
- Active hours: run only inside a time window on chosen days (overnight windows work).
- Tray icon (turns green while running), close-to-tray, start with Windows.
- Light, dark, or follow Windows.
- Portable: one exe. Put a `portable.flag` file next to it to keep settings beside the exe.
- Settings are plain JSON: `%APPDATA%\Nudge\settings.json`.

Command line: `--minimized`, `--start`, `--profile "Name"`, `--settings <file>`.

## Run

Download or build `Nudge.exe` and double-click it.

The main screen has two big switches, **Auto-click** and **Jiggle**, each with its key (F6, F7) and one main setting. Works with no setup.

1. **Layer 1, main screen:** the two switches plus click speed and jiggle distance. A live line says how many clicks a second you get.
2. **Layer 2, More options:** opens in place under each switch (button, double click, click limit, random timing, idle-only jiggle, pause on mouse move, reset to defaults).
3. **Layer 3, Advanced:** profiles, fixed point or list of points, active hours, hotkeys, start with Windows, theme, keep-awake, import and export settings.

The tray menu has the same two switches. Clicking the Auto-click switch with the mouse starts a 3 s countdown so you can move the cursor off the button.

Tip: if a hotkey is taken by another app (for example another clicker), the status line says so. Pick another key in the App box.

## Build

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
dotnet test                       # run the tests
pwsh tools\publish.ps1            # dist\Nudge.exe, self-contained (~70 MB)
pwsh tools\publish.ps1 -Small     # dist\Nudge.exe, ~1 MB, needs the .NET 8 Desktop Runtime
pwsh tools\demo.ps1               # live check: clicks, jiggle and hotkeys against a test window
```

## Libraries

- [Krypton Toolkit](https://github.com/Krypton-Suite/Standard-Toolkit) (BSD-3-Clause): themed text boxes, number boxes, drop-downs, buttons.

## Layout

- `src/Nudge.Core`: all logic (engine, timing, schedule, hotkey parsing, settings). No Windows dependency, fully unit-tested.
- `src/Nudge.App`: WinForms UI, tray, global hotkeys, and the SendInput driver.
- `tests/Nudge.Tests`: xUnit tests with a fake input driver and a virtual clock.

## Notes and limits

- Relative jiggle moves go through Windows mouse acceleration, so the pixel distance can differ a little from the setting.
- Some apps and games block injected input, and elevated (admin) windows ignore a non-admin Nudge.
- Use it where automation is allowed. Do not use it to cheat in online games or to fake work against your employer's rules.

## License

MIT. See [LICENSE](LICENSE).


