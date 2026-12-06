namespace Platform.Identity.Options.Login;

public sealed class LockoutAuditOptions
{
    public const string Section = "Identity:LockoutAudit";
    public bool Enabled { get; set; } = true;
}
