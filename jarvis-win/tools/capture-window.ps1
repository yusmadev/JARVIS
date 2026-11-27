param([string]$Title = "Connexion", [string]$Out = "window.png")

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class Cap {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  public struct RECT { public int L; public int T; public int R; public int B; }
}
"@
[Cap]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null

$script:hit = [IntPtr]::Zero
$script:rect = New-Object Cap+RECT
$cb = [Cap+EnumProc]{
  param($h, $l)
  $sb = New-Object System.Text.StringBuilder 256
  [Cap]::GetWindowText($h, $sb, 256) | Out-Null
  if ($sb.ToString() -like ("*" + $Title + "*")) {
    $r = New-Object Cap+RECT
    [Cap]::GetWindowRect($h, [ref]$r) | Out-Null
    if (($r.R - $r.L) -gt 400) { $script:hit = $h; $script:rect = $r }
  }
  return $true
}
[Cap]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
if ($script:hit -eq [IntPtr]::Zero) { Write-Output "window not found"; exit 1 }

$w = $script:rect.R - $script:rect.L
$hgt = $script:rect.B - $script:rect.T
$bmp = New-Object System.Drawing.Bitmap $w, $hgt
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
[Cap]::PrintWindow($script:hit, $hdc, 2) | Out-Null
$g.ReleaseHdc($hdc)
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
Write-Output ("captured " + $w + "x" + $hgt + " -> " + $Out)
