[CmdletBinding()]
param(
    [int]$Port,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$stateFile = Join-Path $root '.local/nagi-server.json'

$trackedPid = $null
$resolvedPort = 5279
if (Test-Path -LiteralPath $stateFile) {
    try {
        $state = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
        if ($state.pid) { $trackedPid = [int]$state.pid }
        if ($state.port) { $resolvedPort = [int]$state.port }
    } catch { }
}
if ($Port -gt 0) { $resolvedPort = $Port }

$stopRequested = $false
try {
    $resp = Invoke-WebRequest -Uri "http://127.0.0.1:$resolvedPort/api/control/stop" `
        -Method Post -Headers @{ 'X-Nagi-Request' = 'local' } -TimeoutSec 5
    if ($resp.StatusCode -eq 202) { $stopRequested = $true }
} catch {
    if (-not $trackedPid) {
        Write-Host "No running Nagi Motorsport instance responded on port $resolvedPort."
        return
    }
}

if ($trackedPid) {
    $deadline = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $deadline) {
        if (-not (Get-Process -Id $trackedPid -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Milliseconds 200
    }
    $stillRunning = Get-Process -Id $trackedPid -ErrorAction SilentlyContinue
    if ($stillRunning) {
        if ($Force) {
            Stop-Process -Id $trackedPid -Force
            Write-Host "Force-stopped Nagi Motorsport (PID $trackedPid)."
        } else {
            throw "Nagi Motorsport (PID $trackedPid) did not exit within 12s. Re-run with -Force if needed."
        }
    } else {
        Write-Host "Nagi Motorsport stopped cleanly (PID $trackedPid, port $resolvedPort)."
    }
    Remove-Item -LiteralPath $stateFile -Force -ErrorAction SilentlyContinue
} elseif ($stopRequested) {
    Write-Host "Graceful shutdown requested on port $resolvedPort."
}
