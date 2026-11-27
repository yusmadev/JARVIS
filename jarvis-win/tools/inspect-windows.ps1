param([string]$Name = "Jarvis")

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class Win {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  public struct RECT { public int L; public int T; public int R; public int B; }
}
"@

$procs = @(Get-Process $Name -ErrorAction SilentlyContinue)
if ($procs.Count -eq 0) { Write-Output "$Name not running"; exit }
foreach ($p in $procs) {
  Write-Output ("pid=" + $p.Id + " session=" + $p.SessionId + " mainHwnd=" + $p.MainWindowHandle + " title='" + $p.MainWindowTitle + "' threads=" + $p.Threads.Count)
}

$ids = $procs | ForEach-Object { [uint32]$_.Id }
$script:found = 0
$script:lines = @()
$callback = [Win+EnumProc]{
  param($h, $l)
  $winPid = [uint32]0
  [Win]::GetWindowThreadProcessId($h, [ref]$winPid) | Out-Null
  if ($ids -contains $winPid) {
    $sb = New-Object System.Text.StringBuilder 256
    [Win]::GetWindowText($h, $sb, 256) | Out-Null
    $r = New-Object Win+RECT
    [Win]::GetWindowRect($h, [ref]$r) | Out-Null
    $script:found++
    $script:lines += ("hwnd={0} visible={1} title='{2}' rect={3},{4},{5},{6}" -f $h, [Win]::IsWindowVisible($h), $sb.ToString(), $r.L, $r.T, $r.R, $r.B)
  }
  return $true
}
[Win]::EnumWindows($callback, [IntPtr]::Zero) | Out-Null
$script:lines | ForEach-Object { Write-Output $_ }
Write-Output ("windowCount=" + $script:found)
