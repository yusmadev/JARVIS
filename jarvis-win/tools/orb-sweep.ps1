param(
  [string]$Exe = "bin/Debug/net10.0-windows10.0.19041.0/Jarvis.exe",
  [string]$State = "orb-repos"
)
# Balaye l'angle du dégradé et mesure l'écart avec la capture d'origine.
Add-Type -AssemblyName System.Drawing

$reference = @(
  @{ X = 76; Y = 114; R = 41; G = 85; B = 163 },
  @{ X = 114; Y = 102; R = 47; G = 96; B = 168 },
  @{ X = 114; Y = 79; R = 61; G = 99; B = 168 },
  @{ X = 114; Y = 149; R = 55; G = 114; B = 175 },
  @{ X = 144; Y = 144; R = 41; G = 99; B = 157 }
)

$folder = Join-Path $env:TEMP "orb-angles"
New-Item -ItemType Directory -Force -Path $folder | Out-Null
$env:JARVIS_THEME = "light"
$env:JARVIS_ORB_SIZE = "152"
$env:JARVIS_ORB_STILL = "1"

foreach ($angle in 0..23 | ForEach-Object { $_ * 15 }) {
  $env:JARVIS_ORB_ANGLE = "$angle"
  $path = Join-Path $folder "$State-$angle.png"
  Start-Process -FilePath $Exe -ArgumentList "--snapshot", $path -Wait -WindowStyle Hidden
  $bitmap = [System.Drawing.Bitmap]::FromFile($path)
  try {
    $delta = 0
    foreach ($point in $reference) {
      $pixel = $bitmap.GetPixel($point.X, $point.Y)
      $delta += [Math]::Abs($pixel.R - $point.R) + [Math]::Abs($pixel.G - $point.G) + [Math]::Abs($pixel.B - $point.B)
    }
    "{0,4}°  écart={1}" -f $angle, $delta
  }
  finally {
    $bitmap.Dispose()
  }
}
