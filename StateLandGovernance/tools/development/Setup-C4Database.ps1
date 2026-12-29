# Prepares a LOCAL COPY database for Component 4: creates it if missing, applies all C4 migrations,
# and loads the rule catalogue when it is empty. Refuses any database not named c3_* or component4_*.
#
# Usage, from the repository root:
#   $env:GOVERNANCE_INTELLIGENCE_CONNECTION="Host=localhost;Port=5432;Database=c3_c4_copy;Username=postgres;Password=<yours>"
#   ./StateLandGovernance/tools/development/Setup-C4Database.ps1
#
# It creates no login and grants nothing: connect as the database owner.
# The catalogue is a research transcription of the NPD manual. It is not an approved policy.
$ErrorActionPreference = 'Stop'

$connection = $env:GOVERNANCE_INTELLIGENCE_CONNECTION
if (-not $connection) { throw 'Set GOVERNANCE_INTELLIGENCE_CONNECTION to your copy database first.' }
$parts = @{}
foreach ($pair in $connection -split ';') { if ($pair -match '^\s*([^=]+?)\s*=(.*)$') { $parts[$matches[1]] = $matches[2] } }
$server = $parts['Host']; $database = $parts['Database']
$port = if ($parts['Port']) { $parts['Port'] } else { '5432' }
$user = if ($parts['Username']) { $parts['Username'] } else { $parts['User ID'] }
if ($server -notin 'localhost', '127.0.0.1') { throw 'Local servers only.' }
if ($database -notmatch '^(c3_|component4_)[A-Za-z0-9_]+$') { throw "Copy databases only: the name must start with c3_ or component4_ (got '$database')." }

$psql = (Get-Command psql -ErrorAction SilentlyContinue).Source
if (-not $psql) {
    $psql = Get-ChildItem "$env:ProgramFiles\PostgreSQL\*\bin\psql.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $psql) { throw 'psql was not found.' }

function Invoke-Sql([string]$Db, [string[]]$Arguments) {
    $output = & $psql -X -h $server -p $port -U $user -d $Db -v ON_ERROR_STOP=1 -At @Arguments
    if ($LASTEXITCODE -ne 0) { throw "psql failed against $Db." }
    $output
}

$previousPassword = $env:PGPASSWORD
try {
    $env:PGPASSWORD = $parts['Password']
    if (-not (Invoke-Sql 'postgres' @('-c', "select 1 from pg_database where datname='$database'"))) {
        Invoke-Sql 'postgres' @('-c', "create database $database") | Out-Null
        Write-Host "Created $database."
    }

    $project = Join-Path $PSScriptRoot '../../src/Modules/GovernanceIntelligence/Infrastructure/StateLandGovernance.GovernanceIntelligence.Infrastructure.csproj'
    dotnet ef database update --project $project --startup-project $project --context GovernanceIntelligenceDbContext
    if ($LASTEXITCODE -ne 0) { throw 'Migration failed.' }

    $count = [int](Invoke-Sql $database @('-c', 'select count(*) from governance_intelligence.compliance_rules'))
    if ($count -eq 0) {
        Invoke-Sql $database @('-q', '--single-transaction', '-f', (Join-Path $PSScriptRoot 'c4-rule-catalogue.sql')) | Out-Null
        $count = [int](Invoke-Sql $database @('-c', 'select count(*) from governance_intelligence.compliance_rules'))
    }
    $level = Invoke-Sql $database @('-c', "select max(to_jsonb(h)->>'MigrationId') from governance_intelligence.__ef_migrations_history h")
    Write-Host "Ready: $database, migration $level, $count rules."
}
finally {
    $env:PGPASSWORD = $previousPassword
}
