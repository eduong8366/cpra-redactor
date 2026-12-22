using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Redactor.Api.IntegrationTests.Infrastructure;

/// <summary>
/// An HttpClient with a cookie jar that copies the XSRF-TOKEN cookie into the X-XSRF-TOKEN header on
/// mutating requests, the way Angular's HttpClient does.
/// </summary>
public sealed class TestApiClient : IDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CookieContainer _cookies = new();
    private readonly XsrfHandler _handler;

    public TestApiClient(HttpMessageHandler serverHandler, Uri baseAddress)
    {
        _handler = new XsrfHandler(_cookies, baseAddress) { InnerHandler = serverHandler };
        Http = new HttpClient(_handler) { BaseAddress = baseAddress };
    }

    public HttpClient Http { get; }

    /// <summary>When false, the X-XSRF-TOKEN header is not sent (to test that the API rejects it).</summary>
    public bool SendXsrfHeader
    {
        get => _handler.SendHeader;
        set => _handler.SendHeader = value;
    }

    public async Task EnsureAntiforgeryAsync()
    {
        var response = await Http.GetAsync(new Uri("/api/v1/auth/antiforgery", UriKind.Relative));
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    public async Task<HttpResponseMessage> PostLoginAsync(string email, string password)
    {
        await EnsureAntiforgeryAsync();
        return await PostAsync("/api/v1/auth/login", new { email, password });
    }

    public async Task LoginAsync(string email, string password)
    {
        var response = await PostLoginAsync(email, password);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    public Task<HttpResponseMessage> GetAsync(string path) => Http.GetAsync(new Uri(path, UriKind.Relative));

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) =>
        Http.PostAsync(new Uri(path, UriKind.Relative), body is null ? null : JsonContent.Create(body, options: Json));

    public Task<HttpResponseMessage> PutAsync(string path, object body) =>
        Http.PutAsync(new Uri(path, UriKind.Relative), JsonContent.Create(body, options: Json));

    public Task<HttpResponseMessage> PatchAsync(string path, object body) =>
        Http.PatchAsync(new Uri(path, UriKind.Relative), JsonContent.Create(body, options: Json));

    public Task<HttpResponseMessage> DeleteAsync(string path) => Http.DeleteAsync(new Uri(path, UriKind.Relative));

    /// <summary>Posts one file as multipart/form-data, as a browser form does.</summary>
    public async Task<HttpResponseMessage> PostFileAsync(string path, byte[] content, string fileName = "document.pdf", string field = "file")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        form.Add(file, field, fileName);
        return await Http.PostAsync(new Uri(path, UriKind.Relative), form);
    }

    public async Task<T> GetJsonAsync<T>(string path)
    {
        var response = await GetAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public void Dispose()
    {
        Http.Dispose();
        _handler.Dispose();
    }

    private sealed class XsrfHandler(CookieContainer cookies, Uri baseAddress) : DelegatingHandler
    {
        public bool SendHeader { get; set; } = true;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!.IsAbsoluteUri ? request.RequestUri : new Uri(baseAddress, request.RequestUri);

            var cookieHeader = cookies.GetCookieHeader(uri);
            if (!string.IsNullOrEmpty(cookieHeader))
            {
                request.Headers.Add("Cookie", cookieHeader);
            }

            var isMutating = request.Method != HttpMethod.Get && request.Method != HttpMethod.Head;
            var xsrf = cookies.GetCookies(uri)["XSRF-TOKEN"]?.Value;
            if (SendHeader && isMutating && xsrf is not null)
            {
                request.Headers.Add("X-XSRF-TOKEN", xsrf);
            }

            var response = await base.SendAsync(request, cancellationToken);

            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var setCookie in setCookies)
                {
                    cookies.SetCookies(uri, setCookie);
                }
            }

            return response;
        }
    }
}
