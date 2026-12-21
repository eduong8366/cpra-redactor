namespace Redactor.Domain.Security;

public static class Roles
{
    public const string Staff = "Staff";
    public const string Supervisor = "Supervisor";

    public static IReadOnlyList<string> All { get; } = [Staff, Supervisor];
}
