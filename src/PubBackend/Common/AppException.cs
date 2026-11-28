namespace PubBackend.Common;

// Expected failures. The handler turns them into a ProblemDetails response with the status
// and a stable "code" the frontends can switch on, while the message is for people.
// Extensions add data the frontend needs to react, e.g. the places a new location may duplicate.
public abstract class AppException(int statusCode, string code, string message,
    IReadOnlyDictionary<string, object?>? extensions = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public IReadOnlyDictionary<string, object?> Extensions { get; } = extensions ?? new Dictionary<string, object?>();
}

public sealed class BadRequestException(string message, string code = "bad_request")
    : AppException(StatusCodes.Status400BadRequest, code, message);

public sealed class UnauthorizedException(string message = "Login required.", string code = "unauthorized")
    : AppException(StatusCodes.Status401Unauthorized, code, message);

public sealed class ForbiddenException(string message = "Not allowed.", string code = "forbidden")
    : AppException(StatusCodes.Status403Forbidden, code, message);

public sealed class NotFoundException(string message, string code = "not_found")
    : AppException(StatusCodes.Status404NotFound, code, message);

public sealed class ConflictException(string message, string code = "conflict",
    IReadOnlyDictionary<string, object?>? extensions = null)
    : AppException(StatusCodes.Status409Conflict, code, message, extensions);

// an outside service the request depends on did not answer
public sealed class ServiceUnavailableException(string message, string code)
    : AppException(StatusCodes.Status503ServiceUnavailable, code, message);
