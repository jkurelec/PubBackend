using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PubBackend.Common;

namespace PubBackend.Tests.Common;

public class AppExceptionHandlerTests
{
    private static async Task<(bool Handled, HttpContext Context)> Handle(Exception exception)
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();

        var handled = await new AppExceptionHandler(services.GetRequiredService<IProblemDetailsService>())
            .TryHandleAsync(context, exception, default);
        return (handled, context);
    }

    private static async Task<ProblemDetails> Body(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return (await JsonSerializer.DeserializeAsync<ProblemDetails>(context.Response.Body, JsonSerializerOptions.Web))!;
    }

    // plain strings as theory data, so Visual Studio lists every case on its own
    private static readonly Dictionary<string, AppException> AppExceptions = new()
    {
        ["bad_request"] = new BadRequestException("bad"),
        ["unauthorized"] = new UnauthorizedException(),
        ["forbidden"] = new ForbiddenException(),
        ["not_found"] = new NotFoundException("gone"),
        ["username_taken"] = new ConflictException("taken", "username_taken"),
        ["geocoding_unavailable"] = new ServiceUnavailableException("down", "geocoding_unavailable")
    };

    [Theory]
    [InlineData("bad_request", 400)]
    [InlineData("unauthorized", 401)]
    [InlineData("forbidden", 403)]
    [InlineData("not_found", 404)]
    [InlineData("username_taken", 409)]
    [InlineData("geocoding_unavailable", 503)]
    public async Task App_exceptions_become_problem_details_with_a_code(string code, int status)
    {
        var exception = AppExceptions[code];
        var (handled, context) = await Handle(exception);

        Assert.True(handled);
        Assert.Equal(status, context.Response.StatusCode);
        var body = await Body(context);
        Assert.Equal(exception.Message, body.Title);
        Assert.Equal(code, ((JsonElement)body.Extensions["code"]!).GetString());
    }

    [Fact]
    public async Task Extensions_are_added_to_the_problem_details()
    {
        var (_, context) = await Handle(new ConflictException("near", "nearby_locations",
            new Dictionary<string, object?> { ["nearby"] = new[] { 1, 2 } }));

        var body = await Body(context);
        Assert.Equal("nearby_locations", ((JsonElement)body.Extensions["code"]!).GetString());
        Assert.Equal([1, 2], ((JsonElement)body.Extensions["nearby"]!).EnumerateArray().Select(x => x.GetInt32()));
    }

    [Fact]
    public async Task A_unique_violation_from_a_race_is_a_conflict()
    {
        var exception = new DbUpdateException("save failed",
            new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation));

        var (handled, context) = await Handle(exception);

        Assert.True(handled);
        Assert.Equal(409, context.Response.StatusCode);
        Assert.Equal("conflict", ((JsonElement)(await Body(context)).Extensions["code"]!).GetString());
    }

    private static readonly Dictionary<string, Exception> Unhandled = new()
    {
        ["bug"] = new InvalidOperationException("bug"),
        ["db without inner"] = new DbUpdateException("save failed"),
        ["db with other inner"] = new DbUpdateException("save failed", new InvalidOperationException()),
        ["db foreign key"] = new DbUpdateException("save failed",
            new PostgresException("fk", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation))
    };

    // everything else is left to the default handler, which answers 500 without details
    [Theory]
    [InlineData("bug")]
    [InlineData("db without inner")]
    [InlineData("db with other inner")]
    [InlineData("db foreign key")]
    public async Task Other_exceptions_are_not_handled(string kind) =>
        Assert.False((await Handle(Unhandled[kind])).Handled);
}
