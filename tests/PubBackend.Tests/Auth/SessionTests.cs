using System.Net;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Auth;

// refresh, rotation, theft detection and logout through the API
public class SessionTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    private static string Cookie(ClientApp app, string token) => $"{RefreshCookie.Name(app)}={token}";

    [Fact]
    public async Task Refresh_rotates_the_token_and_keeps_the_session_id()
    {
        var user = await api.RegisterAsync();
        var sid = TestUsers.Claims(user.Client.AccessToken!)["sid"].GetString();

        var response = await user.Client.Auth("/auth/refresh").Expect(HttpStatusCode.OK);

        var newToken = response.CookieValue(RefreshCookie.Name(ClientApp.Attendee));
        Assert.False(string.IsNullOrEmpty(newToken));
        Assert.NotEqual(user.RefreshToken, newToken);
        Assert.Equal(sid, TestUsers.Claims(user.Client.AccessToken!)["sid"].GetString());

        // the browser now has the new cookie and can go on refreshing
        await user.Client.Auth("/auth/refresh").Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_without_cookie_is_401()
    {
        await api.RawClient().Post("/auth/refresh").Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");
        await api.RawClient(cookie: Cookie(ClientApp.Attendee, "")).Post("/auth/refresh")
            .Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");
    }

    [Fact]
    public async Task Refresh_with_unknown_token_is_401_and_clears_the_cookie()
    {
        var response = await api.RawClient(cookie: Cookie(ClientApp.Attendee, "nope")).Post("/auth/refresh")
            .Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");

        Assert.Equal("", response.CookieValue(RefreshCookie.Name(ClientApp.Attendee)));
    }

    [Fact]
    public async Task A_refresh_token_only_works_for_its_own_app()
    {
        var user = await api.RegisterAsync();

        // the attendee token put in the organizer cookie, asking for an organizer token
        await api.RawClient(ClientApp.Organizer, Cookie(ClientApp.Organizer, user.RefreshToken)).Post("/auth/refresh")
            .Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");

        // and it still works in its own app
        await api.RawClient(ClientApp.Attendee, Cookie(ClientApp.Attendee, user.RefreshToken)).Post("/auth/refresh")
            .Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Apps_have_separate_sessions_in_one_browser()
    {
        var user = await api.RegisterAsync();
        var browser = user.Client.Http;

        var organizer = new ApiClient(browser, ClientApp.Organizer);
        await organizer.Auth("/auth/login", new LoginRequest { Identifier = user.Username, Password = user.Password })
            .Expect(HttpStatusCode.OK);

        await new ApiClient(browser, ClientApp.Attendee).Auth("/auth/refresh").Expect(HttpStatusCode.OK);
        await organizer.Auth("/auth/refresh").Expect(HttpStatusCode.OK);
        Assert.Equal("pub-organizer", TestUsers.Claims(organizer.AccessToken!)["aud"].GetString());
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var user = await api.RegisterAsync();

        var response = await user.Client.Post("/auth/logout").Expect(HttpStatusCode.NoContent);
        Assert.Equal("", response.CookieValue(RefreshCookie.Name(ClientApp.Attendee)));

        // the token of the ended session, sent again
        await api.RawClient(cookie: Cookie(ClientApp.Attendee, user.RefreshToken)).Post("/auth/refresh")
            .Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");
    }

    [Fact]
    public async Task Logout_without_a_session_still_succeeds()
    {
        await api.RawClient().Post("/auth/logout").Expect(HttpStatusCode.NoContent);
        await api.RawClient(cookie: Cookie(ClientApp.Attendee, "unknown")).Post("/auth/logout").Expect(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Logout_of_one_app_does_not_end_another_apps_session()
    {
        var user = await api.RegisterAsync();

        // the attendee token sent to the organizer logout
        await api.RawClient(ClientApp.Organizer, Cookie(ClientApp.Organizer, user.RefreshToken)).Post("/auth/logout")
            .Expect(HttpStatusCode.NoContent);

        await user.Client.Auth("/auth/refresh").Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_second_refresh_right_after_the_first_is_a_concurrent_tab()
    {
        var user = await api.RegisterAsync();
        await user.Client.Auth("/auth/refresh").Expect(HttpStatusCode.OK);

        // another tab sent the old token at the same time
        var response = await api.RawClient(cookie: Cookie(ClientApp.Attendee, user.RefreshToken)).Post("/auth/refresh")
            .Expect(HttpStatusCode.OK);
        Assert.Null(response.SetCookie(RefreshCookie.Name(ClientApp.Attendee)));
    }

    [Fact]
    public async Task A_replaced_token_used_later_ends_the_whole_login()
    {
        await using var own = new PubApiFactory();
        var user = await own.RegisterAsync();
        await user.Client.Auth("/auth/refresh").Expect(HttpStatusCode.OK);

        own.Time.Advance(TimeSpan.FromSeconds(31));

        await own.RawClient(cookie: Cookie(ClientApp.Attendee, user.RefreshToken)).Post("/auth/refresh")
            .Expect(HttpStatusCode.Unauthorized, "refresh_token_reused");

        // the thief's copy is gone, and so is the real user's newer token
        await user.Client.Post("/auth/refresh").Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");
    }

    [Fact]
    public async Task An_expired_session_can_not_be_refreshed()
    {
        await using var own = new PubApiFactory();
        var user = await own.RegisterAsync();

        own.Time.Advance(TimeSpan.FromDays(31));

        await user.Client.Post("/auth/refresh").Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");
    }

    [Fact]
    public async Task A_session_of_a_deleted_user_can_not_be_refreshed()
    {
        var user = await api.RegisterAsync();

        // a deleted account normally has no sessions; this checks the guard behind that
        await using (var db = TestDatabase.CreateContext())
            await db.Users.Where(x => x.Id == user.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.DeletedAt, DateTime.UtcNow));

        await user.Client.Post("/auth/refresh").Expect(HttpStatusCode.Unauthorized, "invalid_refresh_token");
    }
}
