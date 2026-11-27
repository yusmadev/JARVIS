param([string]$Exe = "$env:LOCALAPPDATA\Jarvis\Jarvis.exe")

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class DragTest {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  public struct RECT { public int L; public int T; public int R; public int B; }
}
"@

$exePath = (Resolve-Path $Exe).Path
$process = Get-Process Jarvis -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exePath } | Select-Object -First 1
if (-not $process) { throw "L'application spécifiée ne tourne pas : $exePath" }
$targetPid = [uint32]$process.Id

function Get-Orb {
  $script:orbHandle = [IntPtr]::Zero
  $script:orbRect = New-Object DragTest+RECT
  $callback = [DragTest+EnumProc]{
    param($handle, $state)
    $windowPid = [uint32]0
    [DragTest]::GetWindowThreadProcessId($handle, [ref]$windowPid) | Out-Null
    if ($windowPid -eq $targetPid -and [DragTest]::IsWindowVisible($handle)) {
      $title = New-Object System.Text.StringBuilder 64
      [DragTest]::GetWindowText($handle, $title, 64) | Out-Null
      if ($title.ToString() -eq "Jarvis") {
        $rect = New-Object DragTest+RECT
        [DragTest]::GetWindowRect($handle, [ref]$rect) | Out-Null
        if (($rect.R - $rect.L) -lt 260) {
          $script:orbHandle = $handle
          $script:orbRect = $rect
        }
      }
    }
    return $true
  }
  [DragTest]::EnumWindows($callback, [IntPtr]::Zero) | Out-Null
  return $script:orbHandle
}

if ((Get-Orb) -eq [IntPtr]::Zero) { throw "Boule visible introuvable pour le processus installé." }
$before = $script:orbRect
$screen = [System.Windows.Forms.Screen]::FromHandle($script:orbHandle)
$work = $screen.WorkingArea
$width = $before.R - $before.L
$height = $before.B - $before.T
$centerX = [int](($before.L + $before.R) / 2)
$centerY = [int](($before.T + $before.B) / 2)

# Choisir un trajet réellement réalisable sans pousser la fenêtre hors zone de travail.
$margin = [Math]::Max(8, [int]([Math]::Min($width, $height) / 2))
$minX = $work.Left + $margin
$maxX = $work.Right - $margin
$minY = $work.Top + $margin
$maxY = $work.Bottom - $margin
$destX = [Math]::Max($minX, [Math]::Min($maxX, $centerX + 140))
$destY = [Math]::Max($minY, [Math]::Min($maxY, $centerY + 90))
$moveX = $destX - $centerX
$moveY = $destY - $centerY
if ([Math]::Abs($moveX) -lt 40 -and [Math]::Abs($moveY) -lt 40) {
  $destX = [Math]::Max($minX, [Math]::Min($maxX, $centerX - 140))
  $destY = [Math]::Max($minY, [Math]::Min($maxY, $centerY - 90))
  $moveX = $destX - $centerX
  $moveY = $destY - $centerY
}
if ([Math]::Abs($moveX) -lt 40 -and [Math]::Abs($moveY) -lt 40) {
  throw "Zone de travail trop petite pour faire un test de glisser significatif."
}

$cursorBefore = [System.Windows.Forms.Cursor]::Position
$pressed = $false
try {
  [DragTest]::SetCursorPos($centerX, $centerY) | Out-Null
  Start-Sleep -Milliseconds 250
  [DragTest]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
  $pressed = $true
  Start-Sleep -Milliseconds 150
  [DragTest]::SetCursorPos($destX, $destY) | Out-Null
  Start-Sleep -Milliseconds 500
  [DragTest]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
  $pressed = $false
  Start-Sleep -Milliseconds 250
  if ((Get-Orb) -eq [IntPtr]::Zero) { throw "La boule a disparu après le glisser." }

  $after = $script:orbRect
  $actualX = [int](($after.L + $after.R) / 2)
  $actualY = [int](($after.T + $after.B) / 2)
  $actualMoveX = $actualX - $centerX
  $actualMoveY = $actualY - $centerY
  $errorX = [Math]::Abs($actualMoveX - $moveX)
  $errorY = [Math]::Abs($actualMoveY - $moveY)
  "before={0},{1} size={2}x{3}" -f $before.L,$before.T,$width,$height
  "cursorDelta={0},{1} orbCenterDelta={2},{3} error={4},{5}" -f $moveX,$moveY,$actualMoveX,$actualMoveY,$errorX,$errorY
  "workArea={0},{1}..{2},{3}" -f $work.Left,$work.Top,$work.Right,$work.Bottom

  if ($after.L -lt $work.Left -or $after.T -lt $work.Top -or
      $after.R -gt $work.Right -or $after.B -gt $work.Bottom) {
    throw "La boule dépasse la zone de travail (barre des tâches incluse)."
  }
  if ($errorX -gt 35 -or $errorY -gt 35) {
    throw "Le centre de la boule ne suit pas suffisamment la souris."
  }
  "OK: glisser suivi, boule dans la zone de travail."
}
finally {
  if ($pressed) { [DragTest]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero) }
  if ((Get-Orb) -ne [IntPtr]::Zero) {
    $restoreX = [int](($before.L + $before.R) / 2)
    $restoreY = [int](($before.T + $before.B) / 2)
    $nowX = [int](($script:orbRect.L + $script:orbRect.R) / 2)
    $nowY = [int](($script:orbRect.T + $script:orbRect.B) / 2)
    [DragTest]::SetCursorPos($nowX, $nowY) | Out-Null
    Start-Sleep -Milliseconds 150
    [DragTest]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 100
    [DragTest]::SetCursorPos($restoreX, $restoreY) | Out-Null
    Start-Sleep -Milliseconds 350
    [DragTest]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 250
  }
  [DragTest]::SetCursorPos($cursorBefore.X, $cursorBefore.Y) | Out-Null
}
