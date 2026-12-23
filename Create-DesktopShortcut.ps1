[CmdletBinding()]
param(
    [string]$ShortcutName = 'Nagi Motorsport',
    [switch]$ForceScriptTarget
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$dotnet = Join-Path $root '.tools/dotnet/dotnet.exe'
if (Test-Path -LiteralPath $dotnet) {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
} else {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'Install .NET 10 SDK (see global.json) before creating the desktop shortcut.' }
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
if (-not (Test-Path -LiteralPath $exe)) {
    Write-Host 'Building Nagi Motorsport Launcher...'
    & $dotnet build (Join-Path $root 'src/Launcher/Launcher.csproj') -c Release
    if ($LASTEXITCODE) { throw 'Launcher build failed.' }
}

$localDir = Join-Path $root '.local'
New-Item -ItemType Directory -Path $localDir -Force | Out-Null
$iconPath = Join-Path $localDir 'nagi-motorsport.ico'
$icoProc = Start-Process -FilePath $exe -ArgumentList ('--write-ico "' + $iconPath + '"') -WorkingDirectory $root -WindowStyle Hidden -Wait -PassThru
if ($icoProc.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $iconPath)) {
    throw 'Failed to generate launcher icon.'
}

# Check whether system-wide .NET 10 WindowsDesktop runtime is present so the shortcut can launch NagiLauncher.exe directly without a console wrapper.
$hasSystemDesktop10 = $false
$sharedDesktop = Join-Path $env:ProgramFiles 'dotnet/shared/Microsoft.WindowsDesktop.App'
if (Test-Path -LiteralPath $sharedDesktop) {
    $ver = Get-ChildItem -LiteralPath $sharedDesktop -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like '10.*' } | Select-Object -First 1
    if ($ver) { $hasSystemDesktop10 = $true }
}

$desktop = [Environment]::GetFolderPath('Desktop')
if (-not $desktop -or -not (Test-Path -LiteralPath $desktop)) {
    throw 'Could not resolve the current user Desktop folder.'
}
$lnkPath = Join-Path $desktop ($ShortcutName + '.lnk')

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($lnkPath)
$shortcut.WorkingDirectory = $root
$shortcut.IconLocation = "$iconPath,0"
$shortcut.Description = 'Nagi Motorsport Telemetry Workstation Launcher'

if ($hasSystemDesktop10 -and -not $ForceScriptTarget) {
    $shortcut.TargetPath = $exe
    $shortcut.Arguments = ''
    $shortcut.WindowStyle = 1
} else {
    $pwsh = Join-Path $env:ProgramFiles 'PowerShell/7/pwsh.exe'
    $shell = if (Test-Path -LiteralPath $pwsh) { $pwsh } else { 'powershell.exe' }
    $launcherScript = Join-Path $root 'Start-NagiLauncher.ps1'
    $shortcut.TargetPath = $shell
    $shortcut.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$launcherScript`""
    $shortcut.WindowStyle = 7
}
$shortcut.Save()

Write-Host "Desktop shortcut created: $ShortcutName.lnk"
Write-Host ("Launch mode : " + $(if ($hasSystemDesktop10 -and -not $ForceScriptTarget) { 'Direct native EXE (zero console flash)' } else { 'Local .NET 10 runtime wrapper' }))
