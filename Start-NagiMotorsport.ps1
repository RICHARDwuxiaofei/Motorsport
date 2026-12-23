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
. (Join-Path $root 'scripts/ServerProcess.ps1')
if ($Demo -and $Replay) { throw 'Cannot use -Demo and -Replay together.' }
if ($PSBoundParameters.ContainsKey('Replay') -and [string]::IsNullOrWhiteSpace($Replay)) { throw 'Choose a replay file or folder.' }
foreach ($name in @('Config', 'Data', 'Replay')) {
    $value = Get-Variable -Name $name -ValueOnly
    if ($value) { Set-Variable -Name $name -Value $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($value) }
}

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
if ($Build -or -not (Test-Path -LiteralPath $dll) -or -not (Test-Path -LiteralPath $index) -or
    (Get-Item -LiteralPath (Join-Path $root 'src/Server/Api.cs')).LastWriteTimeUtc -gt (Get-Item -LiteralPath $dll).LastWriteTimeUtc) {
    & (Join-Path $root 'Build-NagiMotorsport.ps1') -SkipTests
    if ($LASTEXITCODE) { throw 'Build failed.' }
}

$resolvedPort = 5279
$cfgFile = if ($Config) { $Config } else { Join-Path $root 'config/config.json' }
if (Test-Path -LiteralPath $cfgFile) {
    try {
        $parsed = Get-Content -LiteralPath $cfgFile -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($parsed.port) { $resolvedPort = [int]$parsed.port }
    } catch { throw 'Cannot read configuration. Repair it before starting the service.' }
}
if ($env:NAGI_PORT) { $resolvedPort = [int]$env:NAGI_PORT }
if ($Port -gt 0) { $resolvedPort = $Port }

$stateDir = Join-Path $root '.local'
$stateFile = Join-Path $stateDir 'nagi-server.json'
if ($resolvedPort -lt 1024 -or $resolvedPort -gt 65535) { throw 'Invalid server port.' }
$prev = Read-NagiState $stateFile
if (Get-NagiTrackedProcess $prev) {
    throw "Nagi Motorsport is already running on port $($prev.port). Stop it before changing ports."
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
$commandLine = ($cliArgs | ForEach-Object { ConvertTo-NagiArgument $_ }) -join ' '
$proc = Start-Process -FilePath $dotnet -ArgumentList $commandLine -WorkingDirectory $root `
    -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru

$ready = $false
$deadline = (Get-Date).AddSeconds(30)
while ((Get-Date) -lt $deadline) {
    if ($proc.HasExited) {
        $errText = if (Test-Path -LiteralPath $stderr) { ([string](Get-Content -LiteralPath $stderr -Raw)).Trim() } else { '' }
        throw "Nagi Motorsport exited during startup (code $($proc.ExitCode)). $errText"
    }
    try {
        $live = Get-NagiIdentity $resolvedPort
        if ($live.ready -and $live.pid -eq $proc.Id -and $live.mode -eq $modeLabel) { $ready = $true; break }
    } catch { }
    Start-Sleep -Milliseconds 250
}

if (-not $ready) {
    try { if (-not $proc.HasExited) { $proc.Kill() } } catch { }
    throw "Timed out waiting for Nagi Motorsport on port $resolvedPort."
}

$state = @{ pid = $proc.Id; port = $resolvedPort; mode = $modeLabel; instance = $live.instance
    startFileTime = $proc.StartTime.ToFileTimeUtc().ToString(); executable = $proc.Path }
$tmp = "$stateFile.$($proc.Id).tmp"
[IO.File]::WriteAllText($tmp, ($state | ConvertTo-Json))
if ([IO.File]::Exists($stateFile)) { [IO.File]::Replace($tmp, $stateFile, $null) }
else { [IO.File]::Move($tmp, $stateFile) }

Write-Host "Nagi Motorsport started ($modeLabel, PID $($proc.Id))"
Write-Host "Dashboard : $dashUrl"
Write-Host "Overlay   : $overlayUrl"
Write-Host "Stop      : .\Stop-NagiMotorsport.ps1"

if (-not $NoBrowser) {
    Open-Dashboard -Url $dashUrl -Standalone:$AppWindow
}
