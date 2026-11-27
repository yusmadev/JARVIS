# Vérifie que la boule reste visible au-dessus d'une fenêtre plein écran "toujours au-dessus".
# Le script se déclare DPI-aware : sinon les coordonnées et la capture sont virtualisées.
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class Dpi {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
}
"@
[Dpi]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class Fs {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  public struct RECT { public int L; public int T; public int R; public int B; }
}
"@

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exe = Join-Path $root "bin\Release\net10.0-windows\Jarvis.exe"
Get-Process Jarvis -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Start-Process -FilePath $exe | Out-Null
Start-Sleep -Seconds 5

$jarvis = Get-Process Jarvis -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $jarvis) { Write-Output "FAIL: Jarvis not running"; exit 1 }
$target = [uint32]$jarvis.Id

function Get-OrbRect {
  $script:orb = [IntPtr]::Zero
  $script:rect = New-Object Fs+RECT
  $cb = [Fs+EnumProc]{
    param($h, $l)
    $winPid = [uint32]0
    [Fs]::GetWindowThreadProcessId($h, [ref]$winPid) | Out-Null
    if ($winPid -eq $target -and [Fs]::IsWindowVisible($h)) {
      $sb = New-Object System.Text.StringBuilder 64
      [Fs]::GetWindowText($h, $sb, 64) | Out-Null
      if ($sb.ToString() -eq "Jarvis") {
        $r = New-Object Fs+RECT
        [Fs]::GetWindowRect($h, [ref]$r) | Out-Null
        if (($r.R - $r.L) -lt 260) { $script:orb = $h; $script:rect = $r }
      }
    }
    return $true
  }
  [Fs]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
  return $script:orb
}

if ((Get-OrbRect) -eq [IntPtr]::Zero) { Write-Output "FAIL: orb not visible before test"; exit 1 }
$cx = [int](($script:rect.L + $script:rect.R) / 2)
$cy = [int](($script:rect.T + $script:rect.B) / 2)

# Fenêtre plein écran noire, "toujours au-dessus", ouverte APRÈS Jarvis.
$formScript = @'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Dpi2 { [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v); }
"@
[Dpi2]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
$f = New-Object System.Windows.Forms.Form
$f.FormBorderStyle = "None"
$f.WindowState = "Maximized"
$f.TopMost = $true
$f.BackColor = [System.Drawing.Color]::Black
$f.ShowInTaskbar = $false
[System.Windows.Forms.Application]::Run($f)
'@
$fs = Start-Process powershell -PassThru -ArgumentList "-STA", "-NoProfile", "-WindowStyle", "Hidden", "-Command", $formScript
Start-Sleep -Seconds 4

$bmp = New-Object System.Drawing.Bitmap 1, 1
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($cx, $cy, 0, 0, (New-Object System.Drawing.Size 1, 1))
$pixel = $bmp.GetPixel(0, 0)
$g.Dispose()
$bmp.Dispose()

Write-Output ("orb rect = " + $script:rect.L + "," + $script:rect.T + " -> " + $script:rect.R + "," + $script:rect.B)
Write-Output ("pixel at orb center (" + $cx + "," + $cy + ") = R" + $pixel.R + " G" + $pixel.G + " B" + $pixel.B)

$visible = $pixel.R -gt 200 -and $pixel.G -gt 200 -and $pixel.B -gt 200
$orbAfter = Get-OrbRect
if ($fs -and -not $fs.HasExited) { Stop-Process -Id $fs.Id -Force }
if ($visible -and $orbAfter -ne [IntPtr]::Zero) {
  Write-Output "OK: boule visible au-dessus du plein écran (fenêtre still visible)"
  exit 0
}
Write-Output "FAIL: la boule est masquée par le plein écran"
exit 1
