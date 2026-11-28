using PubBackend.Common;

namespace PubBackend.Auth;

// The frontend a token was issued to. It sets the token audience and lifetimes,
// and endpoint groups only accept tokens of their own app.
public enum ClientApp : short
{
    Attendee = 1,
    Organizer = 2,
    Admin = 3
}

public static class ClientAppHeader
{
    public const string Name = "X-Client-App";

    public static ClientApp Read(HttpRequest request) =>
        request.Headers[Name].ToString().Trim().ToLowerInvariant() switch
        {
            "attendee" => ClientApp.Attendee,
            "organizer" => ClientApp.Organizer,
            "admin" => ClientApp.Admin,
            _ => throw new BadRequestException(
                $"The {Name} header must be attendee, organizer or admin.", "invalid_client_app")
        };
}
