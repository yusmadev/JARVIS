param(
  [string]$Folder = "captures/avant-apres",
  [string]$Filter = "orb-*.png"
)
# Échantillonne les cinq points du brief (étape 1.5) sur les captures de boule
# de 228 x 228 px : centre (114, 114), corps de 152 px de diamètre.
Add-Type -AssemblyName System.Drawing

$points = @(
  @{ Name = "gauche";      X = 76;  Y = 114 },
  @{ Name = "centre";      X = 114; Y = 102 },
  @{ Name = "haut";        X = 114; Y = 79  },
  @{ Name = "bas";         X = 114; Y = 149 },
  @{ Name = "bas droite";  X = 144; Y = 144 }
)

Get-ChildItem -Path $Folder -Filter $Filter | Sort-Object Name | ForEach-Object {
  $bitmap = [System.Drawing.Bitmap]::FromFile($_.FullName)
  try {
    $values = foreach ($point in $points) {
      $pixel = $bitmap.GetPixel($point.X, $point.Y)
      "{0}=#{1:X2}{2:X2}{3:X2}" -f $point.Name, $pixel.R, $pixel.G, $pixel.B
    }
    "{0} ({1}x{2}) : {3}" -f $_.Name, $bitmap.Width, $bitmap.Height, ($values -join "  ")
  }
  finally {
    $bitmap.Dispose()
  }
}
