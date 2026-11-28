using System.Collections.Concurrent;
using PubBackend.Auth;
using PubBackend.Common;

namespace PubBackend.Tests.Infrastructure;

// Stands in for Google: a test registers an identity and gets the "ID token" that maps to it.
public sealed class FakeGoogle : IGoogleTokenValidator
{
    private readonly ConcurrentDictionary<string, GoogleIdentity> _tokens = new();

    public string Token(GoogleIdentity identity)
    {
        var token = $"google-{Guid.NewGuid():N}";
        _tokens[token] = identity;
        return token;
    }

    public string Token(string? email = null, bool verified = true, string? given = "Ivana", string? family = "Horvat") =>
        Token(new GoogleIdentity(Guid.NewGuid().ToString("N"), email ?? $"{Unique.Name()}@gmail.com", verified, given, family));

    public Task<GoogleIdentity> ValidateAsync(string idToken) =>
        _tokens.TryGetValue(idToken, out var identity)
            ? Task.FromResult(identity)
            : throw new UnauthorizedException("Invalid Google token.", "invalid_google_token");
}
