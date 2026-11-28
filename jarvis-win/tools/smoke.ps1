# Vérifie le parcours réel : la boule s'affiche, un clic ouvre la fenêtre, la boule se cache.
param([string]$Exe = "")

# Pas de conscience DPI ici : un processus conscient reçoit les rectangles en
# pixels physiques mais place le curseur avec la même valeur, et sur un écran à
# 150 % le clic tombait à côté une fois sur trois. En coordonnées virtualisées,
# le rectangle et le curseur parlent la même langue.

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

# Attend que la boule soit posée. Elle apparaît d'abord à sa position de
# création puis rejoint celle enregistrée : un clic arrivé pendant ce
# déménagement tombait à côté, et le test échouait au hasard.
$stable = 0
for ($i = 0; $i -lt 20 -and $stable -lt 2; $i++) {
  $previousLeft = $script:rect.L
  $previousTop = $script:rect.T
  Start-Sleep -Milliseconds 300
  $again = Get-Orb
  if ($again -eq [IntPtr]::Zero) { break }
  if ($script:rect.L -eq $previousLeft -and $script:rect.T -eq $previousTop) { $stable++ } else { $stable = 0 }
}
if ($stable -lt 2) { Write-Output "WARN: position de la boule instable" }

$cx = [int](($script:rect.L + $script:rect.R) / 2)
$cy = [int](($script:rect.T + $script:rect.B) / 2)
Write-Output ("orb visible at " + $script:rect.L + "," + $script:rect.T + " size " + ($script:rect.R - $script:rect.L))

# Le curseur part d'ailleurs puis rejoint la boule : un curseur déjà posé
# dessus ne produit aucun déplacement, et WPF n'a alors jamais vu la souris
# entrer — le clic suivant partait dans le vide. Un vrai geste commence
# toujours par un déplacement.
[Ui]::SetCursorPos([int]([Math]::Max(4, $script:rect.L - 220)), $cy) | Out-Null
Start-Sleep -Milliseconds 300
[Ui]::SetCursorPos($cx, $cy) | Out-Null
Start-Sleep -Milliseconds 400

# Un clic, un seul. Aucune reprise : si le clic ne suffit pas, le test échoue.
[Ui]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
# Un clic de 80 ms est trop court : la fenêtre rate l'appui et rien ne s'ouvre.
Start-Sleep -Milliseconds 200
[Ui]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)

# La fenêtre met quelques dixièmes de seconde à apparaître : on la cherche
# pendant dix secondes plutôt que de conclure sur un instantané unique.
$script:big = 0
$sw = [Diagnostics.Stopwatch]::StartNew()
while ($script:big -eq 0 -and $sw.Elapsed.TotalSeconds -lt 10) {
  # Une énumération neuve à chaque essai : un délégué réutilisé finit par
  # rendre une liste vide, et le test concluait à tort que rien ne s'ouvrait.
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
  if ($script:big -eq 0) { Start-Sleep -Milliseconds 200 }
}

if ($script:big -eq 0) { Write-Output "FAIL: main window did not open after one click"; exit 1 }
if ((Get-Orb) -ne [IntPtr]::Zero) { Write-Output "FAIL: orb still visible after click"; exit 1 }
Write-Output ("OK: main window open (" + $script:big + " px) apres un seul clic, orb hidden")
exit 0
