using Redactor.Domain.Security;

namespace Redactor.Api.Auth;

internal static class Policies
{
    /// <summary>Any signed-in agency user. Supervisors can do everything Staff can.</summary>
    public const string Staff = "Staff";

    public const string Supervisor = "Supervisor";

    public const string LoginRateLimit = "login";

    public static void Configure(Microsoft.AspNetCore.Authorization.AuthorizationOptions options)
    {
        options.AddPolicy(Staff, p => p.RequireRole(Roles.Staff, Roles.Supervisor));
        options.AddPolicy(Supervisor, p => p.RequireRole(Roles.Supervisor));
    }
}
