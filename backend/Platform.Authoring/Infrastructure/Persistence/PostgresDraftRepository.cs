using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Platform.Authoring.Application;
using Platform.Authoring.Domain;

namespace Platform.Authoring.Infrastructure.Persistence;

internal sealed class PostgresDraftRepository(AuthoringDbContext db) : IDraftRepository
{
    private const string InsertSql =
        $"""
        INSERT INTO "{AuthoringDbContext.Schema}"."drafts"
            ("Id", "OwnerId", "LabId", "SourceTemplateId", "Status", "Title", "Goal", "LabType", "Version", "StepsJson")
        VALUES (@id, @ownerId, @labId, @sourceTemplateId, @status, @title, @goal, @labType, @version, @stepsJson)
        ON CONFLICT DO NOTHING
        """;

    private sealed record StoredStepDto(int SequenceOrder, string Title, string Instruction);

    public async Task<AuthoringResult<LabDraft>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.Drafts.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
        return row is null
            ? new AuthoringResult<LabDraft>.Failure(AuthoringErrorCodes.NotFound)
            : ToDomain(row);
    }

    public async Task<AuthoringResult<IReadOnlyList<LabDraft>>> ListByOwnerAsync(Guid ownerId, CancellationToken ct = default)
    {
        var rows = await db.Drafts.AsNoTracking()
            .Where(d => d.OwnerId == ownerId)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);
        return AuthoringResults.Collect(rows.Select(ToDomain));
    }

    public async Task<AuthoringResult> AddAsync(LabDraft draft, CancellationToken ct = default)
    {
        var row = ToRow(draft);
        var inserted = await db.Database.ExecuteSqlRawAsync(InsertSql,
        new object[]
        {
            new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = row.Id },
            new NpgsqlParameter("ownerId", NpgsqlDbType.Uuid) { Value = row.OwnerId },
            new NpgsqlParameter("labId", NpgsqlDbType.Uuid) { Value = row.LabId },
            new NpgsqlParameter("sourceTemplateId", NpgsqlDbType.Uuid) { Value = (object?)row.SourceTemplateId ?? DBNull.Value },
            new NpgsqlParameter("status", NpgsqlDbType.Integer) { Value = row.Status },
            new NpgsqlParameter("title", NpgsqlDbType.Text) { Value = row.Title },
            new NpgsqlParameter("goal", NpgsqlDbType.Text) { Value = row.Goal },
            new NpgsqlParameter("labType", NpgsqlDbType.Integer) { Value = row.LabType },
            new NpgsqlParameter("version", NpgsqlDbType.Integer) { Value = row.Version },
            new NpgsqlParameter("stepsJson", NpgsqlDbType.Text) { Value = row.StepsJson },
        }, ct);

        return inserted == 1
            ? new AuthoringResult.Success()
            : new AuthoringResult.Failure(AuthoringErrorCodes.Conflict);
    }

    public async Task<AuthoringResult> SaveAsync(LabDraft draft, int previousVersion, CancellationToken ct = default)
    {
        var stepsJson = SerializeSteps(draft.Content.Steps);

        var updated = await db.Drafts
            .Where(d => d.Id == draft.Id && d.Version == previousVersion)
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, (int)draft.Status)
                .SetProperty(d => d.Title, draft.Content.Title)
                .SetProperty(d => d.Goal, draft.Content.Goal)
                .SetProperty(d => d.LabType, (int)draft.Content.Type)
                .SetProperty(d => d.Version, draft.Version)
                .SetProperty(d => d.StepsJson, stepsJson), ct);

        if (updated == 1) return new AuthoringResult.Success();

        var exists = await db.Drafts.AnyAsync(d => d.Id == draft.Id, ct);
        return new AuthoringResult.Failure(exists ? AuthoringErrorCodes.Conflict : AuthoringErrorCodes.NotFound);
    }

    private static DraftRow ToRow(LabDraft d) => new()
    {
        Id = d.Id,
        OwnerId = d.OwnerId,
        LabId = d.LabId,
        SourceTemplateId = d.SourceTemplateId,
        Status = (int)d.Status,
        Title = d.Content.Title,
        Goal = d.Content.Goal,
        LabType = (int)d.Content.Type,
        Version = d.Version,
        StepsJson = SerializeSteps(d.Content.Steps),
    };

    private static string SerializeSteps(IReadOnlyList<LabStep> steps) =>
        JsonSerializer.Serialize(steps.Select(s => new StoredStepDto(s.SequenceOrder, s.Title, s.Instruction)).ToArray());

    private static AuthoringResult<LabDraft> ToDomain(DraftRow r)
    {
        List<LabStep> steps;
        try
        {
            var rawSteps = string.IsNullOrWhiteSpace(r.StepsJson)
                ? Array.Empty<StoredStepDto>()
                : JsonSerializer.Deserialize<StoredStepDto[]>(r.StepsJson) ?? Array.Empty<StoredStepDto>();

            steps = new List<LabStep>(rawSteps.Length);
            foreach (var s in rawSteps)
            {
                steps.Add(LabStep.Create(s.SequenceOrder, s.Title, s.Instruction));
            }
        }
        catch (DomainRuleException ex)
        {
            return new AuthoringResult<LabDraft>.Failure(ex.Code);
        }
        catch (JsonException)
        {
            return new AuthoringResult<LabDraft>.Failure(AuthoringErrorCodes.InvalidStepSequence);
        }

        return LabContent.Create(r.Title, r.Goal, (LabType)r.LabType, steps).Bind(content =>
            LabDraft.Rehydrate(r.Id, r.OwnerId, r.SourceTemplateId, (DraftStatus)r.Status, content, r.Version, r.LabId));
    }
}