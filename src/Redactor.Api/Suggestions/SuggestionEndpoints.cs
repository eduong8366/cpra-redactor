using Redactor.Api.Auth;
using Redactor.Api.Common;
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

        return api;
    }
}
