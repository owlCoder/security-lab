using Microsoft.Extensions.Configuration;

namespace Team21.Acc.Infrastructure.Common;

/// <summary>
/// Connection string for dotnet ef. User secrets first, then the ConnectionStrings__Team21
/// env variable.
/// </summary>
internal static class DesignTimeConfiguration
{
    /// <summary>
    /// The configured connection string, or null with a hint on stderr. Creating a migration needs no
    /// database, so null is fine there; a command that connects reports the missing string itself.
    /// </summary>
    public static string? ConnectionString()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets(typeof(DesignTimeConfiguration).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString(TeamDbContextRegistration.ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.Error.WriteLine(
                $"Connection string '{TeamDbContextRegistration.ConnectionStringName}' not found. " +
                "Set it with dotnet user-secrets, see docs/team-21/README.md.");
            return null;
        }

        return connectionString;
    }
}
