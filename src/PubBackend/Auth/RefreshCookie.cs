namespace PubBackend.Auth;

// Each app has its own cookie, so logging in to the organizer app in a browser
// does not replace the attendee app's session in the same browser.
public static class RefreshCookie
{
    public static string Name(ClientApp app) => $"pub_rt_{app.ToString().ToLowerInvariant()}";

    public static string? Read(HttpRequest request, ClientApp app) =>
        request.Cookies.TryGetValue(Name(app), out var token) && !string.IsNullOrWhiteSpace(token) ? token : null;

    public static void Set(HttpResponse response, ClientApp app, string token, DateTimeOffset expiresAt) =>
        response.Cookies.Append(Name(app), token, Options(expiresAt));

    public static void Clear(HttpResponse response, ClientApp app) =>
        response.Cookies.Delete(Name(app), Options(null));

    // the frontends run on other origins, so the cookie must be SameSite=None, which requires Secure;
    // the path keeps the browser from sending it to anything but the auth endpoints
    private static CookieOptions Options(DateTimeOffset? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.None,
        Path = "/auth",
        Expires = expiresAt,
        IsEssential = true
    };
}
