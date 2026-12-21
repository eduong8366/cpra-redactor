using Redactor.Api.Auth;
using Redactor.Api.Common;
using Redactor.Application.Audit;
using Redactor.Application.Requests;
using Redactor.Domain.Requests;

namespace Redactor.Api.Requests;

internal static class RequestEndpoints
{
    public static RouteGroupBuilder MapRequestEndpoints(this RouteGroupBuilder api)
    {
        var requests = api.MapGroup("/requests")
            .WithTags("Requests")
            .RequireAuthorization(Policies.Staff);

        requests.MapGet("/", async (
                RequestStatus? status,
                DeadlineFilter? deadline,
                int? page,
                int? pageSize,
                IRecordsRequestService service,
                CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(new RequestListQuery(status, page, pageSize, deadline), ct)));

        requests.MapGet("/{id:int}", async (int id, IRecordsRequestService service, CancellationToken ct) =>
            (await service.GetAsync(id, ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetRequest");

        requests.MapPost("/", async (CreateRequestCommand body, IRecordsRequestService service, CancellationToken ct) =>
            (await service.CreateAsync(body, ct)).ToHttpResult(dto => TypedResults.CreatedAtRoute(dto, "GetRequest", new { id = dto.Id })))
            .Audited(AuditActions.RequestCreated);

        requests.MapPut("/{id:int}", async (int id, UpdateRequestCommand body, IRecordsRequestService service, CancellationToken ct) =>
            (await service.UpdateAsync(id, body, ct)).ToHttpResult(TypedResults.Ok))
            .Audited(AuditActions.RequestUpdated);

        requests.MapGet("/{id:int}/deadline-preview", async (int id, IRecordsRequestService service, CancellationToken ct) =>
            (await service.PreviewDeadlineAsync(id, ct)).ToHttpResult(TypedResults.Ok));

        // §7922.535(b): the notice comes from the head of the agency or a designee, so Supervisors only.
        requests.MapPost("/{id:int}/extension", async (int id, ExtendDeadlineCommand body, IRecordsRequestService service, CancellationToken ct) =>
            (await service.ExtendAsync(id, body, ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(Policies.Supervisor)
            .Audited(AuditActions.RequestExtended);

        return api;
    }
}
