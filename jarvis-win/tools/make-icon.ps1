# Génère l'identité de Jarvis : la boule au repos, celle du bureau.
# Le rendu vient de l'application elle-même (Jarvis.exe --icon), jamais d'un
# dessin parallèle en GDI+ : la marque de Windows et la boule ne peuvent pas
# diverger. Sort deux fichiers :
#   Assets\jarvis.ico         icône de l'exe, de la barre des tâches, de l'installateur
#   Assets\jarvis-icon.png    la marque dans la fenêtre (barre de titre, réponses, bulle)
#
# L'ancien logo (tuile bleue, « J » sérif et trait rouge) est abandonné : il ne
# montrait pas Jarvis, seulement une lettre.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "bin\Debug\net10.0-windows10.0.19041.0\Jarvis.exe"
if (-not (Test-Path $exe)) {
    throw "Construis d'abord l'application : dotnet build Jarvis.csproj -c Debug"
}

$assets = Join-Path $root "Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("jarvis-icon-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $temp | Out-Null

# Chaque taille est rendue à sa taille réelle : le vectoriel reste net, au lieu
# d'un grand PNG réduit qui bave à 16 px.
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @{}
foreach ($size in $sizes) {
    $png = Join-Path $temp ("orb-" + $size + ".png")
    # Jarvis.exe est une application graphique : PowerShell n'attend pas sa fin
    # avec « & », d'où -Wait (sinon le PNG n'existe pas encore au test suivant).
    Start-Process -FilePath $exe -ArgumentList @("--icon", $png, $size) -Wait
    if (-not (Test-Path $png)) { throw "Rendu manquant pour $size px" }
    $frames[$size] = [System.IO.File]::ReadAllBytes($png)
}

# Le PNG de l'interface : 256 px, transparent, posé tel quel dans la fenêtre.
[System.IO.File]::WriteAllBytes((Join-Path $assets "jarvis-icon.png"), $frames[256])

# L'ICO multi-tailles : Windows choisit la bonne selon barre des tâches, bureau,
# explorateur, gestionnaire de tâches.
$icoTarget = Join-Path $assets "jarvis.ico"
$out = [System.IO.File]::Create($icoTarget)
$writer = New-Object System.IO.BinaryWriter $out
$writer.Write([uint16]0)                 # réservé
$writer.Write([uint16]1)                 # type : icône
$writer.Write([uint16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
foreach ($size in $sizes) {
    $dimension = if ($size -ge 256) { 0 } else { $size }
    $writer.Write([byte]$dimension)      # largeur (0 = 256)
    $writer.Write([byte]$dimension)      # hauteur
    $writer.Write([byte]0)               # palette
    $writer.Write([byte]0)               # réservé
    $writer.Write([uint16]1)             # plans
    $writer.Write([uint16]32)            # bits par pixel
    $writer.Write([uint32]$frames[$size].Length)
    $writer.Write([uint32]$offset)
    $offset += $frames[$size].Length
}
foreach ($size in $sizes) { $writer.Write($frames[$size]) }
$writer.Flush(); $writer.Dispose(); $out.Dispose()

Remove-Item -Recurse -Force $temp
Write-Output ("icône écrite : " + (Join-Path $assets "jarvis-icon.png") + " et " + $icoTarget + " (" + $sizes.Count + " tailles)")
