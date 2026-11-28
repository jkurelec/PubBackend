using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using PubBackend.Auth;
using PubBackend.Dtos;

namespace PubBackend.Tests.Infrastructure;

// One browser: its own cookies, the app header, and the last access token.
public sealed class ApiClient(HttpClient http, ClientApp? app)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public HttpClient Http { get; } = http;
    public string? AccessToken { get; set; }

    // for a client without cookie handling: the Cookie header to send, e.g. an old refresh token
    public string? Cookie { get; set; }

    public Task<HttpResponseMessage> Get(string path) => Send(HttpMethod.Get, path);
    public Task<HttpResponseMessage> Post(string path, object? body = null) => Send(HttpMethod.Post, path, body);
    public Task<HttpResponseMessage> Put(string path, object? body = null) => Send(HttpMethod.Put, path, body);
    public Task<HttpResponseMessage> Delete(string path) => Send(HttpMethod.Delete, path);

    public async Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (app is not null)
            request.Headers.Add(ClientAppHeader.Name, app.Value.ToString().ToLowerInvariant());
        if (AccessToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        if (Cookie is not null)
            request.Headers.Add("Cookie", Cookie);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);

        return await Http.SendAsync(request);
    }

    // sends the request and keeps the access token of a successful auth response
    public async Task<HttpResponseMessage> Auth(string path, object? body = null)
    {
        var response = await Post(path, body);
        if (response.StatusCode == HttpStatusCode.OK)
            AccessToken = (await response.Read<AccessTokenResponse>()).AccessToken;
        return response;
    }
}

public static class ResponseExtensions
{
    public static async Task<T> Read<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(ApiClient.Json))!;

    public static async Task<string?> Code(this HttpResponseMessage response)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    public static string? SetCookie(this HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    // the cookie value of a Set-Cookie header, "" when it deletes the cookie
    public static string? CookieValue(this HttpResponseMessage response, string name) =>
        response.SetCookie(name)?.Split(';')[0][(name.Length + 1)..];

    public static async Task<HttpResponseMessage> Expect(this Task<HttpResponseMessage> call, HttpStatusCode status, string? code = null)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"expected {(int)status} but got {(int)response.StatusCode}: {body}");
        if (code is not null)
            Assert.Equal(code, await response.Code());
        return response;
    }
}

public static class Unique
{
    public static string Name() => $"u{Guid.NewGuid():N}"[..16];
}
