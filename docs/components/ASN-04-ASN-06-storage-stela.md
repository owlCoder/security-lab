# ASN-04 / ASN-06 storage - Stela (member 1)

## Responsibility

This component persists assignments, attempts, individual deadline extensions, and the read-only facts required by other modules.

- `PostgresAssignmentRepository` stores course and group assignments.
- `PostgresAttemptStore` creates attempts atomically. The counter row is locked before a new attempt is inserted, so `MaxAttempts` cannot be exceeded by concurrent requests. A repeated idempotency key returns the original attempt.
- `PostgresDeadlineExtensionStore` keeps every extension as a new version. It returns `Saved`, `Conflict`, or `Failed` instead of throwing expected business errors; the successful ASN-06 audit record is written in the same database transaction.
- `PostgresAssignmentFactsReader` and `PostgresAttemptCounter` expose read-only assignment availability, effective student deadline, maximum attempts, and attempts already used.

## Local setup and seed

1. From the repository root, copy `.env.example` to `.env` and replace the development placeholders.
2. Start PostgreSQL:

   ```powershell
   docker compose up -d db
   ```

3. Start the API once in Development. It applies the `assignments` migration and creates the idempotent demo assignment automatically when `ConnectionStrings__Assignments` is set in `.env`:

   ```powershell
   cd backend/Platform.Api
   dotnet run --urls http://localhost:5080
   ```

4. Optionally run the seed script again. It does not alter an existing demo assignment:

   ```powershell
   cd ../..
   powershell -ExecutionPolicy Bypass -File scripts/asn04-asn06-seed.ps1
   ```

Demo assignment ID: `a5500000-0000-4000-8000-000000000015`.
It belongs to course `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa`, allows two attempts, and has a deadline fourteen days after it is seeded.

## Tests

Docker Desktop must be running. The focused storage tests start an isolated PostgreSQL container:

```powershell
dotnet test backend/Platform.Tests/Platform.Tests.csproj --filter "TestCategory=AssignmentsPostgres"
```

The tests cover the repository mapping, the idempotent maximum-attempt limit, versioned individual deadlines, and facts calculated from the effective student deadline.
