[CmdletBinding()]
param([string]$SimHubDir = $env:SIMHUB_DIR, [switch]$BuildOnly, [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
if (-not $SimHubDir) {
    $SimHubDir = @([Environment]::GetFolderPath('ProgramFilesX86'), [Environment]::GetFolderPath('ProgramFiles')) |
        ForEach-Object { Join-Path $_ 'SimHub' } |
        Where-Object { Test-Path -LiteralPath (Join-Path $_ 'SimHub.Plugins.dll') } | Select-Object -First 1
}
if (-not $SimHubDir -or -not (Test-Path -LiteralPath (Join-Path $SimHubDir 'GameReaderCommon.dll'))) {
    throw 'SimHub was not found. Pass -SimHubDir or skip this optional bridge for EVO.'
}
$SimHubDir = (Resolve-Path -LiteralPath $SimHubDir).Path
$target = Join-Path $SimHubDir 'Nagi.Motorsport.Plugin.dll'
if (-not $BuildOnly -and (Get-Process -Name SimHubWPF -ErrorAction SilentlyContinue)) {
    throw 'Close SimHub before changing the bridge.'
}
$backup = Join-Path $PSScriptRoot '.local/bridge-backups'
if ($Uninstall) {
    if (Test-Path -LiteralPath $target) {
        New-Item -ItemType Directory -Path $backup -Force | Out-Null
        Move-Item -LiteralPath $target -Destination (Join-Path $backup ("removed-" + [guid]::NewGuid().ToString('N') + ".dll"))
    }
    return
}
$dotnet = Join-Path $PSScriptRoot '.tools/dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = (Get-Command dotnet.exe).Source }
Push-Location -LiteralPath $PSScriptRoot
try {
    & $dotnet build src/SimHubBridge/SimHubBridge.csproj -c Release "-p:SimHubDir=$SimHubDir" -p:RestoreLockedMode=true
    if ($LASTEXITCODE) { throw 'Install the .NET Framework 4.8 Developer Pack and verify SimHub references.' }
    $compiled = Join-Path $PSScriptRoot 'src/SimHubBridge/bin/Release/net48/Nagi.Motorsport.Plugin.dll'
    if ($BuildOnly) { Write-Host 'Build verified. SimHub was not changed.'; return }
    if (-not (Test-Path -LiteralPath (Join-Path $SimHubDir 'SimHubWPF.exe'))) { throw 'Invalid SimHub root.' }
    if (Test-Path -LiteralPath $target) {
        New-Item -ItemType Directory -Path $backup -Force | Out-Null
        Copy-Item -LiteralPath $target -Destination (Join-Path $backup ("previous-" + [guid]::NewGuid().ToString('N') + ".dll"))
    }
    Copy-Item -LiteralPath $compiled -Destination $target -Force
    if ((Get-FileHash -LiteralPath $compiled).Hash -ne (Get-FileHash -LiteralPath $target).Hash) { throw 'Copy mismatch.' }
    Write-Host 'Enable Nagi Motorsport Bridge at the next SimHub start.'
} finally { Pop-Location }
