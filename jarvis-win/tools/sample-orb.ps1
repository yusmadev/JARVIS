param(
  [string]$Folder = "captures/final",
  [string]$Filter = "orb-repos.png",
  [int]$Tolerance = 6
)
# Echantillonne les cinq points de controle du brief sur une capture de boule
# de 228 x 228 px (fenetre de 152 DIP a 150 %, corps de 152 px, centre 114,114)
# et compare aux couleurs mesurees sur la capture d'origine. La tolerance du
# brief est de 6 par canal RVB.
# Script volontairement en ASCII : PowerShell 5.1 lit les fichiers sans BOM en
# ANSI, et un tiret cadratin y casse les chaines de caractere.
Add-Type -AssemblyName System.Drawing

$points = @(
  @{ Name = "gauche";     X = 76;  Y = 114; R = 41; G = 85;  B = 163 },
  @{ Name = "centre";     X = 114; Y = 102; R = 47; G = 96;  B = 168 },
  @{ Name = "haut";       X = 114; Y = 79;  R = 61; G = 99;  B = 168 },
  @{ Name = "bas";        X = 114; Y = 149; R = 55; G = 114; B = 175 },
  @{ Name = "bas droite"; X = 144; Y = 144; R = 41; G = 99;  B = 157 }
)

Get-ChildItem -Path $Folder -Filter $Filter | Sort-Object Name | ForEach-Object {
  $bitmap = [System.Drawing.Bitmap]::FromFile($_.FullName)
  try {
    $worst = 0
    $lines = foreach ($point in $points) {
      $pixel = $bitmap.GetPixel($point.X, $point.Y)
      $dR = $pixel.R - $point.R
      $dG = $pixel.G - $point.G
      $dB = $pixel.B - $point.B
      $worst = [Math]::Max($worst, [Math]::Max([Math]::Abs($dR), [Math]::Max([Math]::Abs($dG), [Math]::Abs($dB))))
      "  {0,-11} #{1:X2}{2:X2}{3:X2}  ecart {4,4},{5,4},{6,4}" -f $point.Name, $pixel.R, $pixel.G, $pixel.B, $dR, $dG, $dB
    }
    $verdict = if ($worst -le $Tolerance) { "conforme" } else { "HORS TOLERANCE" }
    "{0} ({1}x{2}) : ecart maximal {3} / {4} - {5}" -f $_.Name, $bitmap.Width, $bitmap.Height, $worst, $Tolerance, $verdict
    $lines
  }
  finally {
    $bitmap.Dispose()
  }
}
