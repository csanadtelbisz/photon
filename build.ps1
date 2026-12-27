# Builds a self-contained single-file Photon.exe into the repository root.
# Needs the .NET 10 SDK; the resulting exe needs nothing installed.
# Precompiled and uncompressed on purpose: it starts about 0.5 s faster, at the cost of a larger file.
param([string]$Runtime = 'win-x64')

$ErrorActionPreference = 'Stop'
$local = Join-Path $env:USERPROFILE '.dotnet'
if (Test-Path (Join-Path $local 'sdk')) {
    $env:DOTNET_ROOT = $local
    $env:PATH = "$local;$env:PATH"
}

$out = Join-Path $PSScriptRoot 'artifacts/publish'
dotnet publish (Join-Path $PSScriptRoot 'src/Photon.App') `
    -c Release -r $Runtime --self-contained `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:PublishReadyToRun=true `
    -p:DebugType=none `
    -o $out
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }

Copy-Item (Join-Path $out 'Photon.exe') (Join-Path $PSScriptRoot 'Photon.exe') -Force
Write-Host "Done: $(Join-Path $PSScriptRoot 'Photon.exe')"
