# Construit Jarvis.exe : un seul fichier natif, sans Python ni runtime à installer.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnet = Join-Path (Split-Path -Parent $root) ".dotnet\dotnet.exe"

if (-not (Test-Path $dotnet)) {
    $dotnet = "dotnet"
}

Push-Location $root
try {
    & $dotnet publish Jarvis.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -o publish
    Write-Host ""
    Get-ChildItem (Join-Path $root "publish") | Format-Table Name, Length -AutoSize
}
finally {
    Pop-Location
}
