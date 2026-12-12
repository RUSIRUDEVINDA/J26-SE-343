param(
    [ValidateSet('Start', 'Stop', 'Restart', 'Status')]
    [string]$Action = 'Start',
    [int]$DocumentIntelligencePort = 8009,
    [int]$ApiPort = 5264,
    [int]$WebPort = 3000
)

$ErrorActionPreference = 'Stop'
$stateLandRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$workspaceRoot = Split-Path $stateLandRoot -Parent
$webRoot = Join-Path $workspaceRoot 'StateLandGovernance.Web'
$componentPorts = @($DocumentIntelligencePort, $ApiPort, $WebPort)

function Test-LocalPort([int]$Port) {
    $client = [Net.Sockets.TcpClient]::new()
    try {
        $attempt = $client.ConnectAsync('127.0.0.1', $Port)
        return $attempt.Wait(500) -and $client.Connected
    }
    catch { return $false }
    finally { $client.Dispose() }
}

function Get-PortOwner([int]$Port) {
    Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty OwningProcess -Unique
}

function Test-ComponentProcess([int]$ProcessId) {
    $process = Get-CimInstance Win32_Process -Filter "ProcessId = $ProcessId" -ErrorAction SilentlyContinue
    if (-not $process) { return $false }
    $command = [string]$process.CommandLine
    return $command.IndexOf($workspaceRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
        $command.IndexOf('StateLandGovernance.Api', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
        $command.IndexOf('Start-LocalTestApi.ps1', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
        $command.IndexOf('document-intelligence-service', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
        $command.IndexOf('next dev', [StringComparison]::OrdinalIgnoreCase) -ge 0
}

function Stop-Component3 {
    $owners = $componentPorts | ForEach-Object { Get-PortOwner $_ } | Sort-Object -Unique
    foreach ($processId in $owners) {
        if (-not (Test-ComponentProcess $processId)) {
            throw "Port owner PID $processId does not look like a Component 3 process. Refusing to stop it."
        }
    }
    foreach ($processId in $owners) {
        Stop-Process -Id $processId -Force
        Write-Host "Stopped Component 3 listener PID $processId."
    }
    if (-not $owners) { Write-Host 'Component 3 services are already stopped.' }
}

function Start-BackgroundPowerShell([string]$WorkingDirectory, [string[]]$Arguments) {
    Start-Process -FilePath 'powershell.exe' -WorkingDirectory $WorkingDirectory `
        -ArgumentList $Arguments -WindowStyle Hidden | Out-Null
}

function Wait-ForPort([string]$Name, [int]$Port, [int]$Seconds = 30) {
    for ($attempt = 0; $attempt -lt $Seconds; $attempt++) {
        if (Test-LocalPort $Port) {
            Write-Host "$Name is ready on port $Port." -ForegroundColor Green
            return
        }
        Start-Sleep -Seconds 1
    }
    throw "$Name did not start on port $Port within $Seconds seconds."
}

function Start-Component3 {
    if (-not (Test-LocalPort $DocumentIntelligencePort)) {
        $script = Join-Path $stateLandRoot 'tools/document-intelligence/Start-LocalDocumentIntelligence.ps1'
        Start-BackgroundPowerShell $stateLandRoot @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $script, '-Port', $DocumentIntelligencePort)
    }
    else { Write-Host "Document intelligence already uses port $DocumentIntelligencePort." }

    if (-not (Test-LocalPort $ApiPort)) {
        $script = Join-Path $stateLandRoot 'tools/development/Start-LocalTestApi.ps1'
        Start-BackgroundPowerShell $stateLandRoot @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $script, '-EnableLocalTestSignIn')
    }
    else { Write-Host "API already uses port $ApiPort." }

    if (-not (Test-LocalPort $WebPort)) {
        Start-BackgroundPowerShell $webRoot @('-NoProfile', '-Command', 'npm run dev')
    }
    else { Write-Host "Web app already uses port $WebPort." }

    Wait-ForPort 'Document intelligence' $DocumentIntelligencePort
    Wait-ForPort 'API' $ApiPort
    Wait-ForPort 'Web app' $WebPort 45
    Write-Host 'Component 3 is running:' -ForegroundColor Cyan
    Write-Host "  Web:  http://localhost:$WebPort"
    Write-Host "  API:  http://localhost:$ApiPort"
    Write-Host "  OCR:  http://127.0.0.1:$DocumentIntelligencePort"
}

function Show-Component3Status {
    foreach ($entry in @(
        @{ Name = 'Document intelligence'; Port = $DocumentIntelligencePort },
        @{ Name = 'API'; Port = $ApiPort },
        @{ Name = 'Web app'; Port = $WebPort }
    )) {
        $owners = @(Get-PortOwner $entry.Port)
        $state = if ($owners.Count) { "RUNNING (PID $($owners -join ','))" } else { 'STOPPED' }
        Write-Host "$($entry.Name): $state on port $($entry.Port)"
    }
}

switch ($Action) {
    'Start'   { Start-Component3 }
    'Stop'    { Stop-Component3 }
    'Restart' { Stop-Component3; Start-Component3 }
    'Status'  { Show-Component3Status }
}
