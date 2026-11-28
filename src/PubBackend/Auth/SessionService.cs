using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;

namespace PubBackend.Auth;

// a new refresh token to put in the cookie, and the session family it belongs to
public sealed record IssuedRefreshToken(string Token, DateTimeOffset ExpiresAt, Guid FamilyId);

// NewToken is null when the refresh came right after another refresh of the same token:
// the browser already got the new cookie from the first one, so only an access token is returned
public sealed record RefreshResult(AppUser User, Guid FamilyId, IssuedRefreshToken? NewToken);

public sealed class SessionService(PubDbContext db, IOptions<AuthOptions> options, TimeProvider time)
{
    // two tabs refreshing at the same moment both send the old token; the later one within this window is not theft
    private static readonly TimeSpan ConcurrentRefreshGrace = TimeSpan.FromSeconds(30);

    public async Task<IssuedRefreshToken> StartAsync(AppUser user, ClientApp app, CancellationToken ct)
    {
        var (session, token) = NewSession(user.Id, app, Guid.NewGuid());
        db.UserSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return new IssuedRefreshToken(token, session.ExpiresAt, session.FamilyId);
    }

    public async Task<RefreshResult> RefreshAsync(string token, ClientApp app, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var hash = Hash(token);
        var session = await db.UserSessions
            .Include(x => x.User)
            .SingleOrDefaultAsync(x => x.TokenHash == hash, ct);

        // a token of another app is treated like an unknown one, it can never be swapped for this app's token
        if (session is null || session.App != app)
            throw new UnauthorizedException("Session not found.", "invalid_refresh_token");

        if (session.RevokedAt is not null)
        {
            if (session.ReplacedById is null)
                throw new UnauthorizedException("Session ended.", "invalid_refresh_token");

            if (now - session.RevokedAt.Value <= ConcurrentRefreshGrace)
                return new RefreshResult(session.User, session.FamilyId, null);

            // a replaced token came back: someone else has a copy, so the whole login is ended
            await RevokeFamilyAsync(session.FamilyId, ct);
            throw new UnauthorizedException("Session ended.", "refresh_token_reused");
        }

        if (session.ExpiresAt <= now || session.User.DeletedAt is not null)
            throw new UnauthorizedException("Session expired.", "invalid_refresh_token");

        var (next, nextToken) = NewSession(session.UserId, app, session.FamilyId);
        session.RevokedAt = now;
        session.ReplacedBy = next;

        try
        {
            // one transaction: the new row and the replaced old one
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // another request rotated this token first and set the cookie; nothing of this one was saved
            db.ChangeTracker.Clear();
            return new RefreshResult(session.User, session.FamilyId, null);
        }

        return new RefreshResult(session.User, session.FamilyId,
            new IssuedRefreshToken(nextToken, next.ExpiresAt, next.FamilyId));
    }

    // logout; returns false for an unknown token or a token of another app
    public async Task<bool> EndAsync(string token, ClientApp app, CancellationToken ct)
    {
        var hash = Hash(token);
        var session = await db.UserSessions.SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (session is null || session.App != app)
            return false;

        await RevokeFamilyAsync(session.FamilyId, ct);
        return true;
    }

    public Task RevokeFamilyAsync(Guid familyId, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return db.UserSessions
            .Where(x => x.FamilyId == familyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
    }

    // after a password or email change every other login of the user ends
    public Task RevokeAllForUserAsync(int userId, Guid? exceptFamilyId, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return db.UserSessions
            .Where(x => x.UserId == userId && x.RevokedAt == null && x.FamilyId != exceptFamilyId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
    }

    // revoked rows are kept until they expire, so a stolen replaced token is still recognised
    public Task<int> DeleteExpiredAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return db.UserSessions.Where(x => x.ExpiresAt < now).ExecuteDeleteAsync(ct);
    }

    private (UserSession Session, string Token) NewSession(int userId, ClientApp app, Guid familyId)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        var session = new UserSession
        {
            UserId = userId,
            App = app,
            FamilyId = familyId,
            TokenHash = Hash(token),
            CreatedAt = now,
            ExpiresAt = now.AddDays(options.Value.For(app).RefreshTokenDays)
        };

        return (session, token);
    }

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
