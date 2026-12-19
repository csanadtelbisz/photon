# Development run: builds and starts Photon from source (needs the .NET 10 SDK).
$local = Join-Path $env:USERPROFILE '.dotnet'
if (Test-Path (Join-Path $local 'sdk')) {
    $env:DOTNET_ROOT = $local
    $env:PATH = "$local;$env:PATH"
}

dotnet run --project (Join-Path $PSScriptRoot 'src/Photon.App') @args
