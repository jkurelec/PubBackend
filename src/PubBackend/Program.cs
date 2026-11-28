using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Geocoding;
using PubBackend.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

// every save fills in the audit columns and turns deletes of soft deletable rows into marks
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddDbContext<PubDbContext>((services, options) => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Default"))
    .UseSnakeCaseNamingConvention()
    .AddInterceptors(services.GetRequiredService<AuditInterceptor>()));

// auth
builder.Services.AddOptions<AuthOptions>()
    .Bind(builder.Configuration.GetSection(AuthOptions.Section))
    .Validate(o => Enum.GetValues<ClientApp>().All(o.Apps.ContainsKey), "Auth:Apps needs every app.")
    .ValidateOnStart();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<AuthOptions>>((jwt, auth) =>
    {
        // keep the claim names as they are in the token ("sub", "sid", "role")
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = auth.Value.Issuer,
            ValidAudiences = auth.Value.Apps.Values.Select(x => x.Audience),
            IssuerSigningKey = new SymmetricSecurityKey(auth.Value.SigningKeyBytes()),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            NameClaimType = "name",
            RoleClaimType = AuthClaims.Role,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddPubAuthorization();

builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();
builder.Services.AddSingleton<AccessTokenService>();
builder.Services.AddScoped<SessionService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddHostedService<SessionCleanupService>();

// map search (OpenStreetMap Nominatim)
builder.Services.AddOptions<GeocodingOptions>()
    .Bind(builder.Configuration.GetSection(GeocodingOptions.Section))
    .Validate(o => !string.IsNullOrWhiteSpace(o.ContactEmail),
        "Geocoding:ContactEmail is required by Nominatim's usage policy; set it in user-secrets or an environment variable.")
    .ValidateOnStart();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<NominatimThrottle>();
builder.Services.AddHttpClient<IGeocoder, NominatimGeocoder>(NominatimGeocoder.ConfigureClient);

// features
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<LocationService>();
builder.Services.AddScoped<OrganizationAccess>();
builder.Services.AddScoped<OrganizationService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<QuizService>();
builder.Services.AddScoped<TeamService>();

// web
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// the frontends send the refresh cookie, so their origins are listed one by one
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").GetChildren()
    .Select(x => x.Value!)
    .ToArray();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
    app.MapOpenApi().AllowAnonymous();

app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

// for integration tests
public partial class Program;
