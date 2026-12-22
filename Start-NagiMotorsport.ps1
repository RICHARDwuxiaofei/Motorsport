[CmdletBinding()]
param(
    [switch]$Demo,
    [string]$Replay,
    [string]$Config,
    [string]$Data,
    [int]$Port,
    [switch]$Build,
    [switch]$NoBrowser,
    [switch]$AppWindow,
    [switch]$Foreground
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if ($Demo -and $Replay) { throw 'Cannot use -Demo and -Replay together.' }

$dotnet = Join-Path $root '.tools/dotnet/dotnet.exe'
if (Test-Path -LiteralPath $dotnet) {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
} else {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'Install .NET 10 SDK (see global.json) before starting.' }
    $dotnet = $cmd.Source
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$dll = Join-Path $root 'src/Server/bin/Release/net10.0/NagiMotorsport.dll'
$index = Join-Path $root 'src/Server/bin/Release/net10.0/wwwroot/index.html'
if ($Build -or -not (Test-Path -LiteralPath $dll) -or -not (Test-Path -LiteralPath $index)) {
    & (Join-Path $root 'Build-NagiMotorsport.ps1') -SkipTests
    if ($LASTEXITCODE) { throw 'Build failed.' }
}

$resolvedPort = 5279
$cfgFile = if ($Config) { $Config } else { Join-Path $root 'config/config.json' }
if (Test-Path -LiteralPath $cfgFile) {
    try {
        $parsed = Get-Content -LiteralPath $cfgFile -Raw | ConvertFrom-Json
        if ($parsed.port) { $resolvedPort = [int]$parsed.port }
    } catch { }
}
if ($env:NAGI_PORT) { $resolvedPort = [int]$env:NAGI_PORT }
if ($Port -gt 0) { $resolvedPort = $Port }

$stateDir = Join-Path $root '.local'
$stateFile = Join-Path $stateDir 'nagi-server.json'
if (Test-Path -LiteralPath $stateFile) {
    try {
        $prev = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
        if ($prev.pid -and (Get-Process -Id $prev.pid -ErrorAction SilentlyContinue)) {
            if ([int]$prev.port -eq $resolvedPort) {
                throw "Nagi Motorsport is already running (PID $($prev.pid), port $resolvedPort). Run Stop-NagiMotorsport.ps1 first."
            }
        }
    } catch [System.InvalidOperationException] { throw }
    catch { if ($_.Exception.Message -like 'Nagi Motorsport is already running*') { throw } }
}

$cliArgs = @($dll)
if ($Config) { $cliArgs += @('--config', $Config) }
if ($Data) { $cliArgs += @('--data', $Data) }
if ($Port -gt 0) { $cliArgs += @('--port', "$Port") }
if ($Demo) { $cliArgs += '--demo' }
if ($Replay) { $cliArgs += @('--replay', $Replay) }

$dashUrl = "http://127.0.0.1:$resolvedPort/dashboard"
$overlayUrl = "http://127.0.0.1:$resolvedPort/overlay"
$modeLabel = if ($Demo) { 'Demo' } elseif ($Replay) { 'Replay' } else { 'Practice' }

function Open-Dashboard([string]$Url, [switch]$Standalone) {
    if ($Standalone) {
        $browser = @(
            Join-Path ${env:ProgramFiles(x86)} 'Microsoft/Edge/Application/msedge.exe'
            Join-Path $env:ProgramFiles 'Microsoft/Edge/Application/msedge.exe'
            Join-Path $env:ProgramFiles 'Google/Chrome/Application/chrome.exe'
            Join-Path ${env:ProgramFiles(x86)} 'Google/Chrome/Application/chrome.exe'
        ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
        if ($browser) {
            Start-Process -FilePath $browser -ArgumentList "--app=$Url" | Out-Null
            return
        }
    }
    Start-Process $Url | Out-Null
}

if ($Foreground) {
    Write-Host "Starting Nagi Motorsport ($modeLabel) in foreground..."
    Write-Host "Dashboard : $dashUrl"
    Write-Host "Overlay   : $overlayUrl"
    Push-Location -LiteralPath $root
    try {
        & $dotnet @cliArgs
    } finally {
        Pop-Location
    }
    return
}

New-Item -ItemType Directory -Path $stateDir -Force | Out-Null
$stdout = Join-Path $stateDir 'server.out.log'
$stderr = Join-Path $stateDir 'server.err.log'
$proc = Start-Process -FilePath $dotnet -ArgumentList $cliArgs -WorkingDirectory $root `
    -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru

$ready = $false
$deadline = (Get-Date).AddSeconds(30)
while ((Get-Date) -lt $deadline) {
    if ($proc.HasExited) {
        $errText = if (Test-Path -LiteralPath $stderr) { (Get-Content -LiteralPath $stderr -Raw).Trim() } else { '' }
        throw "Nagi Motorsport exited during startup (code $($proc.ExitCode)). $errText"
    }
    try {
        $live = Invoke-RestMethod -Uri "http://127.0.0.1:$resolvedPort/api/live" -TimeoutSec 2
        if ($live.ready) { $ready = $true; break }
    } catch { }
    Start-Sleep -Milliseconds 250
}

if (-not $ready) {
    try { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue } catch { }
    throw "Timed out waiting for Nagi Motorsport on port $resolvedPort."
}

@{ pid = $proc.Id; port = $resolvedPort; mode = $modeLabel; startedUtc = (Get-Date).ToUniversalTime().ToString('o') } |
    ConvertTo-Json | Set-Content -LiteralPath $stateFile -Encoding utf8

Write-Host "Nagi Motorsport started ($modeLabel, PID $($proc.Id))"
Write-Host "Dashboard : $dashUrl"
Write-Host "Overlay   : $overlayUrl"
Write-Host "Stop      : .\Stop-NagiMotorsport.ps1"

if (-not $NoBrowser) {
    Open-Dashboard -Url $dashUrl -Standalone:$AppWindow
}
