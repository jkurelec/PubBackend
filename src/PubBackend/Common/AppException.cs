namespace PubBackend.Common;

// Expected failures. The handler turns them into a ProblemDetails response with the status
// and a stable "code" the frontends can switch on, while the message is for people.
public abstract class AppException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}

public sealed class BadRequestException(string message, string code = "bad_request")
    : AppException(StatusCodes.Status400BadRequest, code, message);

public sealed class UnauthorizedException(string message = "Login required.", string code = "unauthorized")
    : AppException(StatusCodes.Status401Unauthorized, code, message);

public sealed class ForbiddenException(string message = "Not allowed.", string code = "forbidden")
    : AppException(StatusCodes.Status403Forbidden, code, message);

public sealed class NotFoundException(string message, string code = "not_found")
    : AppException(StatusCodes.Status404NotFound, code, message);

public sealed class ConflictException(string message, string code = "conflict")
    : AppException(StatusCodes.Status409Conflict, code, message);
