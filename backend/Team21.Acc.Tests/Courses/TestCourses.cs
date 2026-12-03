using Team21.Acc.Core.Courses;

namespace Team21.Acc.Tests.Courses;

/// <summary>Valid courses for test setup. Course.Create answers a Result; setup data is always valid.</summary>
internal static class TestCourses
{
    public static Course New(string code, string name, string? description, Guid createdBy, Guid? id = null)
    {
        var created = Course.Create(code, name, description, createdBy, id);
        Assert.That(created.IsSuccess, Is.True, created.Error?.Message);
        return created.Value!;
    }
}
