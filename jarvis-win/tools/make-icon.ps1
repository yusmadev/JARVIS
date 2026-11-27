# Génère Assets\jarvis.ico : la boule plate, sur fond transparent, en 256 px.
Add-Type -AssemblyName System.Drawing

$size = 256
$bitmap = New-Object System.Drawing.Bitmap $size, $size
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.Clear([System.Drawing.Color]::Transparent)

$ball = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 243, 243, 241))
$graphics.FillEllipse($ball, 6, 6, 244, 244)

function New-Capsule([single]$x, [single]$y, [single]$w, [single]$h) {
  $path = New-Object System.Drawing.Drawing2D.GraphicsPath
  $r = $w / 2
  $path.AddArc($x, $y, $w, $w, 180, 180)
  $path.AddArc($x, $y + $h - $w, $w, $w, 0, 180)
  $path.CloseFigure()
  return $path
}

$ink = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 11, 11, 12))
foreach ($eye in @(@(148, 110), @(182, 102))) {
  $state = $graphics.Save()
  $graphics.TranslateTransform($eye[0], $eye[1])
  $graphics.RotateTransform(17)
  $capsule = New-Capsule (-11) (-27) 22 54
  $graphics.FillPath($ink, $capsule)
  $capsule.Dispose()
  $graphics.Restore($state)
}

$png = New-Object System.IO.MemoryStream
$bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
$graphics.Dispose()
$bitmap.Dispose()
$ball.Dispose()
$ink.Dispose()

$data = $png.ToArray()
$png.Dispose()

$assets = Join-Path (Split-Path -Parent $PSScriptRoot) "Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null
$target = Join-Path $assets "jarvis.ico"

$stream = [System.IO.File]::Create($target)
$writer = New-Object System.IO.BinaryWriter $stream
$writer.Write([uint16]0)          # réservé
$writer.Write([uint16]1)          # icône
$writer.Write([uint16]1)          # une image
$writer.Write([byte]0)            # largeur 256
$writer.Write([byte]0)            # hauteur 256
$writer.Write([byte]0)            # palette
$writer.Write([byte]0)            # réservé
$writer.Write([uint16]1)          # plans
$writer.Write([uint16]32)         # bits par pixel
$writer.Write([uint32]$data.Length)
$writer.Write([uint32]22)         # décalage des données
$writer.Write($data)
$writer.Flush()
$writer.Dispose()
$stream.Dispose()

Write-Output ("icône écrite : " + $target + " (" + ($data.Length + 22) + " octets)")
