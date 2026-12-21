using System.Diagnostics;
using System.Security.Claims;
using Redactor.Application.Common;
using Redactor.Domain.Security;

namespace Redactor.Api.Auth;

internal sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public string? UserId =>
        Principal?.Identity?.IsAuthenticated == true ? Principal.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    public string? Role => HighestRole(Principal);

    public string? CorrelationId => Activity.Current?.TraceId.ToString() ?? accessor.HttpContext?.TraceIdentifier;

    public static string? HighestRole(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (principal.IsInRole(Roles.Supervisor))
        {
            return Roles.Supervisor;
        }

        return principal.IsInRole(Roles.Staff) ? Roles.Staff : null;
    }
}
