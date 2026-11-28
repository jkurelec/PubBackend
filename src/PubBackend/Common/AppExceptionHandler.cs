using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PubBackend.Common;

public sealed class AppExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var app = exception switch
        {
            AppException known => known,
            // a unique index caught what a check before the save missed, e.g. two registrations at once
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } }
                => new ConflictException("That already exists."),
            _ => null
        };

        if (app is null)
            return false;

        var details = new ProblemDetails { Status = app.StatusCode, Title = app.Message };
        details.Extensions["code"] = app.Code;
        foreach (var (key, value) in app.Extensions)
            details.Extensions[key] = value;

        context.Response.StatusCode = app.StatusCode;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = details
        });
    }
}
