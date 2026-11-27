param([string]$Exe = "$env:LOCALAPPDATA\Jarvis\Jarvis.exe")

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class AltTabCheck {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
  public const uint GW_OWNER = 4;
  public const int GWL_EXSTYLE = -20;
  public const int WS_EX_TOOLWINDOW = 0x80;
  public const int WS_EX_APPWINDOW = 0x40000;
}
"@

$exePath = (Resolve-Path $Exe).Path
$process = Get-Process Jarvis -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exePath } | Select-Object -First 1
if (-not $process) { throw "L'application installée ne tourne pas : $exePath" }
$targetPid = [uint32]$process.Id
$script:found = @()
$callback = [AltTabCheck+EnumProc]{
  param($handle, $state)
  $windowPid = [uint32]0
  [AltTabCheck]::GetWindowThreadProcessId($handle, [ref]$windowPid) | Out-Null
  if ($windowPid -eq $targetPid -and [AltTabCheck]::IsWindowVisible($handle)) {
    $title = New-Object System.Text.StringBuilder 128
    [AltTabCheck]::GetWindowText($handle, $title, 128) | Out-Null
    $style = [AltTabCheck]::GetWindowLong($handle, [AltTabCheck]::GWL_EXSTYLE)
    $owner = [AltTabCheck]::GetWindow($handle, [AltTabCheck]::GW_OWNER)
    $script:found += [pscustomobject]@{ Title=$title.ToString(); Style=$style; Owner=$owner; Hwnd=$handle }
  }
  return $true
}
[AltTabCheck]::EnumWindows($callback, [IntPtr]::Zero) | Out-Null
$script:found | Format-Table Title,Hwnd,Owner,@{N='ToolWindow';E={($_.Style -band [AltTabCheck]::WS_EX_TOOLWINDOW) -ne 0}},@{N='AppWindow';E={($_.Style -band [AltTabCheck]::WS_EX_APPWINDOW) -ne 0}} -AutoSize
$orb = $script:found | Where-Object { $_.Title -eq "Jarvis" -and ($_.Style -band [AltTabCheck]::WS_EX_TOOLWINDOW) -ne 0 }
if (-not $orb) { throw "La boule Jarvis n'est pas une fenêtre TOOLWINDOW visible." }
if (($orb.Style -band [AltTabCheck]::WS_EX_APPWINDOW) -ne 0) { throw "La boule porte APPWINDOW et pourrait apparaître dans Alt+Tab." }
"OK: boule marquée TOOLWINDOW, exclue de la liste Alt+Tab."
