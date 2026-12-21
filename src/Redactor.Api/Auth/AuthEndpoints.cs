using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Redactor.Api.Common;
using Redactor.Application.Audit;
using Redactor.Domain.Security;

namespace Redactor.Api.Auth;

internal static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth");

        auth.MapGet("/antiforgery", (HttpContext context) =>
        {
            AntiforgeryProtection.IssueRequestToken(context);
            return TypedResults.NoContent();
        });

        auth.MapGet("/me", (HttpContext context) => TypedResults.Ok(Describe(context.User)));

        auth.MapPost("/login", LoginAsync)
            .RequireRateLimiting(Policies.LoginRateLimit)
            .Audited(AuditActions.LoginSucceeded);

        auth.MapPost("/logout", LogoutAsync)
            .RequireAuthorization()
            .Audited(AuditActions.Logout);

        return api;
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest body,
        HttpContext context,
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        IAuditLog auditLog,
        CancellationToken cancellationToken)
    {
        // One message for every failure, so the response does not reveal whether an account exists.
        var failure = TypedResults.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Sign-in failed",
            detail: "The email or password is incorrect, or the account is temporarily locked. Check them and try again.");

        if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrEmpty(body.Password))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = string.IsNullOrWhiteSpace(body.Email) ? ["Enter your email address."] : [],
                ["password"] = string.IsNullOrEmpty(body.Password) ? ["Enter your password."] : [],
            }.Where(e => e.Value.Length > 0).ToDictionary());
        }

        var user = await userManager.FindByEmailAsync(body.Email.Trim());
        if (user is null)
        {
            // The typed email is not recorded: users sometimes type a password into the wrong field.
            await auditLog.AppendAsync(
                new AuditRecord(AuditActions.LoginFailed, AuditEntityTypes.User, null, Details: new { reason = "unknown_user" }),
                cancellationToken);
            return failure;
        }

        var check = await signInManager.CheckPasswordSignInAsync(user, body.Password, lockoutOnFailure: true);
        if (!check.Succeeded)
        {
            await auditLog.AppendAsync(
                new AuditRecord(
                    AuditActions.LoginFailed,
                    AuditEntityTypes.User,
                    user.Id,
                    Details: new { reason = check.IsLockedOut ? "locked_out" : check.IsNotAllowed ? "not_allowed" : "bad_password" })
                {
                    ActorUserId = user.Id,
                },
                cancellationToken);
            return failure;
        }

        await signInManager.SignInAsync(user, isPersistent: false);

        // The sign-in cookie applies from the next request; use the new principal for this one so the
        // audit row and the reissued antiforgery token belong to the signed-in user.
        context.User = await signInManager.CreateUserPrincipalAsync(user);

        await auditLog.AppendAsync(
            new AuditRecord(AuditActions.LoginSucceeded, AuditEntityTypes.User, user.Id),
            cancellationToken);

        AntiforgeryProtection.IssueRequestToken(context);
        return TypedResults.Ok(Describe(context.User));
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext context,
        SignInManager<IdentityUser> signInManager,
        IAuditLog auditLog,
        CancellationToken cancellationToken)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        await auditLog.AppendAsync(new AuditRecord(AuditActions.Logout, AuditEntityTypes.User, userId), cancellationToken);

        await signInManager.SignOutAsync();
        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        AntiforgeryProtection.IssueRequestToken(context);

        return TypedResults.NoContent();
    }

    private static CurrentUserResponse Describe(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return new CurrentUserResponse(false, null, []);
        }

        return new CurrentUserResponse(
            true,
            principal.Identity.Name,
            Roles.All.Where(principal.IsInRole).ToArray());
    }
}

internal sealed record LoginRequest(string? Email, string? Password);

internal sealed record CurrentUserResponse(bool IsAuthenticated, string? UserName, IReadOnlyList<string> Roles);
