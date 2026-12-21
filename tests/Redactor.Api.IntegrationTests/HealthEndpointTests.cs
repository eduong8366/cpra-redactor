using System.Net;
using Redactor.Api.IntegrationTests.Infrastructure;

namespace Redactor.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class HealthEndpointTests(ApiFactory factory)
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/api/v1/ping")]
    public async Task Endpoint_returns_ok(string path)
    {
        using var client = factory.CreateApiClient();

        var response = await client.GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unknown_api_route_returns_404_not_spa_shell()
    {
        using var client = factory.CreateApiClient();

        var response = await client.GetAsync("/api/v1/does-not-exist");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
