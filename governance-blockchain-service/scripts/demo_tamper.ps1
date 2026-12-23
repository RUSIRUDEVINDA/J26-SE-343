<#
.SYNOPSIS
  PP2 demo: shows tamper evidence on the governance ledger service.
.DESCRIPTION
  Calls the Go ledger service (default http://localhost:8550). Needs the service running in real Besu
  mode for a real demo. It prints the blockchainMode so the audience can see whether it is real or mock.
  If the service requires a shared token, set $env:LEDGER_API_TOKEN first. The token is never printed.
.EXAMPLE
  .\demo_tamper.ps1
  .\demo_tamper.ps1 -Base http://localhost:8550 -Pause
#>
param(
    [string]$Base = "http://localhost:8550",
    [switch]$Pause
)

$ErrorActionPreference = "Stop"
$Auth = @{}
if ($env:LEDGER_API_TOKEN) { $Auth["X-Api-Key"] = $env:LEDGER_API_TOKEN }

function Step($text) {
    Write-Host ""
    Write-Host "=== $text ===" -ForegroundColor Cyan
    if ($Pause) { [void](Read-Host "Press Enter to continue") }
}

function Get-Sha256Hex([string]$text) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($text)
    -join ($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString("x2") })
}

function Invoke-Json([string]$method, [string]$url, $body = $null) {
    try {
        if ($null -ne $body) {
            $json = $body | ConvertTo-Json -Compress
            $r = Invoke-RestMethod -Method $method -Uri $url -ContentType "application/json" -Body $json -Headers $Auth
        } else {
            $r = Invoke-RestMethod -Method $method -Uri $url -Headers $Auth
        }
        return [pscustomobject]@{ Ok = $true; Body = $r; Error = $null }
    } catch {
        $msg = $_.Exception.Message
        if ($_.ErrorDetails -and $_.ErrorDetails.Message) { $msg = $_.ErrorDetails.Message }
        return [pscustomobject]@{ Ok = $false; Body = $null; Error = $msg }
    }
}

Step "1. Service health (note the blockchainMode)"
$health = Invoke-Json GET "$Base/health"
if (-not $health.Ok) { Write-Host "Service not reachable: $($health.Error)" -ForegroundColor Red; exit 1 }
$health.Body | Format-List
if ($health.Body.blockchainMode -ne "besu") {
    Write-Host "WARNING: blockchainMode is '$($health.Body.blockchainMode)', not real Besu. Do not present this as a real ledger." -ForegroundColor Yellow
}
if (-not $health.Body.ledgerConnected) {
    Write-Host "Ledger is not connected. Start the Besu network first." -ForegroundColor Red
    exit 1
}

Step "2. Create a sample audit record and its SHA-256 digest (no personal data)"
$recordId = [guid]::NewGuid().ToString()
$auditText = "DEMO-AUDIT|case=DEMO-CASE-001|engine=Regulatory|outcome=Compliant|at=" + (Get-Date).ToUniversalTime().ToString("o")
$hash = Get-Sha256Hex $auditText
Write-Host "auditRecordId : $recordId"
Write-Host "canonical text: $auditText"
Write-Host "sha256        : $hash"

Step "3. Anchor the digest on the ledger"
$anchor = Invoke-Json POST "$Base/api/v1/anchors" @{
    auditRecordId = $recordId; recordHash = $hash; engineType = "Regulatory"; recordVersion = "AUDIT-V1"
}
if (-not $anchor.Ok) { Write-Host "Anchor failed: $($anchor.Error)" -ForegroundColor Red; exit 1 }
$anchor.Body | Format-List
Write-Host "Keep the transactionReference: it can be looked up on the Besu node (see step 9)."

Step "4. Verify with the ORIGINAL digest -> expect Match"
$ok = Invoke-Json POST "$Base/api/v1/anchors/$recordId/verify" @{ expectedHash = $hash }
$ok.Body | Format-List verificationStatus, anchoredHash, currentHash, explanation

Step "5. TAMPER: change one character of the record and verify -> expect Mismatch"
$tamperedText = $auditText.Replace("Compliant", "Compliaat")
$tamperedHash = Get-Sha256Hex $tamperedText
Write-Host "tampered text : $tamperedText"
Write-Host "tampered hash : $tamperedHash"
$bad = Invoke-Json POST "$Base/api/v1/anchors/$recordId/verify" @{ expectedHash = $tamperedHash }
$bad.Body | Format-List verificationStatus, anchoredHash, currentHash, explanation

Step "6. Try to overwrite the anchored record with the tampered hash -> expect rejection"
$over = Invoke-Json POST "$Base/api/v1/anchors" @{
    auditRecordId = $recordId; recordHash = $tamperedHash; engineType = "Regulatory"; recordVersion = "AUDIT-V1"
}
if ($over.Ok) { $over.Body | Format-List } else { Write-Host "Rejected: $($over.Error)" -ForegroundColor Green }

Step "7. Re-send the ORIGINAL anchor -> expect idempotent success (outbox retries are safe)"
$again = Invoke-Json POST "$Base/api/v1/anchors" @{
    auditRecordId = $recordId; recordHash = $hash; engineType = "Regulatory"; recordVersion = "AUDIT-V1"
}
if ($again.Ok) { $again.Body | Format-List anchorStatus, transactionReference } else { Write-Host "Unexpected: $($again.Error)" -ForegroundColor Red }

Step "8. A record that was never anchored -> expect NotAnchored (never 'verified')"
$unknown = [guid]::NewGuid().ToString()
$none = Invoke-Json POST "$Base/api/v1/anchors/$unknown/verify" @{ expectedHash = $hash }
if ($none.Ok) { $none.Body | Format-List verificationStatus, explanation } else { Write-Host $none.Error }

Step "9. Optional: look the transaction up on the Besu node (uses the RPC node on port 8545)"
if ($anchor.Body.transactionReference) {
    $rpc = @{ jsonrpc = "2.0"; method = "eth_getTransactionByHash"; params = @($anchor.Body.transactionReference); id = 1 } | ConvertTo-Json -Compress
    try {
        $tx = Invoke-RestMethod -Method Post -Uri "http://localhost:8545" -ContentType "application/json" -Body $rpc
        $tx.result | Select-Object hash, blockNumber, from, to | Format-List
    } catch { Write-Host "RPC lookup skipped: $($_.Exception.Message)" -ForegroundColor Yellow }
}

Write-Host ""
Write-Host "Failure demo (do by hand): stop the Besu network, then run step 3 again." -ForegroundColor Cyan
Write-Host "Expected: anchorStatus Unavailable. The system must never show a record as verified when the ledger cannot confirm it."
Write-Host "Done." -ForegroundColor Green
