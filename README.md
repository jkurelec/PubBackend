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

### Nothing is deleted

Rows are marked, never removed:

- Every main table has `created_at`/`created_by_id`, `updated_at`/`updated_by_id` and `deleted_at`/`deleted_by_id`.
  `AuditInterceptor` fills them in on every save from the logged in user, so services never set them by hand.
- Removing an entity (`db.X.Remove(...)`) marks it on save. A query filter hides marked rows from every query;
  `IgnoreQueryFilters()` shows them again.
- Unique indexes only count rows that are not deleted, so a deleted organization's or quiz's name can be used again.
- Foreign keys don't cascade (`ClientNoAction`), so an accidental real delete fails in the database.
- Memberships, quiz hosts and the categories and locations of quizzes are history too: leaving or being taken off
  marks the row, and joining again makes a new one.
- Exceptions: login sessions and external login links are deleted for real (security data with no history value),
  and a deleted account is anonymized (personal data must really go), keeping its row so results stay intact.

`ExecuteUpdate`/`ExecuteDelete` skip the interceptor, so they are only used for tables without audit columns.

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
- The owner and admins may do everything with every quiz of their organization. A host is assigned to quizzes, each with
  its own permissions (manage editions, questions, applications), all off unless switched on. A host hosts at least one
  quiz: one left without any leaves the organization. A user can be a host in several organizations.
- Teams live in the attendee app. Only the owner manages a team; a user owns at most one team and can be a member
  of any number. Names need not be unique. Members join by invitation, by application (when both sides asked, the user
  just joins) or through the owner's join link (`/teams/join/{code}`, switched off or replaced by the owner).
  `CanApply` marks the members who may sign the team up for quiz editions; the owner always may.
- Errors are ProblemDetails with a stable `code` for the frontends, e.g. `invalid_credentials`, `username_taken`, `refresh_token_reused`.
