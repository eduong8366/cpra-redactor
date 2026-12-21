namespace Redactor.Infrastructure.Identity;

/// <summary>
/// Demo accounts for local development and the public demo. Passwords come from user-secrets or
/// environment configuration, never from source control. Accounts are skipped when no password is set.
/// </summary>
public sealed class DemoUsersOptions
{
    public const string SectionName = "DemoUsers";

    public const string StaffUserName = "staff@demo.test";
    public const string SupervisorUserName = "supervisor@demo.test";

    public bool Seed { get; set; }

    public string? StaffPassword { get; set; }

    public string? SupervisorPassword { get; set; }
}
