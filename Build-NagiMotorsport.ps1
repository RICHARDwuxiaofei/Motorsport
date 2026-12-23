[CmdletBinding()]
param(
    [switch]$SkipRestore,
    [switch]$SkipTests,
    [switch]$SkipLauncher
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$dotnet = Join-Path $root '.tools/dotnet/dotnet.exe'
if (Test-Path -LiteralPath $dotnet) {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
} else {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'Install .NET 10 SDK (see global.json) before building.' }
    $dotnet = $cmd.Source
}
$npmCommand = Get-Command npm.cmd -ErrorAction SilentlyContinue
if (-not $npmCommand) { $npmCommand = Get-Command npm -ErrorAction SilentlyContinue }
$npm = if ($npmCommand) { $npmCommand.Source }
if (-not $npm) { throw 'Install Node.js 22+ and npm before building the web client.' }

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_NOLOGO = '1'
if (Test-Path -LiteralPath (Join-Path $root '.local/nuget')) {
    $env:DOTNET_CLI_HOME = Join-Path $root '.local/cli'
    $env:NUGET_PACKAGES = Join-Path $root '.local/nuget'
    $env:NUGET_HTTP_CACHE_PATH = Join-Path $root '.local/nuget-http'
}
if (Test-Path -LiteralPath (Join-Path $root '.local/npm-cache')) {
    $env:npm_config_cache = Join-Path $root '.local/npm-cache'
}

Push-Location -LiteralPath $root
try {
    $webDir = Join-Path $root 'src/Web'
    if (-not $SkipRestore -and -not (Test-Path -LiteralPath (Join-Path $webDir 'node_modules'))) {
        Write-Host '[1/3] Installing web dependencies...'
        & $npm ci --prefix src/Web --ignore-scripts --no-fund --no-audit
        if ($LASTEXITCODE) { throw 'Web dependency installation failed.' }
    }

    Write-Host '[2/3] Building web client...'
    & $npm --prefix src/Web run build
    if ($LASTEXITCODE) { throw 'Web build failed.' }

    Write-Host '[3/3] Building Nagi Motorsport server...'
    $stateFile = Join-Path $root '.local/nagi-server.json'
    if (Test-Path -LiteralPath $stateFile) {
        try {
            $running = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
            if ($running.pid -and (Get-Process -Id $running.pid -ErrorAction SilentlyContinue)) {
                throw "Nagi Motorsport is running (PID $($running.pid), port $($running.port)) and locks build outputs. Run .\Stop-NagiMotorsport.ps1 first."
            }
        } catch { if ($_.Exception.Message -like 'Nagi Motorsport is running*') { throw } }
    }
    if (-not $SkipRestore) {
        & $dotnet restore src/Server/Server.csproj --locked-mode
        if ($LASTEXITCODE) { throw '.NET restore failed.' }
    }
    & $dotnet build src/Server/Server.csproj -c Release --no-restore
    if ($LASTEXITCODE) { throw '.NET server build failed.' }

    if (-not $SkipLauncher) {
        if (Get-Process -Name 'NagiLauncher' -ErrorAction SilentlyContinue) {
            Write-Host '[Launcher] NagiLauncher.exe is running; skipping launcher rebuild (close it or pass -SkipLauncher).'
        } else {
            Write-Host '[Launcher] Building desktop launcher...'
            if (-not $SkipRestore) {
                & $dotnet restore src/Launcher/Launcher.csproj --locked-mode
                if ($LASTEXITCODE) { throw 'Launcher restore failed.' }
            }
            & $dotnet build src/Launcher/Launcher.csproj -c Release --no-restore
            if ($LASTEXITCODE) { throw 'Launcher build failed.' }
        }
    }

    if (-not $SkipTests) {
        Write-Host '[Verify] Running core automated checks...'
        if (-not $SkipRestore) {
            & $dotnet restore tests/Checks/Checks.csproj --locked-mode
            if ($LASTEXITCODE) { throw 'Test restore failed.' }
        }
        & $dotnet run --project tests/Checks -c Release --no-restore
        if ($LASTEXITCODE) { throw 'Automated checks failed.' }
    }

    Write-Host 'Build completed: src/Server/bin/Release/net10.0/NagiMotorsport.dll'
} finally {
    Pop-Location
}
