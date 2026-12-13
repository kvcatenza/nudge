# Live demo: runs Nudge against a throwaway target window and checks that
# clicks and jiggle really happen and that the hotkeys start/stop them.
# Usage: pwsh tools\demo.ps1 -Exe dist\Nudge.exe
param([string]$Exe = "$PSScriptRoot\..\dist\Nudge.exe")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Kb {
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  public static void Press(byte vk) { keybd_event(vk,0,0,UIntPtr.Zero); keybd_event(vk,0,2,UIntPtr.Zero); }
}
'@
function Pos { $p = New-Object Kb+POINT; [void][Kb]::GetCursorPos([ref]$p); $p }

# Target window that counts clicks.
$script:clicks = 0
$form = New-Object Windows.Forms.Form
$form.Text = 'Nudge demo target'; $form.StartPosition = 'Manual'; $form.Location = '200,200'; $form.Size = '400,300'; $form.TopMost = $true
$lbl = New-Object Windows.Forms.Label; $lbl.Dock = 'Fill'; $lbl.Font = New-Object Drawing.Font('Segoe UI', 20); $lbl.Text = 'clicks: 0'
$lbl.Add_MouseDown({ $script:clicks++; $lbl.Text = "clicks: $script:clicks" })
$form.Controls.Add($lbl); $form.Show()
$cx = $form.Location.X + 200; $cy = $form.Location.Y + 150

function Pump($ms) { $end = [DateTime]::Now.AddMilliseconds($ms); while ([DateTime]::Now -lt $end) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 5 } }

$tmp = Join-Path $env:TEMP "nudge-demo"; New-Item -ItemType Directory -Force $tmp | Out-Null
$cfg = Join-Path $tmp 'settings.json'
@"
{ "Profiles": [
  { "Name": "ClickDemo", "Mode": "FixedPoint", "FixedPoint": {"X": $cx, "Y": $cy}, "IntervalMs": 100, "PauseOnUserMove": false },
  { "Name": "JiggleDemo", "ClickEnabled": false, "JiggleEnabled": true, "JiggleIntervalSec": 1, "JigglePixels": 5, "JiggleOnlyWhenIdle": false, "PauseOnUserMove": false }
 ], "ActiveProfile": "ClickDemo", "ToggleHotkey": "F6", "StopHotkey": "F9" }
"@ | Set-Content $cfg -Encoding utf8

$proc = Start-Process $Exe -ArgumentList '--minimized','--settings',$cfg -PassThru
Pump 2500
try {
  # 1. F6 starts clicking
  [Kb]::Press(0x75); Pump 2000
  $n1 = $script:clicks
  "after F6 + 2 s: $n1 clicks (expect ~20)"
  # 2. F6 again stops
  [Kb]::Press(0x75); Pump 400; $n2 = $script:clicks; Pump 1000; $n3 = $script:clicks
  "after F6 again: $n2 -> $n3 (expect equal)"
  if ($n1 -lt 10) { throw "clicks did not happen" }
  if ($n3 -ne $n2) { throw "did not stop" }
  # 3. F8 emergency stop
  [Kb]::Press(0x75); Pump 600; [Kb]::Press(0x78); Pump 300; $a = $script:clicks; Pump 800; $b = $script:clicks
  "F6 then F9 (emergency stop): $a -> $b (expect equal)"
  if ($a -ne $b) { throw "F9 did not stop" }
  $proc.Kill(); $proc.WaitForExit()

  # 4. Jiggle profile
  (Get-Content $cfg -Raw).Replace('"ActiveProfile": "ClickDemo"','"ActiveProfile": "JiggleDemo"') | Set-Content $cfg -Encoding utf8
  $proc = Start-Process $Exe -ArgumentList '--minimized','--settings',$cfg -PassThru
  Pump 2500
  [Kb]::SetCursorPos(900, 600) | Out-Null
  $xs = @()
  [Kb]::Press(0x76); 1..8 | % { Pump 500; $xs += (Pos).X }  # F7 = jiggle toggle
  "jiggle cursor X samples (start 900, must stay 900): $($xs -join ' ')"
  # The cursor is restored after each nudge, so prove jiggle via Windows idle time instead: it must stay low.
  Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class IdleProbe { [StructLayout(LayoutKind.Sequential)] struct LII { public uint cb, t; } [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LII i); [DllImport("kernel32.dll")] static extern uint GetTickCount(); public static uint IdleMs() { var i = new LII { cb = 8 }; GetLastInputInfo(ref i); return unchecked(GetTickCount() - i.t); } }'
  $idleMs = [IdleProbe]::IdleMs()
  "Windows idle time while jiggling: $idleMs ms (jiggle every 1 s, so must be < 1500)"
  [Kb]::Press(0x76)
  if ($idleMs -gt 1500) { throw "idle timer not reset: jiggle did not happen" }
  "DEMO PASSED"
}
finally { if ($proc -and !$proc.HasExited) { $proc.Kill() }; $form.Close() }



