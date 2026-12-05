param(
    [string]$EnvFile = ".env"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$envPath = Join-Path $root $EnvFile

if (-not (Test-Path -LiteralPath $envPath)) {
    throw "Missing $EnvFile. Copy .env.example to .env and set POSTGRES_USER, POSTGRES_DB and POSTGRES_PASSWORD first."
}

$values = @{}
Get-Content -LiteralPath $envPath | ForEach-Object {
    if ($_ -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$') {
        $values[$matches[1]] = $matches[2]
    }
}

foreach ($key in 'POSTGRES_USER', 'POSTGRES_DB') {
    if ([string]::IsNullOrWhiteSpace($values[$key])) {
        throw "$key is missing in $EnvFile."
    }
}

Push-Location $root
try {
    docker compose up -d db
    Get-Content -LiteralPath (Join-Path $PSScriptRoot 'asn04-asn06-seed.sql') |
        docker compose exec -T db psql -v ON_ERROR_STOP=1 -U $values['POSTGRES_USER'] -d $values['POSTGRES_DB']
}
finally {
    Pop-Location
}
