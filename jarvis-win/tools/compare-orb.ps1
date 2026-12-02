param(
  [Parameter(Mandatory = $true)][string]$Reference,
  [Parameter(Mandatory = $true)][string]$Candidate
)
# Compare deux captures de boule de meme taille (228 x 228 px : fenetre de
# 152 DIP a 150 %). Ecarte les yeux et le liseré, puis donne l'ecart par canal
# dans le corps et la luminance moyenne de la zone de reflet.
Add-Type -AssemblyName System.Drawing

$refBitmap = New-Object System.Drawing.Bitmap (Resolve-Path $Reference).Path
$candBitmap = New-Object System.Drawing.Bitmap (Resolve-Path $Candidate).Path

if ($refBitmap.Width -ne $candBitmap.Width -or $refBitmap.Height -ne $candBitmap.Height) {
  "Tailles differentes : {0}x{1} contre {2}x{3}" -f $refBitmap.Width, $refBitmap.Height, $candBitmap.Width, $candBitmap.Height
  exit 1
}

$cx = 114.0
$cy = 114.0
$body = 76.0
$sx = $cx - $body + 0.34 * (2 * $body)
$sy = $cy - $body + 0.26 * (2 * $body)
$shineRadius = 0.20 * $body

$count = 0
$sumR = 0.0; $sumG = 0.0; $sumB = 0.0
$maxR = 0; $maxG = 0; $maxB = 0
$hitR = 0.0; $hitG = 0.0; $hitB = 0.0; $hitCount = 0
$hitRef = 0.0; $hitNew = 0.0

for ($y = 40; $y -lt 190; $y++) {
  for ($x = 40; $x -lt 190; $x++) {
    $dx = $x - $cx
    $dy = $y - $cy
    if ([Math]::Sqrt($dx * $dx + $dy * $dy) -gt $body - 6) { continue }
    $eye = $false
    foreach ($eyeX in @(89, 139)) {
      if ($x -ge ($eyeX - 12) -and $x -le ($eyeX + 12) -and $y -ge 71 -and $y -le 132) { $eye = $true }
    }
    if ($eye) { continue }

    $a = $refBitmap.GetPixel($x, $y)
    $b = $candBitmap.GetPixel($x, $y)
    $dr = [Math]::Abs($a.R - $b.R)
    $dg = [Math]::Abs($a.G - $b.G)
    $db = [Math]::Abs($a.B - $b.B)
    $sumR += $dr; $sumG += $dg; $sumB += $db
    $count++
    $maxR = [Math]::Max($maxR, $dr)
    $maxG = [Math]::Max($maxG, $dg)
    $maxB = [Math]::Max($maxB, $db)

    $sdx = $x - $sx
    $sdy = $y - $sy
    if (($sdx * $sdx + $sdy * $sdy) -lt ($shineRadius * $shineRadius)) {
      $hitRef += 0.2126 * $a.R + 0.7152 * $a.G + 0.0722 * $a.B
      $hitNew += 0.2126 * $b.R + 0.7152 * $b.G + 0.0722 * $b.B
      $hitR += $b.R - $a.R; $hitG += $b.G - $a.G; $hitB += $b.B - $a.B
      $hitCount++
    }
  }
}

"Reference : $Reference"
"Candidat  : $Candidate"
"Corps     : $count px, ecart moyen {0:N2}/{1:N2}/{2:N2}, ecart max {3}/{4}/{5}" -f ($sumR / $count), ($sumG / $count), ($sumB / $count), $maxR, $maxG, $maxB
if ($hitCount -gt 0) {
  "Reflet    : $hitCount px, luminance {0:N1} -> {1:N1} ({2:+0.0;-0.0} %), ecart moyen {3:N2}/{4:N2}/{5:N2}" -f ($hitRef / $hitCount), ($hitNew / $hitCount), (($hitNew - $hitRef) / $hitRef * 100), ($hitR / $hitCount), ($hitG / $hitCount), ($hitB / $hitCount)
}

$refBitmap.Dispose()
$candBitmap.Dispose()
