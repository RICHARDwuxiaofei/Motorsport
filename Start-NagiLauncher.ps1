[CmdletBinding()]
param(
    [switch]$Build
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$dotnet = Join-Path $root '.tools/dotnet/dotnet.exe'
if (Test-Path -LiteralPath $dotnet) {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
} else {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'Install .NET 10 SDK (see global.json) before starting the launcher.' }
    $dotnet = $cmd.Source
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
if (Test-Path -LiteralPath (Join-Path $root '.local/nuget')) {
    $env:DOTNET_CLI_HOME = Join-Path $root '.local/cli'
    $env:NUGET_PACKAGES = Join-Path $root '.local/nuget'
    $env:NUGET_HTTP_CACHE_PATH = Join-Path $root '.local/nuget-http'
}

$exe = Join-Path $root 'src/Launcher/bin/Release/net10.0-windows/NagiLauncher.exe'
if ($Build -or -not (Test-Path -LiteralPath $exe)) {
    & $dotnet build (Join-Path $root 'src/Launcher/Launcher.csproj') -c Release
    if ($LASTEXITCODE) { throw 'Launcher build failed.' }
}

Start-Process -FilePath $exe -WorkingDirectory $root | Out-Null
