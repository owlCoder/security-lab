using Platform.Api.Modules.Laboratories.Domain;
using Platform.LabVisibility.Contracts;
using Platform.LabVisibility.Domain;

namespace Platform.Api.Modules.Laboratories.Application;

internal static class LaboratoryPublication
{
    public static async ValueTask<LabPublicContent?> GetPublishedContentAsync(
        ILabPublicContentReader reader, Laboratory laboratory, CancellationToken cancellationToken)
    {
        if (laboratory.Status == LabStatus.Archived)
        {
            return null;
        }

        LabPublicContent? content = await reader.GetAsync(laboratory.Id, cancellationToken);
        if (content is null
            || content.LabId != laboratory.Id
            || content.CourseId != laboratory.CourseId
            || content.State != LabVisibilityState.Published)
        {
            return null;
        }

        return content;
    }
}
