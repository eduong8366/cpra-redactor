using Redactor.Api.Auth;
using Redactor.Api.Common;
using Redactor.Application.Audit;
using Redactor.Application.Suggestions;
using Redactor.Detection;

namespace Redactor.Api.Suggestions;

internal static class SuggestionEndpoints
{
    public static RouteGroupBuilder MapSuggestionEndpoints(this RouteGroupBuilder api)
    {
        var documents = api.MapGroup("/documents")
            .WithTags("Suggestions")
            .RequireAuthorization(Policies.Staff);

        // Offsets, segments and page regions only; the text itself comes from /documents/{id}/text.
        documents.MapGet("/{id:int}/suggestions", async (int id, ISuggestionService service, HttpContext http, CancellationToken ct) =>
            (await service.ListForDocumentAsync(id, ct)).ToHttpResult(list =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return TypedResults.Ok(list);
            }));

        // A redaction marked by hand: text ranges or a box on a page. Accepted by the reviewer who adds it.
        documents.MapPost("/{id:int}/suggestions", async (int id, AddManualRedactionCommand body, ISuggestionService service, CancellationToken ct) =>
            (await service.AddManualAsync(id, body, ct)).ToHttpResult(TypedResults.Ok))
            .Audited(AuditActions.SuggestionAddedManually);

        var suggestions = api.MapGroup("/suggestions")
            .WithTags("Suggestions")
            .RequireAuthorization(Policies.Staff);

        // Accepted, Rejected, or Pending to undo a decision. 409 when the token is stale or review is closed.
        suggestions.MapPatch("/{id:long}", async (long id, DecideSuggestionCommand body, ISuggestionService service, CancellationToken ct) =>
            (await service.DecideAsync(id, body, ct)).ToHttpResult(TypedResults.Ok))
            .Audited(AuditActions.SuggestionDecided);

        suggestions.MapPost("/{id:long}/accept-all-occurrences", async (long id, AcceptAllOccurrencesCommand body, ISuggestionService service, CancellationToken ct) =>
            (await service.AcceptAllOccurrencesAsync(id, body, ct)).ToHttpResult(TypedResults.Ok))
            .Audited(AuditActions.SuggestionAcceptedAll);

        // Manual redactions only; the token comes in the query because DELETE has no body.
        suggestions.MapDelete("/{id:long}", async (long id, string? rowVersion, ISuggestionService service, CancellationToken ct) =>
            (await service.RemoveManualAsync(id, rowVersion, ct)).ToHttpResult(TypedResults.Ok))
            .Audited(AuditActions.SuggestionRemovedManually);

        // The categories a reviewer can choose for a manual redaction.
        api.MapGet("/categories", () => TypedResults.Ok(Categories.All.Select(c => new CategoryDto(c.Code, c.DisplayName)).ToList()))
            .WithTags("Suggestions")
            .RequireAuthorization(Policies.Staff);

        return api;
    }
}
