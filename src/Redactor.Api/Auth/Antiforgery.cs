using Microsoft.AspNetCore.Antiforgery;

namespace Redactor.Api.Auth;

/// <summary>
/// Double-submit antiforgery for the SPA. The API sets a readable <c>XSRF-TOKEN</c> cookie; Angular's
/// HttpClient copies it into the <c>X-XSRF-TOKEN</c> header on mutating requests, and every mutating
/// <c>/api</c> request is validated here, so a new endpoint is protected without opting in.
/// </summary>
internal static class AntiforgeryProtection
{
    public const string RequestTokenCookie = "XSRF-TOKEN";
    public const string HeaderName = "X-XSRF-TOKEN";

    /// <summary>Issues a token bound to <see cref="HttpContext.User"/>. Call again whenever the user changes.</summary>
    public static void IssueRequestToken(HttpContext context)
    {
        var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
        var tokens = antiforgery.GetAndStoreTokens(context);
        var environment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();

        context.Response.Cookies.Append(RequestTokenCookie, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false, // the SPA must read it
            SameSite = SameSiteMode.Strict,
            Secure = environment.IsProduction() || context.Request.IsHttps,
            Path = "/",
            IsEssential = true,
        });
    }

    public static IApplicationBuilder UseApiAntiforgery(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                && !HttpMethods.IsGet(context.Request.Method)
                && !HttpMethods.IsHead(context.Request.Method)
                && !HttpMethods.IsOptions(context.Request.Method)
                && !HttpMethods.IsTrace(context.Request.Method))
            {
                var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
                if (!await antiforgery.IsRequestValidAsync(context))
                {
                    await Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Missing or invalid antiforgery token",
                            detail: "Reload the page and try again.")
                        .ExecuteAsync(context);
                    return;
                }
            }

            await next(context);
        });
}
