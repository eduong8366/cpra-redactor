using Redactor.Api.Auth;
using Redactor.Api.Common;
using Redactor.Application.Audit;
using Redactor.Application.Exports;
using Redactor.Application.Workflow;

namespace Redactor.Api.Workflow;

internal static class WorkflowEndpoints
{
    public static RouteGroupBuilder MapWorkflowEndpoints(this RouteGroupBuilder api)
    {
        var documents = api.MapGroup("/documents")
            .WithTags("Workflow")
            .RequireAuthorization(Policies.Staff);

        // Approval history, exports and what the signed-in user may do next.
        documents.MapGet("/{id:int}/workflow", async (int id, IWorkflowService service, HttpContext http, CancellationToken ct) =>
            (await service.GetAsync(id, ct)).ToHttpResult(workflow =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return TypedResults.Ok(workflow);
            }));

        documents.MapPost("/{id:int}/submit", async (int id, IWorkflowService service, CancellationToken ct) =>
            (await service.SubmitAsync(id, ct)).ToHttpResult(TypedResults.Ok))
            .Audited(AuditActions.DocumentSubmitted);

        documents.MapPost("/{id:int}/approve", async (int id, WorkflowDecisionCommand? body, IWorkflowService service, CancellationToken ct) =>
            (await service.ApproveAsync(id, body ?? new WorkflowDecisionCommand(null), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(Policies.Supervisor)
            .Audited(AuditActions.DocumentApproved);

        documents.MapPost("/{id:int}/return", async (int id, WorkflowDecisionCommand body, IWorkflowService service, CancellationToken ct) =>
            (await service.ReturnAsync(id, body, ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(Policies.Supervisor)
            .Audited(AuditActions.DocumentReturned);

        // Redacts, sanitizes and verifies. 201 either way: a failed export is recorded with its report.
        documents.MapPost("/{id:int}/exports", async (int id, IExportService service, CancellationToken ct) =>
            (await service.CreateAsync(id, ct)).ToHttpResult(export => TypedResults.CreatedAtRoute(export, "GetExport", new { id = export.Id })))
            .WithTags("Exports")
            .RequireAuthorization(Policies.Supervisor)
            .Audited(AuditActions.ExportCreated);

        var exports = api.MapGroup("/exports")
            .WithTags("Exports")
            .RequireAuthorization(Policies.Staff);

        exports.MapGet("/{id:long}", async (long id, IExportService service, HttpContext http, CancellationToken ct) =>
            (await service.GetAsync(id, ct)).ToHttpResult(export =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return TypedResults.Ok(export);
            }))
            .WithName("GetExport");

        // The release copy. Only a verified, current export; each download is audited.
        exports.MapGet("/{id:long}/file", async (long id, IExportService service, HttpContext http, CancellationToken ct) =>
            (await service.OpenFileAsync(id, ct)).ToHttpResult(file =>
            {
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers.XContentTypeOptions = "nosniff";
                return TypedResults.Stream(file.Content, "application/pdf", file.FileName);
            }))
            .Audited(AuditActions.ExportDownloaded);

        return api;
    }
}
