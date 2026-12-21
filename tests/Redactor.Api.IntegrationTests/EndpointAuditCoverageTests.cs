using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Redactor.Api.Common;
using Redactor.Api.IntegrationTests.Infrastructure;

namespace Redactor.Api.IntegrationTests;

/// <summary>
/// Every mutating API endpoint must declare the audit action it writes. Behavior tests check that the
/// rows are actually written; this catches a new endpoint that forgets.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class EndpointAuditCoverageTests(ApiFactory factory)
{
    private static readonly string[] MutatingMethods = ["POST", "PUT", "PATCH", "DELETE"];

    [Fact]
    public void Every_mutating_api_endpoint_is_audited()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        var mutating = endpoints
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) == true)
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Any(m => MutatingMethods.Contains(m)) == true)
            .ToList();

        mutating.ShouldNotBeEmpty();
        var unaudited = mutating
            .Where(e => e.Metadata.GetMetadata<AuditedEndpointMetadata>() is null)
            .Select(e => $"{string.Join(",", e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)} {e.RoutePattern.RawText}")
            .ToList();

        unaudited.ShouldBeEmpty();
    }
}
