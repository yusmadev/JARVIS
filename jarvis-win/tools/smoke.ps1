# Vérifie le parcours réel : la boule s'affiche, un clic ouvre la fenêtre, la boule se cache.
param([string]$Exe = "")

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Dpi {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[Dpi]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class Ui {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  public struct RECT { public int L; public int T; public int R; public int B; }
}
"@

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exe = $Exe
if (-not $exe) { $exe = Join-Path $root "publish\Jarvis.exe" }
if (-not (Test-Path $exe)) { $exe = Join-Path $root "bin\Release\net10.0-windows\Jarvis.exe" }

Get-Process Jarvis -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Start-Process -FilePath $exe | Out-Null
Start-Sleep -Seconds 7

$proc = Get-Process Jarvis -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $proc) { Write-Output "FAIL: process did not start"; exit 1 }
$target = [uint32]$proc.Id

function Get-Orb {
  $script:hit = [IntPtr]::Zero
  $script:rect = New-Object Ui+RECT
  $cb = [Ui+EnumProc]{
    param($h, $l)
    $winPid = [uint32]0
    [Ui]::GetWindowThreadProcessId($h, [ref]$winPid) | Out-Null
    if ($winPid -eq $target -and [Ui]::IsWindowVisible($h)) {
      $sb = New-Object System.Text.StringBuilder 128
      [Ui]::GetWindowText($h, $sb, 128) | Out-Null
      if ($sb.ToString() -eq "Jarvis") {
        $r = New-Object Ui+RECT
        [Ui]::GetWindowRect($h, [ref]$r) | Out-Null
        if (($r.R - $r.L) -lt 260) { $script:hit = $h; $script:rect = $r }
      }
    }
    return $true
  }
  [Ui]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
  return $script:hit
}

$orb = Get-Orb
if ($orb -eq [IntPtr]::Zero) { Write-Output "FAIL: orb window not visible"; exit 1 }
$cx = [int](($script:rect.L + $script:rect.R) / 2)
$cy = [int](($script:rect.T + $script:rect.B) / 2)
Write-Output ("orb visible at " + $script:rect.L + "," + $script:rect.T + " size " + ($script:rect.R - $script:rect.L))

[Ui]::SetCursorPos($cx, $cy) | Out-Null
Start-Sleep -Milliseconds 400
[Ui]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
# Un clic de 80 ms est trop court : la fenêtre rate l'appui et rien ne s'ouvre.
Start-Sleep -Milliseconds 250
[Ui]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Seconds 3

$stillOrb = Get-Orb
if ($stillOrb -ne [IntPtr]::Zero) { Write-Output "FAIL: orb still visible after click"; exit 1 }

$script:big = 0
$cb2 = [Ui+EnumProc]{
  param($h, $l)
  $winPid = [uint32]0
  [Ui]::GetWindowThreadProcessId($h, [ref]$winPid) | Out-Null
  if ($winPid -eq $target -and [Ui]::IsWindowVisible($h)) {
    $sb = New-Object System.Text.StringBuilder 128
    [Ui]::GetWindowText($h, $sb, 128) | Out-Null
    if ($sb.ToString() -eq "Jarvis") {
      $r = New-Object Ui+RECT
      [Ui]::GetWindowRect($h, [ref]$r) | Out-Null
      if (($r.R - $r.L) -gt 600) { $script:big = $r.R - $r.L }
    }
  }
  return $true
}
[Ui]::EnumWindows($cb2, [IntPtr]::Zero) | Out-Null

if ($script:big -eq 0) { Write-Output "FAIL: main window did not open"; exit 1 }
Write-Output ("OK: main window open (" + $script:big + " px), orb hidden")
exit 0
