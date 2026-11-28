using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Tests.Infrastructure;

public sealed record TestUser(int Id, string Username, string Email, string Password, ApiClient Client, string RefreshToken);

public static class TestUsers
{
    public const string Password = "Lozinka#123";

    public static RegisterRequest NewRegistration(string? username = null) => new()
    {
        Username = username ?? Unique.Name(),
        Email = $"{Unique.Name()}@Example.com",
        Password = Password,
        FirstName = "Ana-Marija",
        LastName = "Šimić"
    };

    // registers through the API and returns the logged in browser
    public static async Task<TestUser> RegisterAsync(this PubApiFactory api, ClientApp app = ClientApp.Attendee)
    {
        var client = api.Client(app);
        var registration = NewRegistration();
        var response = await client.Auth("/auth/register", registration).Expect(HttpStatusCode.OK);

        return new TestUser(
            int.Parse(Claims(client.AccessToken!)["sub"].GetString()!),
            registration.Username, registration.Email, registration.Password, client,
            response.CookieValue(RefreshCookie.Name(app))!);
    }

    // a new user in the organizer app who owns a new organization
    public static async Task<TestUser> OrganizerAsync(this PubApiFactory api)
    {
        var user = await api.RegisterAsync(ClientApp.Organizer);
        await user.Client.Post("/organizations", new OrganizationNameRequest { Name = $"Org {Unique.Name()}" })
            .Expect(HttpStatusCode.Created);
        return user;
    }

    // a logged in admin app browser of a new admin
    public static async Task<ApiClient> AdminAsync(this PubApiFactory api)
    {
        var admin = await InsertAsync(u => u.IsAdmin = true);
        var client = api.Client(ClientApp.Admin);
        await client.Auth("/auth/login", new LoginRequest { Identifier = admin.Username, Password = Password })
            .Expect(HttpStatusCode.OK);
        return client;
    }

    // a user written straight to the database, for states the API can not create (admins, old hashes)
    public static async Task<AppUser> InsertAsync(Action<AppUser>? configure = null, string? password = Password, int iterations = 210_000)
    {
        var user = new AppUser
        {
            Username = Unique.Name(),
            Email = $"{Unique.Name()}@example.com",
            FirstName = "Test",
            LastName = "User",
            CreatedAt = DateTime.UtcNow
        };
        configure?.Invoke(user);

        if (password is not null)
            user.PasswordHash = new PasswordHasher<AppUser>(
                Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions { IterationCount = iterations }))
                .HashPassword(user, password);

        await using var db = TestDatabase.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<AppUser> LoadAsync(int id)
    {
        await using var db = TestDatabase.CreateContext();
        return await db.Users.Include(x => x.ExternalLogins).SingleAsync(x => x.Id == id);
    }

    public static Dictionary<string, JsonElement> Claims(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload += new string('=', (4 - payload.Length % 4) % 4);
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Convert.FromBase64String(payload))!;
    }
}
