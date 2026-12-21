using Redactor.Api.Auth;
using Redactor.Api.Common;
using Redactor.Application.Audit;
using Redactor.Application.Deadlines;

namespace Redactor.Api.Deadlines;

internal static class DeadlineEndpoints
{
    public static RouteGroupBuilder MapDeadlineEndpoints(this RouteGroupBuilder api)
    {
        var deadlines = api.MapGroup("/deadlines")
            .WithTags("Deadlines")
            .RequireAuthorization(Policies.Staff);

        deadlines.MapGet("/preview", async (DateOnly receivedDate, IDeadlineService service, CancellationToken ct) =>
            (await service.PreviewAsync(receivedDate, ct)).ToHttpResult(TypedResults.Ok));

        deadlines.MapGet("/rules", async (IDeadlineService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListRulesAsync(ct)));

        deadlines.MapGet("/holidays", async (int year, IDeadlineService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListHolidaysAsync(year, ct)));

        // Changing the calendar affects every future calculation, so only Supervisors can do it.
        deadlines.MapPost("/holidays", async (AddHolidayCommand body, IDeadlineService service, CancellationToken ct) =>
            (await service.AddHolidayAsync(body, ct)).ToHttpResult(h => TypedResults.Created($"/api/v1/deadlines/holidays/{h.Date:yyyy-MM-dd}", h)))
            .RequireAuthorization(Policies.Supervisor)
            .Audited(AuditActions.HolidayAdded);

        deadlines.MapDelete("/holidays/{date}", async (DateOnly date, IDeadlineService service, CancellationToken ct) =>
            (await service.RemoveHolidayAsync(date, ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .RequireAuthorization(Policies.Supervisor)
            .Audited(AuditActions.HolidayRemoved);

        return api;
    }
}
