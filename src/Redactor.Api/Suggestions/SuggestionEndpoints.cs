using Redactor.Api.Auth;
using Redactor.Api.Common;
using Redactor.Application.Audit;
using Redactor.Application.Suggestions;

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

        return api;
    }
}
