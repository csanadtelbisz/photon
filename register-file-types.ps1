$ErrorActionPreference = 'Stop'
$appPath = Join-Path $PSScriptRoot 'Photon.exe'
if (-not (Test-Path -LiteralPath $appPath)) { throw "Photon.exe was not found at $appPath. Run build.ps1 first." }

$extensions = @(
    '.jpg', '.jpeg', '.jpe', '.jfif', '.png', '.gif', '.bmp', '.tif', '.tiff',
    '.webp', '.heic', '.heif', '.avif', '.pdf', '.mp4', '.m4v', '.mpg', '.mpeg',
    '.avi', '.mov', '.hevc', '.h265'
)
$appKey = 'HKCU:\Software\Classes\Applications\Photon.exe'
$capabilityKey = 'HKCU:\Software\Photon\Capabilities'
$command = '"' + $appPath + '" "%1"'

New-Item -Path "$appKey\shell\open\command" -Force | Out-Null
Set-Item -Path "$appKey\shell\open\command" -Value $command
$supportedKey = New-Item -Path "$appKey\SupportedTypes" -Force
New-Item -Path $capabilityKey -Force | Out-Null
New-ItemProperty -Path $capabilityKey -Name ApplicationName -Value 'Photon' -PropertyType String -Force | Out-Null
New-ItemProperty -Path $capabilityKey -Name ApplicationDescription -Value 'Photon photo and video viewer' -PropertyType String -Force | Out-Null
$associations = New-Item -Path "$capabilityKey\FileAssociations" -Force

foreach ($extension in $extensions) {
    New-ItemProperty -Path $supportedKey.PSPath -Name $extension -Value '' -PropertyType String -Force | Out-Null
    $progId = "Photon$extension"
    New-ItemProperty -Path $associations.PSPath -Name $extension -Value $progId -PropertyType String -Force | Out-Null
    $progKey = "HKCU:\Software\Classes\$progId"
    New-Item -Path "$progKey\DefaultIcon" -Force | Out-Null
    Set-Item -Path $progKey -Value "Photon $($extension.TrimStart('.').ToUpperInvariant()) file"
    Set-Item -Path "$progKey\DefaultIcon" -Value "`"$appPath`",0"
    New-Item -Path "$progKey\shell\open\command" -Force | Out-Null
    Set-Item -Path "$progKey\shell\open\command" -Value $command
}

New-Item -Path 'HKCU:\Software\RegisteredApplications' -Force | Out-Null
New-ItemProperty -Path 'HKCU:\Software\RegisteredApplications' -Name 'Photon' -Value 'Software\Photon\Capabilities' -PropertyType String -Force | Out-Null
Write-Host 'Photon is registered as an app for its supported file types. Choose it under Windows Settings > Apps > Default apps.'
