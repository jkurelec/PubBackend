# PubBackend

ASP.NET Core API (.NET 10) on PostgreSQL.

```
src/PubBackend/          the API
tests/PubBackend.Tests/  unit and integration tests
```

## Configuration

`appsettings.json` is committed and holds only non-secret settings.
Secrets never go into the repo:

- **Development:** user-secrets, stored in your user profile outside the repo (run in `src/PubBackend`)
  ```
  dotnet user-secrets set "ConnectionStrings:Default" 'Host=localhost;Port=5432;Username=...;Password=...;Database=pub'
  dotnet user-secrets set "Auth:SigningKey" "<base64 of at least 32 random bytes>"
  dotnet user-secrets list
  ```
- **Production / Docker:** environment variables, using `__` as the section separator, e.g. `ConnectionStrings__Default=...`, `Auth__SigningKey=...`

`Auth:GoogleClientIds` lists the OAuth client ids of the frontends (not secret, but empty until Google login is set up).

`Geocoding:ContactEmail` is required: the map search uses OpenStreetMap's Nominatim, whose usage policy wants a contact
in the User-Agent. It is personal, so it goes in user-secrets: `dotnet user-secrets set "Geocoding:ContactEmail" "you@example.com"`.
The app does not start without it. Nominatim is called at most once per second and answers are cached for 24 hours.

## Database

Migrations are EF Core code-first (`src/PubBackend/Data/Migrations`). The `dotnet-ef` tool is pinned in `dotnet-tools.json`:

```
dotnet tool restore
dotnet ef migrations add <Name> --project src/PubBackend -o Data/Migrations
dotnet ef database update --project src/PubBackend
```

Admins are not created through the API: set `is_admin` on the user in the database.

## Tests

The tests run against a real PostgreSQL database `pub_test` on the server of your user-secrets connection string
(or the one in the `PUB_TEST_CONNECTION` environment variable). It is dropped and recreated on every run,
your `pub` database is never touched.

```
dotnet test -p:CollectCoverage=true
```

The run fails when line or branch coverage is below 100%. Generated code (migrations, source generator output) is excluded.

On GitHub, `.github/workflows/ci.yml` runs the same `dotnet test` with a throwaway Postgres on every pull request
to `main` and every push to `main`. Its `test` check must pass before a pull request can be merged.

In Visual Studio: **Test > Configure Run Settings > Select Solution Wide runsettings File** and pick `PubBackend.runsettings`,
then **Test > Analyze Code Coverage for All Tests**. It measures the same code as the command line (only the API,
no generated code) and shows 100% line and branch coverage. Only the command line run fails below 100%.

## Auth in short

- Every request names its app in the `X-Client-App` header: `attendee`, `organizer` or `admin`.
- Login returns a short-lived access token (JWT) and sets an HttpOnly refresh cookie of that app (`pub_rt_<app>`, path `/auth`).
- `POST /auth/refresh` swaps the cookie for a new one and returns a new access token. A refresh token only works for its own app;
  a replaced token used again ends that whole login.
- JWT claims: `sub` (user id), `name` (username), `sid` (login session), `aud` (app), `role: admin` only in admin app tokens of admins,
  plus `iss`, `iat`, `nbf`, `exp`, `jti`.
- Endpoints need a login unless marked `[AllowAnonymous]`; `[RequireApp(ClientApp.X)]` limits them to one app's tokens.
- Organizer access is membership of an organization, checked in the database on every request (`OrganizationAccess`),
  never a role in the token. Members are the owner (exactly one; a user owns at most one organization), admins and hosts.
- Errors are ProblemDetails with a stable `code` for the frontends, e.g. `invalid_credentials`, `username_taken`, `refresh_token_reused`.
