param([switch]$EnableLocalTestSignIn)
$ErrorActionPreference='Stop'
if (-not $EnableLocalTestSignIn) { throw 'Explicit opt-in required: -EnableLocalTestSignIn. Test accounts are local Development only.' }
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$workspaceRoot=Split-Path $repoRoot -Parent
$workspaceEnv=Join-Path $workspaceRoot '.env'
if (-not (Test-Path -LiteralPath $workspaceEnv)) { throw "Workspace environment file is missing: $workspaceEnv" }

# The API deliberately reads durable connection strings from process environment variables.
# Load only the known database settings required by the local stack; never print their values.
$databaseKeys=@(
    'WORKFLOW_GOVERNANCE_CONNECTION',
    'GOVERNANCE_INTELLIGENCE_CONNECTION',
    'LAND_INTELLIGENCE_CONNECTION',
    'NEO4J_CONNECTION',
    'NEO4J_USERNAME',
    'NEO4J_PASSWORD'
)
foreach ($line in Get-Content -LiteralPath $workspaceEnv) {
    if ($line -notmatch '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)\s*$') { continue }
    $name=$matches[1]
    if ($name -notin $databaseKeys) { continue }
    $value=$matches[2].Trim()
    if (($value.StartsWith('"') -and $value.EndsWith('"')) -or ($value.StartsWith("'") -and $value.EndsWith("'"))) {
        $value=$value.Substring(1,$value.Length-2)
    }
    if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($name,'Process'))) {
        [Environment]::SetEnvironmentVariable($name,$value,'Process')
    }
}
if ([string]::IsNullOrWhiteSpace($env:WORKFLOW_GOVERNANCE_CONNECTION)) {
    throw 'WORKFLOW_GOVERNANCE_CONNECTION is not configured in the workspace .env.'
}
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:ASPNETCORE_URLS='http://localhost:5264'
$env:Logging__EventLog__LogLevel__Default='None'
$env:LocalDevelopmentSignIn__Enabled='true'
Push-Location (Join-Path $repoRoot 'src/Api')
try { dotnet run --no-launch-profile } finally { Pop-Location }
