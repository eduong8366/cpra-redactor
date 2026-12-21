using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Redactor.Api.Auth;
using Redactor.Api.Common;
using Redactor.Application.Audit;
using Redactor.Application.Documents;

namespace Redactor.Api.Documents;

internal static class DocumentEndpoints
{
    /// <summary>Room for the multipart envelope around a file of the maximum size.</summary>
    private const long MultipartOverheadBytes = 64 * 1024;

    public static RouteGroupBuilder MapDocumentEndpoints(this RouteGroupBuilder api)
    {
        var maxFileBytes = ((IEndpointRouteBuilder)api).ServiceProvider.GetRequiredService<IOptions<DocumentOptions>>().Value.MaxFileBytes;

        // A file just over the cap still reaches the service, which explains the limit; far larger bodies get 413.
        var bodyLimit = maxFileBytes + MultipartOverheadBytes;

        var requestDocuments = api.MapGroup("/requests/{requestId:int}/documents")
            .WithTags("Documents")
            .RequireAuthorization(Policies.Staff);

        requestDocuments.MapGet("/", async (int requestId, IDocumentService service, CancellationToken ct) =>
            (await service.ListForRequestAsync(requestId, ct)).ToHttpResult(TypedResults.Ok));

        requestDocuments.MapPost("/", async (int requestId, IFormFile? file, IDocumentService service, CancellationToken ct) =>
            {
                if (file is null)
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        [UploadValidator.FileField] = ["Choose a PDF file to upload."],
                    });
                }

                await using var content = file.OpenReadStream();
                return (await service.UploadAsync(requestId, file.FileName, content, ct))
                    .ToHttpResult(dto => TypedResults.CreatedAtRoute(dto, "GetDocument", new { id = dto.Id }));
            })
            // Form binding would otherwise demand the built-in antiforgery middleware. UseApiAntiforgery already
            // validates the X-XSRF-TOKEN header on every mutating /api request, this one included.
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .WithMetadata(new RequestSizeLimitAttribute(bodyLimit))
            .WithFormOptions(multipartBodyLengthLimit: bodyLimit)
            .Audited(AuditActions.DocumentUploaded);

        var documents = api.MapGroup("/documents")
            .WithTags("Documents")
            .RequireAuthorization(Policies.Staff);

        documents.MapGet("/{id:int}", async (int id, IDocumentService service, CancellationToken ct) =>
            (await service.GetAsync(id, ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetDocument");

        // The original, for pdf.js. Sent as an attachment with nosniff, and never cached.
        documents.MapGet("/{id:int}/file", async (int id, IDocumentService service, HttpContext http, CancellationToken ct) =>
            (await service.OpenFileAsync(id, ct)).ToHttpResult(file =>
            {
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers.XContentTypeOptions = "nosniff";
                return TypedResults.Stream(file.Content, "application/pdf", file.FileName);
            }));

        documents.MapGet("/{id:int}/text", async (int id, IDocumentService service, HttpContext http, CancellationToken ct) =>
            (await service.GetTextAsync(id, ct)).ToHttpResult(text =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return TypedResults.Ok(text);
            }));

        documents.MapPost("/{id:int}/reprocess", async (int id, IDocumentService service, CancellationToken ct) =>
            (await service.ReprocessAsync(id, ct)).ToHttpResult(TypedResults.Ok))
            .Audited(AuditActions.DocumentReprocessed);

        documents.MapDelete("/{id:int}", async (int id, IDocumentService service, CancellationToken ct) =>
            (await service.DeleteAsync(id, ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .RequireAuthorization(Policies.Supervisor)
            .Audited(AuditActions.DocumentDeleted);

        return api;
    }
}
