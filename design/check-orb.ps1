param([string]$Exe = "publish\Jarvis.exe")

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class W {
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

function Dump($proc, $label) {
  Write-Output "--- $label (alive=$(-not $proc.HasExited)) ---"
  $target = [uint32]$proc.Id
  $script:lines = @()
  $cb = [W+EnumProc]{
    param($h, $l)
    $winPid = [uint32]0
    [W]::GetWindowThreadProcessId($h, [ref]$winPid) | Out-Null
    if ($winPid -eq $target -and [W]::IsWindowVisible($h)) {
      $sb = New-Object System.Text.StringBuilder 128
      [W]::GetWindowText($h, $sb, 128) | Out-Null
      $r = New-Object W+RECT
      [W]::GetWindowRect($h, [ref]$r) | Out-Null
      $script:lines += ("visible title='{0}' rect={1},{2} {3}x{4}" -f $sb.ToString(), $r.L, $r.T, ($r.R - $r.L), ($r.B - $r.T))
    }
    return $true
  }
  [W]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
  $script:lines | ForEach-Object { Write-Output $_ }
  if ($script:lines.Count -eq 0) { Write-Output "(no visible window)" }
}

Get-Process Jarvis -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
$full = (Resolve-Path $Exe).Path
$proc = Start-Process -FilePath $full -PassThru
Start-Sleep -Seconds 8
Dump $proc "after start"

# Retrouve la petite fenêtre (la boule) et clique son centre.
$target = [uint32]$proc.Id
$script:best = $null
$cb = [W+EnumProc]{
  param($h, $l)
  $winPid = [uint32]0
  [W]::GetWindowThreadProcessId($h, [ref]$winPid) | Out-Null
  if ($winPid -eq $target -and [W]::IsWindowVisible($h)) {
    $sb = New-Object System.Text.StringBuilder 128
    [W]::GetWindowText($h, $sb, 128) | Out-Null
    $r = New-Object W+RECT
    [W]::GetWindowRect($h, [ref]$r) | Out-Null
    if (($r.R - $r.L) -lt 300) { $script:best = $r }
  }
  return $true
}
[W]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null

if ($null -eq $script:best) { Write-Output "no small window"; Dump $proc "after start, no orb"; exit 1 }
$cx = [int](($script:best.L + $script:best.R) / 2)
$cy = [int](($script:best.T + $script:best.B) / 2)
Write-Output "click at $cx,$cy"
[W]::SetCursorPos($cx, $cy) | Out-Null
Start-Sleep -Milliseconds 400
[W]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 250
[W]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Seconds 3
Dump $proc "after click"
