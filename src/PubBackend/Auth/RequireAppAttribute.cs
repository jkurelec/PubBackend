using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace PubBackend.Auth;

// [RequireApp(ClientApp.Organizer)] on a controller or action: only tokens issued to that app get in.
// Admin also needs the admin role, which only admin app tokens of admins carry.
public sealed class RequireAppAttribute(ClientApp app) : AuthorizeAttribute(PolicyName(app))
{
    public static string PolicyName(ClientApp app) => $"app:{app}";
}

public sealed class ClientAppRequirement(ClientApp app) : IAuthorizationRequirement
{
    public ClientApp App { get; } = app;
}

public sealed class ClientAppHandler(IOptions<AuthOptions> options) : AuthorizationHandler<ClientAppRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ClientAppRequirement requirement)
    {
        var audience = options.Value.For(requirement.App).Audience;

        var rightApp = context.User.HasClaim("aud", audience);
        var isAdminIfNeeded = requirement.App != ClientApp.Admin
            || context.User.HasClaim(AuthClaims.Role, AuthClaims.AdminRole);

        if (rightApp && isAdminIfNeeded)
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}

public static class AuthorizationSetup
{
    public static IServiceCollection AddPubAuthorization(this IServiceCollection services)
    {
        var builder = services.AddAuthorizationBuilder()
            // every endpoint needs a login unless it says [AllowAnonymous]
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        foreach (var app in Enum.GetValues<ClientApp>())
            builder.AddPolicy(RequireAppAttribute.PolicyName(app), p => p
                .RequireAuthenticatedUser()
                .AddRequirements(new ClientAppRequirement(app)));

        services.AddSingleton<IAuthorizationHandler, ClientAppHandler>();
        return services;
    }
}
