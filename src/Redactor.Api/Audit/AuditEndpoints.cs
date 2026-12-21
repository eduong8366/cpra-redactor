using Redactor.Api.Auth;
using Redactor.Application.Audit;

namespace Redactor.Api.Audit;

internal static class AuditEndpoints
{
    public static RouteGroupBuilder MapAuditEndpoints(this RouteGroupBuilder api)
    {
        var audit = api.MapGroup("/audit")
            .WithTags("Audit")
            .RequireAuthorization(Policies.Supervisor);

        audit.MapGet("/", async (
                int? requestId,
                int? documentId,
                DateTime? from,
                DateTime? to,
                int? page,
                int? pageSize,
                IAuditReader reader,
                CancellationToken ct) =>
            TypedResults.Ok(await reader.QueryAsync(
                new AuditQuery(requestId, documentId, ToUtc(from), ToUtc(to), page, pageSize), ct)));

        audit.MapGet("/verify-chain", async (IAuditReader reader, CancellationToken ct) =>
            TypedResults.Ok(await reader.VerifyChainAsync(ct)));

        return api;
    }

    private static DateTime? ToUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value!.Value, DateTimeKind.Utc),
    };
}
