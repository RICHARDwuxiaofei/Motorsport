# Shared by the launcher and shell controls. Compatible with Windows PowerShell 5.1.
function Get-NagiIdentity([int]$Port) {
    $live = Invoke-RestMethod -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 2 -ErrorAction Stop -Uri "http://127.0.0.1:$Port/api/instance"
    if ($live.product -ne 'Nagi Motorsport' -or $live.instance -notmatch '^[a-f0-9]{32}$' -or
        $live.port -ne $Port -or [int]$live.pid -le 0) { throw 'Unexpected service identity.' }
    return $live
}

function Read-NagiState([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        try { return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json) }
        catch { throw 'Invalid local service state. No process was changed.' }
    }
}

function Get-NagiTrackedProcess($State) {
    if (-not $State -or $State.instance -notmatch '^[a-f0-9]{32}$' -or [int]$State.pid -le 0) { return }
    $process = Get-Process -Id $State.pid -ErrorAction SilentlyContinue
    if (-not $process) { return }
    try {
        # Pin the process object before comparing the kernel's creation time. Never kill by PID.
        $null = $process.Handle
        if (-not $process.HasExited -and $process.ProcessName -eq 'dotnet' -and
            $process.Path -eq $State.executable -and
            $process.StartTime.ToFileTimeUtc().ToString() -ceq $State.startFileTime) {
            return $process
        }
    } catch { }
    $process.Dispose()
}

function Assert-NagiStopped([string]$StateFile) {
    $state = Read-NagiState $StateFile
    if (-not $state) { return }
    $tracked = Get-NagiTrackedProcess $state
    if ($tracked) {
        $tracked.Dispose()
    } elseif ([int]$state.port -ge 1024 -and [int]$state.port -le 65535) {
        # A damaged timestamp must not let another launch orphan a live server.
        try { $null = Get-NagiIdentity $state.port } catch { return }
    } else { return }
    throw "Nagi Motorsport is already running on port $($state.port). Stop it before changing ports."
}

function Test-NagiServerCommand($Process, [string]$Root) {
    # Require the exact server entry point as the first argument, even for an unresponsive host.
    $dll = Join-Path $Root 'src/Server/bin/Release/net10.0/NagiMotorsport.dll'
    $entry = [regex]::Escape($dll)
    $line = (Get-CimInstance Win32_Process -Filter "ProcessId = $($Process.Id)" -ErrorAction Stop).CommandLine
    return $line -match ('^\s*(?:"[^"]+"|\S+)\s+(?:"' + $entry + '"|' + $entry + ')(?:\s|$)')
}

function ConvertTo-NagiArgument([string]$Value) {
    # Start-Process joins ArgumentList before CreateProcess. Quote each Windows path once.
    if ($Value.Contains('"')) { throw 'Unexpected quote in path.' }
    return '"' + ($Value -replace '(\\+)$', '$1$1') + '"'
}
