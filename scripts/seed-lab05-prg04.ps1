#requires -Version 7.4
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'team10/common.ps1')
$settings = Read-Team10Env $root
$connection = Get-Team10ConnectionString $settings
$oldAuthoring = $env:ConnectionStrings__Authoring
$oldMigration = $env:PRG04_MIGRATION_CONNECTION_STRING
$oldEnvironment = $env:ASPNETCORE_ENVIRONMENT

Push-Location $root
try {
    docker compose up -d --wait db
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ConnectionStrings__Authoring = $connection
    $env:PRG04_MIGRATION_CONNECTION_STRING = $connection

    dotnet ef database update --project backend/Platform.LaboratoryPersistence --startup-project backend/Platform.Api --context Platform.LaboratoryPersistence.Infrastructure.Persistence.LaboratoryDbContext
    dotnet ef database update --project backend/Platform.Competencies --startup-project backend/Platform.Competencies

    $sql = @'
BEGIN;
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM authoring.laboratories
        WHERE "Id" IN ('44444444-4444-4444-4444-444444444444'::uuid,
                       '55555555-5555-5555-5555-555555555555'::uuid,
                       '66666666-6666-6666-6666-666666666666'::uuid)
          AND ("CourseId" IS DISTINCT FROM 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'::uuid
               OR "CreatedBy" IS DISTINCT FROM '11111111-1111-1111-1111-111111111111'::uuid)
    ) THEN
        RAISE EXCEPTION 'Demo ID is already used by a laboratory belonging to another course or author';
    END IF;
END $$;
INSERT INTO authoring.laboratories
    ("Id", "CourseId", "Title", "Status", "CreatedBy", "CreatedAt", "Goal", "Difficulty", "Type", "Tags")
VALUES
    ('44444444-4444-4444-4444-444444444444', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
     'Analiza sumnjivih prijava', 'Draft', '11111111-1111-1111-1111-111111111111', now(),
     'Prepoznaj napad pogadjanja lozinke u dnevniku prijava.', 'Medium', 'LogAnalysis', ARRAY['demo', 'logovi']),
    ('55555555-5555-5555-5555-555555555555', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
     'Provera integriteta preuzetog fajla', 'Draft', '11111111-1111-1111-1111-111111111111', now(),
     'Uporedi hes preuzetog fajla sa objavljenom vrednoscu.', 'Easy', 'SecurityConfiguration', ARRAY['demo', 'integritet']),
    ('66666666-6666-6666-6666-666666666666', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
     'LAB-05: Pretraga i kontrola pristupa', 'Draft', '11111111-1111-1111-1111-111111111111', now(),
     'Pretrazi laboratorije prema njihovim osobinama.', 'Hard', 'AccessControl', ARRAY['demo', 'pristup'])
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO prg04.laboratory_competencies ("LaboratoryId", "CompetencyId")
SELECT l."Id", v.competency_id
FROM (VALUES
    ('44444444-4444-4444-4444-444444444444'::uuid, '4b677e63-204f-4688-a0eb-a339c343f101'::uuid),
    ('44444444-4444-4444-4444-444444444444'::uuid, '4b677e63-204f-4688-a0eb-a339c343f102'::uuid),
    ('55555555-5555-5555-5555-555555555555'::uuid, '4b677e63-204f-4688-a0eb-a339c343f103'::uuid)
) AS v(laboratory_id, competency_id)
JOIN authoring.laboratories l ON l."Id" = v.laboratory_id
WHERE l."CourseId" = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'::uuid
  AND l."CreatedBy" = '11111111-1111-1111-1111-111111111111'::uuid
ON CONFLICT ("LaboratoryId", "CompetencyId") DO NOTHING;
COMMIT;
'@
    $sql | docker compose exec -T db sh -c 'exec psql -X -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"'
    Write-Output 'LAB-05 i PRG-04 seed je zavrsen.'
}
finally {
    $env:ConnectionStrings__Authoring = $oldAuthoring
    $env:PRG04_MIGRATION_CONNECTION_STRING = $oldMigration
    $env:ASPNETCORE_ENVIRONMENT = $oldEnvironment
    Pop-Location
}
