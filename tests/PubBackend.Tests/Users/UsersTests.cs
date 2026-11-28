using System.Net;
using System.Text.Json;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Users;

public class UsersTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    [Fact]
    public async Task Public_user_data_has_no_email_or_names()
    {
        var user = await api.RegisterAsync();

        var response = await api.Client(app: null).Get($"/users/{user.Id}").Expect(HttpStatusCode.OK);
        var json = await response.Read<JsonElement>();
        Assert.Equal(user.Username, json.GetProperty("username").GetString());
        Assert.False(json.TryGetProperty("email", out _));
        Assert.False(json.TryGetProperty("firstName", out _));

        var list = await api.Client(app: null).Get($"/users?username={user.Username}").Expect(HttpStatusCode.OK);
        var text = await list.Content.ReadAsStringAsync();
        Assert.Contains(user.Username, text);
        Assert.DoesNotContain(user.Email, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unknown_user_is_404() =>
        await api.Client().Get("/users/999999999").Expect(HttpStatusCode.NotFound, "not_found");

    [Fact]
    public async Task Search_ignores_case_and_sorts()
    {
        var prefix = Unique.Name()[..8];
        var a = await TestUsers.InsertAsync(u => { u.Username = prefix + "b"; u.Rating = 1100; u.CreatedAt = DateTime.UtcNow.AddDays(-2); });
        var b = await TestUsers.InsertAsync(u => { u.Username = prefix + "a"; u.Rating = 900; u.CreatedAt = DateTime.UtcNow.AddDays(-1); });
        // deleted accounts are not listed
        await TestUsers.InsertAsync(u => { u.Username = prefix + "c"; u.DeletedAt = DateTime.UtcNow; });

        async Task<int[]> Search(string query) =>
            (await (await api.Client().Get($"/users?username={query}").Expect(HttpStatusCode.OK))
                .Read<PagedResult<UserBriefDto>>()).Items.Select(x => x.Id).ToArray();

        var upper = prefix.ToUpperInvariant();
        Assert.Equal([a.Id, b.Id], await Search(upper));
        Assert.Equal([a.Id, b.Id], await Search($"{upper}&sort=Rating"));
        Assert.Equal([b.Id, a.Id], await Search($"{upper}&sort=Username"));
        Assert.Equal([b.Id, a.Id], await Search($"{upper}&sort=Newest"));
    }

    [Fact]
    public async Task Search_without_a_name_pages_everyone()
    {
        await api.RegisterAsync();
        await api.RegisterAsync();

        var page = await (await api.Client().Get("/users?username=%20&pageSize=1&page=2").Expect(HttpStatusCode.OK))
            .Read<PagedResult<UserBriefDto>>();

        Assert.Single(page.Items);
        Assert.Equal(2, page.Page);
        Assert.True(page.TotalCount >= 2);
    }

    [Fact]
    public async Task Search_checks_the_page_size() =>
        await api.Client().Get("/users?pageSize=101").Expect(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Me_needs_a_login() =>
        await api.Client().Get("/users/me").Expect(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Me_shows_the_own_account()
    {
        var user = await api.RegisterAsync();

        var me = await (await user.Client.Get("/users/me").Expect(HttpStatusCode.OK)).Read<CurrentUserDto>();

        Assert.Equal(user.Id, me.Id);
        Assert.Equal(user.Email, me.Email);
        Assert.Equal("Ana-Marija", me.FirstName);
        Assert.Equal("Šimić", me.LastName);
        Assert.Equal(1000, me.Rating);
        Assert.True(me.HasPassword);
        Assert.False(me.GoogleLinked);
        Assert.False(me.IsAdmin);
    }

    [Fact]
    public async Task Update_profile()
    {
        var user = await api.RegisterAsync();
        var username = Unique.Name();

        var me = await (await user.Client.Put("/users/me",
                new UpdateProfileRequest { Username = username, FirstName = "Đurđa", LastName = "O'Neil" })
            .Expect(HttpStatusCode.OK)).Read<CurrentUserDto>();

        Assert.Equal(username, me.Username);
        Assert.Equal("Đurđa", me.FirstName);

        // keeping the own username is not a conflict
        await user.Client.Put("/users/me", new UpdateProfileRequest { Username = username.ToUpperInvariant(), FirstName = "A", LastName = "B" })
            .Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Update_profile_to_a_taken_username_is_409()
    {
        var user = await api.RegisterAsync();
        var other = await api.RegisterAsync();
        await user.Client.Put("/users/me", new UpdateProfileRequest { Username = other.Username, FirstName = "A", LastName = "B" })
            .Expect(HttpStatusCode.Conflict, "username_taken");
    }

    [Fact]
    public async Task Update_profile_validates_names() =>
        await (await api.RegisterAsync()).Client.Put("/users/me",
                new UpdateProfileRequest { Username = Unique.Name(), FirstName = "R2D2", LastName = "B" })
            .Expect(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Delete_needs_the_password()
    {
        var user = await api.RegisterAsync();
        await user.Client.Post("/users/me/delete", new DeleteAccountRequest()).Expect(HttpStatusCode.BadRequest, "wrong_password");
        await user.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = "Wrong#123" })
            .Expect(HttpStatusCode.BadRequest, "wrong_password");
    }

    [Fact]
    public async Task Delete_anonymizes_the_account_and_ends_everything()
    {
        var user = await api.RegisterAsync();
        await user.Client.Post("/auth/google/link", new GoogleLinkRequest { IdToken = api.Google.Token() }).Expect(HttpStatusCode.NoContent);

        await user.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = user.Password }).Expect(HttpStatusCode.NoContent);

        var stored = await TestUsers.LoadAsync(user.Id);
        Assert.Equal($"deleted_{user.Id}", stored.Username);
        Assert.Equal($"deleted_{user.Id}@deleted.invalid", stored.Email);
        Assert.Equal("", stored.FirstName);
        Assert.Null(stored.PasswordHash);
        Assert.NotNull(stored.DeletedAt);
        Assert.Empty(stored.ExternalLogins);

        await api.Client().Get($"/users/{user.Id}").Expect(HttpStatusCode.NotFound);
        await user.Client.Get("/users/me").Expect(HttpStatusCode.Unauthorized);
        await user.Client.Put("/users/me", new UpdateProfileRequest { Username = Unique.Name(), FirstName = "A", LastName = "B" })
            .Expect(HttpStatusCode.Unauthorized);
        await user.Client.Post("/auth/refresh").Expect(HttpStatusCode.Unauthorized);
        await api.Client().Post("/auth/login", new LoginRequest { Identifier = user.Email, Password = user.Password })
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_Google_only_account_is_deleted_without_a_password()
    {
        var client = api.Client();
        await client.Auth("/auth/google", new GoogleSignInRequest { IdToken = api.Google.Token(), Username = Unique.Name() })
            .Expect(HttpStatusCode.OK);

        await client.Post("/users/me/delete", new DeleteAccountRequest()).Expect(HttpStatusCode.NoContent);
    }
}
