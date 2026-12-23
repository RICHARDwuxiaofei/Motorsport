[CmdletBinding()]
param(
    [int]$Port,
    [switch]$Force,
    [string]$ExpectedInstance
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'scripts/ServerProcess.ps1')
$stateFile = Join-Path $PSScriptRoot '.local/nagi-server.json'
$state = Read-NagiState $stateFile
if ($state -and $Port -and $Port -ne $state.port) {
    throw 'Port differs from the tracked service. No stop was requested.'
}
if (-not $Port) { $Port = if ($state) { [int]$state.port } else { 5279 } }
if ($Port -lt 1024 -or $Port -gt 65535) { throw 'Invalid server port.' }
$process = Get-NagiTrackedProcess $state
if ($state -and -not $process) {
    throw 'Stale or unverifiable service state. No process was stopped.'
}
if ($Force -and -not $process) { throw 'Only a tracked instance can be force-stopped.' }
if ($ExpectedInstance -and $state -and $ExpectedInstance -cne $state.instance) {
    throw 'The tracked service has changed. Refresh and try again.'
}

$live = $null
try { $live = Get-NagiIdentity $Port } catch {
    if (-not $process) { throw 'No identifiable Nagi Motorsport service on the selected port.' }
}
if ($live) {
    if (($state -and ($live.pid -ne $state.pid -or $live.instance -cne $state.instance)) -or
        ($ExpectedInstance -and $ExpectedInstance -cne $live.instance)) {
        throw 'Service identity changed. No stop was requested.'
    }
    if (-not $process) {
        # A foreground server has no launch state. Only request a graceful stop.
        $process = Get-Process -Id $live.pid -ErrorAction Stop
        $null = $process.Handle
    }
    $headers = @{ 'X-Nagi-Request' = 'local'; 'X-Nagi-Instance' = $live.instance }
    $response = Invoke-WebRequest -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 5 -Method Post `
        -Uri "http://127.0.0.1:$Port/api/control/stop" -Headers $headers
    if ($response.StatusCode -ne 202) { throw 'Graceful stop was not accepted.' }
}
if (-not $process.WaitForExit(12000)) {
    if (-not $state) { throw 'The foreground service has not exited. Check its console.' }
    if (-not $Force) {
        Write-Output 'Timed out waiting for the tracked service. Retry with -Force only if necessary.'
        exit 2
    }
    $current = Read-NagiState $stateFile
    if ($current.instance -cne $state.instance -or $current.pid -ne $state.pid -or
        $current.port -ne $Port -or -not (Test-NagiServerCommand $process $PSScriptRoot)) {
        throw 'Unable to verify the server executable and instance. Force stop refused.'
    }
    if (-not $process.HasExited) { $process.Kill() }
    if (-not $process.WaitForExit(5000)) { throw 'Could not confirm server exit.' }
    Write-Output 'Force-stopped the tracked server.'
} else {
    Write-Output 'Nagi Motorsport stopped cleanly.'
}
$process.Dispose()
if ($state -and (Read-NagiState $stateFile).instance -ceq $state.instance) {
    Remove-Item -LiteralPath $stateFile -Force -ErrorAction SilentlyContinue
}
