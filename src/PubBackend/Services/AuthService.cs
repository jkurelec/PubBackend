using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Services;

// a successful login of any kind: who, and the refresh token for the cookie
public sealed record AuthResult(AppUser User, IssuedRefreshToken RefreshToken);

public sealed class AuthService(
    PubDbContext db,
    IPasswordHasher<AppUser> hasher,
    SessionService sessions,
    IGoogleTokenValidator google,
    TimeProvider time)
{
    // checked against when the user does not exist, so a login takes as long either way
    // and the response time does not tell which usernames exist
    public const string DeletedUsernamePrefix = "deleted_";

    private static readonly AppUser DummyUser = new();
    private static string? _dummyHash;

    public async Task<AuthResult> RegisterAsync(RegisterRequest request, ClientApp app, CancellationToken ct)
    {
        if (app == ClientApp.Admin)
            throw new ForbiddenException("Accounts can not be registered in the admin app.", "admin_registration");

        await EnsureUsernameFreeAsync(request.Username, null, ct);
        await EnsureEmailFreeAsync(request.Email, null, ct);

        var user = new AppUser
        {
            Username = request.Username,
            Email = request.Email.Trim(),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            CreatedAt = time.GetUtcNow().UtcDateTime
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return new AuthResult(user, await sessions.StartAsync(user, app, ct));
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, ClientApp app, CancellationToken ct)
    {
        var identifier = request.Identifier.Trim();

        // citext: both comparisons ignore letter case; a username can not contain @, so they never clash
        var user = await db.Users.SingleOrDefaultAsync(
            x => x.DeletedAt == null && (x.Username == identifier || x.Email == identifier), ct);

        if (user?.PasswordHash is null)
        {
            hasher.VerifyHashedPassword(DummyUser, DummyHash(), request.Password);
            throw InvalidCredentials();
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
            throw InvalidCredentials();

        // the hash was made with older settings, e.g. fewer iterations; upgrade it while we have the password
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, request.Password);
            await db.SaveChangesAsync(ct);
        }

        EnsureAppAllowed(user, app);
        return new AuthResult(user, await sessions.StartAsync(user, app, ct));
    }

    // Signs in with a linked Google account, or creates an account for a new Google user.
    // An existing account with the same email is never taken over: its owner links Google
    // from the profile after logging in with the password.
    public async Task<AuthResult> GoogleSignInAsync(GoogleSignInRequest request, ClientApp app, CancellationToken ct)
    {
        var identity = await google.ValidateAsync(request.IdToken);

        var linked = await db.UserExternalLogins
            .Include(x => x.User)
            .SingleOrDefaultAsync(x => x.Provider == ExternalLoginProviders.Google
                && x.ProviderUserId == identity.Subject
                && x.User.DeletedAt == null, ct);

        if (linked is not null)
        {
            EnsureAppAllowed(linked.User, app);
            return new AuthResult(linked.User, await sessions.StartAsync(linked.User, app, ct));
        }

        if (app == ClientApp.Admin)
            throw new ForbiddenException("Accounts can not be registered in the admin app.", "admin_registration");

        if (!identity.EmailVerified)
            throw new BadRequestException("Your Google email is not verified.", "google_email_unverified");

        if (await db.Users.AnyAsync(x => x.Email == identity.Email, ct))
            throw new ConflictException(
                "An account with this email already exists. Log in with your password and link Google in your profile.",
                "account_exists_link_required");

        if (request.Username is null)
            throw new BadRequestException("Choose a username to finish creating your account.", "username_required");

        await EnsureUsernameFreeAsync(request.Username, null, ct);

        var now = time.GetUtcNow().UtcDateTime;
        var user = new AppUser
        {
            Username = request.Username,
            Email = identity.Email,
            FirstName = Truncate(identity.GivenName),
            LastName = Truncate(identity.FamilyName),
            CreatedAt = now,
            ExternalLogins =
            [
                new UserExternalLogin
                {
                    Provider = ExternalLoginProviders.Google,
                    ProviderUserId = identity.Subject,
                    Email = identity.Email,
                    LinkedAt = now
                }
            ]
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return new AuthResult(user, await sessions.StartAsync(user, app, ct));
    }

    public async Task LinkGoogleAsync(int userId, string idToken, CancellationToken ct)
    {
        var identity = await google.ValidateAsync(idToken);

        var owner = await db.UserExternalLogins
            .Where(x => x.Provider == ExternalLoginProviders.Google && x.ProviderUserId == identity.Subject)
            .Select(x => (int?)x.UserId)
            .SingleOrDefaultAsync(ct);

        if (owner == userId)
            return;

        if (owner is not null)
            throw new ConflictException("This Google account is linked to another user.", "google_linked_elsewhere");

        if (await db.UserExternalLogins.AnyAsync(x => x.UserId == userId && x.Provider == ExternalLoginProviders.Google, ct))
            throw new ConflictException("Another Google account is already linked. Unlink it first.", "google_already_linked");

        db.UserExternalLogins.Add(new UserExternalLogin
        {
            UserId = userId,
            Provider = ExternalLoginProviders.Google,
            ProviderUserId = identity.Subject,
            Email = identity.Email,
            LinkedAt = time.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task UnlinkGoogleAsync(int userId, CancellationToken ct)
    {
        var user = await GetActiveUserAsync(userId, ct);

        // without a password the user could never log in again
        if (user.PasswordHash is null)
            throw new BadRequestException("Set a password before unlinking Google.", "password_required");

        await db.UserExternalLogins
            .Where(x => x.UserId == userId && x.Provider == ExternalLoginProviders.Google)
            .ExecuteDeleteAsync(ct);
    }

    public async Task ChangePasswordAsync(int userId, Guid sessionId, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await GetActiveUserAsync(userId, ct);

        if (user.PasswordHash is not null)
            VerifyPassword(user, request.CurrentPassword);

        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);

        // whoever might know the old password is logged out everywhere but here
        await sessions.RevokeAllForUserAsync(userId, sessionId, ct);
    }

    public async Task ChangeEmailAsync(int userId, Guid sessionId, ChangeEmailRequest request, CancellationToken ct)
    {
        var user = await GetActiveUserAsync(userId, ct);

        if (user.PasswordHash is null)
            throw new BadRequestException("Set a password before changing your email.", "password_required");

        VerifyPassword(user, request.Password);
        await EnsureEmailFreeAsync(request.NewEmail, userId, ct);

        user.Email = request.NewEmail.Trim();
        await db.SaveChangesAsync(ct);
        await sessions.RevokeAllForUserAsync(userId, sessionId, ct);
    }

    // only for accounts that have a password, the callers check that first
    public void VerifyPassword(AppUser user, string? password)
    {
        if (string.IsNullOrEmpty(password)
            || hasher.VerifyHashedPassword(user, user.PasswordHash!, password) == PasswordVerificationResult.Failed)
            throw new BadRequestException("The current password is wrong.", "wrong_password");
    }

    public async Task<AppUser> GetActiveUserAsync(int userId, CancellationToken ct) =>
        await db.Users.SingleOrDefaultAsync(x => x.Id == userId && x.DeletedAt == null, ct)
            ?? throw new UnauthorizedException();

    public async Task EnsureUsernameFreeAsync(string username, int? exceptUserId, CancellationToken ct)
    {
        // reserved for anonymized accounts
        if (username.StartsWith(DeletedUsernamePrefix, StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("That username is not allowed.", "username_reserved");

        if (await db.Users.AnyAsync(x => x.Username == username && x.Id != exceptUserId, ct))
            throw new ConflictException("That username is taken.", "username_taken");
    }

    private async Task EnsureEmailFreeAsync(string email, int? exceptUserId, CancellationToken ct)
    {
        var trimmed = email.Trim();
        if (await db.Users.AnyAsync(x => x.Email == trimmed && x.Id != exceptUserId, ct))
            throw new ConflictException("An account with that email already exists.", "email_taken");
    }

    private static void EnsureAppAllowed(AppUser user, ClientApp app)
    {
        if (app == ClientApp.Admin && !user.IsAdmin)
            throw new ForbiddenException("Only admins can use the admin app.", "not_admin");
    }

    private string DummyHash() => _dummyHash ??= hasher.HashPassword(DummyUser, Guid.NewGuid().ToString());

    private static UnauthorizedException InvalidCredentials() =>
        new("Wrong username, email or password.", "invalid_credentials");

    private static string Truncate(string? value) =>
        value is null ? "" : value.Length <= ValidationRules.PersonNameMaxLength ? value : value[..ValidationRules.PersonNameMaxLength];
}
