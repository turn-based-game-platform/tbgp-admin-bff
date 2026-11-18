# tbgp-admin-bff — AI Agent Instructions

## Project Type
.NET 10 Backend-for-Frontend (BFF) — a thin YARP reverse proxy plus one operational overview. Single project, no Domain/Application/Infrastructure layers.

## Domain Responsibility
The only entry point for the admin SPA. Holds OAuth tokens server-side (Redis), exposes an HttpOnly session cookie to the browser, requires an admin session on every route and proxies REST/WebSocket to the services' admin endpoints. It stitches no domain data together: the one aggregate it serves is operational, the systems overview (every component's version and readiness).

## Technology Stack
- **Runtime:** .NET 10, C# 14
- **Proxy:** YARP 2.3 (routes/clusters in code, Bearer token propagation transform)
- **Auth:** OpenIddict client 7.7.2 (Authorization Code + PKCE) against the Identity Service
- **Sessions:** Redis via `IDistributedCache` (sliding expiration, server-side token storage), serialized with the platform JSON policy (`AddPlatformJson`)
- **Rate limiting:** `AddPlatformRateLimiting` (Platform.Shared.Web) — fixed windows on `/api`, writes and reads each with a limit of their own, the `RateLimiting` section
- **Logging:** Serilog (console + Seq)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (Redis — the platform's `TestImages`), `Platform.Shared.Testing` (`FakeIdentityServer`, the OIDC authority), `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogger`, for the milestone lines)

## Forbidden Patterns
- **Tokens on the frontend** — the browser only ever holds a random secret in a cookie; access/refresh tokens live in Redis only (blueprint §12.1)
- **Password grant** — Authorization Code + PKCE only
- **Controllers** — Minimal APIs only
- **Business logic and composites of domain data** — the BFF proxies; it owns no domain, and the SPA composes its screens from the ordinary routes
- **try/catch in endpoints** — centralized `IExceptionHandler` via `Platform.Shared.Web`
- **Hardcoded downstream URLs** — service addresses come from configuration

## Architectural Rules
- **Single project:** `TurnBasedGame.AdminBffService.Api` (`.Api` suffix — any HTTP API project carries it, blueprint §21)
- **Session cookie:** `HttpOnly`, `Secure`, `SameSite=Strict`; its value is a random secret (`SessionSecret`, 32 bytes) the server does not keep. The session's key in Redis is the secret's SHA-256, and the session's own id (a UUIDv7) is what the logs carry
- **Access:** the BFF session is the default authentication scheme and a fallback policy requires an admin session everywhere — no session → 401, a session without `platform.admin` → 403; an exception declares `.AllowAnonymous()`. Every `/api` request carries `X-CSRF: 1`
- **The admin decision:** the session's principal carries the `scope` claims of its access token as they are (the token is read, not validated: it came over the back channel and never left the store), and the platform's `PlatformAdminRequirement` decides on them. The services check the same scope themselves; the owner's actions (`grant-admin`, `revoke-admin`) are decided by the Identity Service
- **Silent refresh:** check access-token expiry before each downstream call; refresh via `TokenService` when within `Bff:RefreshWindow` of expiry. It runs as a step of the proxy pipeline (`SessionAccessTokenMiddleware`), the transform only attaches the token: YARP turns an exception from a transform into a bare 502. The refreshed token's scopes decide from the next request on
- **Logout:** delete Redis session + revoke refresh token at Identity (`/connect/revoke`) + clear cookie
- **Errors:** `UsePlatformWeb()` runs first in the pipeline, right after `UsePlatformRequestLogging()`, so a failure anywhere below it and every bodyless error status (401, 403, 404, 429, 502) answer with `errorCode` + `traceId`
- **Temporary failures:** a session store that cannot be reached is a 503 + `Retry-After`, an Identity Service that cannot be reached during a refresh a 502 with the session kept
- **Systems overview:** the components are called in parallel, each call bounded by a timeout; a component that does not answer is reported as such (`Unreachable`) and never fails the overview. This BFF states itself in-process, through the same platform methods as its own `/ready` and `/version`
- **Routes:** every admin endpoint of a service is reachable, and `AdminRoute_ShouldReachItsService` lists them; a new one goes into that test
- **Settings checked at start:** `Bff` (`AdminBffOptionsValidator`; the proxy and the OpenIddict client read the checked options), `Platform:Version`, `RateLimiting`, `ForwardedHeaders` — a missing or invalid value stops the start with the key's name
- **Logs:** levels only from `Logging:LogLevel`; explicit lines are source-generated (`Auth/BffLog.cs`): a sign-in, a sign-out, a session ended by a rejected refresh token. A line names the session by its own id and never carries the cookie's secret or a token
- **Seq sink:** `Serilog.Sinks.Seq` in addition to console; `serverUrl` configurable via env var

## Naming Conventions
- Solution: `AdminBffService.sln`
- Project: `TurnBasedGame.AdminBffService.Api`
- Redis key prefix: `admin-bff:`
- Session cookie: `tbgp.admin.session`

## Endpoints
| Method | Route | Purpose |
|---|---|---|
| `GET` | `/login` | Start Authorization Code + PKCE flow |
| `GET` | `/signin-oidc` | OAuth callback (store tokens, set cookie) |
| `POST` | `/logout` | Delete session + revoke + clear cookie |
| `GET` | `/api/admin/systems` | The systems overview: the platform version + every component's `/version` and `/ready` (4 services + user-bff over HTTP, this BFF in-process), `degraded` flag |
| `GET` | `/version`, `/health`, `/ready` | This BFF's own build version + probes |
| `*` | `/api/admin/players/**`, `/api/admin/email-templates/**` | YARP proxy → Identity `/admin/**` |
| `POST` | `/api/admin/players/{id}/deactivate` | YARP proxy → Identity `/players/{id}/deactivate` (one endpoint with the player's own) |
| `*` | `/api/admin/conversations/**` | YARP proxy → Chat `/admin/**` |
| `*` | `/api/admin/sessions/**` | YARP proxy → Game `/admin/**` |
| `*` | `/hubs/notifications/**` | YARP proxy → Notification hub (`admin:monitoring`) |

## Commits & versioning
- `type(scope): description`, single line, no body, no co-author. Scope = the area in this repo: `auth`, `proxy`, `systems`, `config`, `logging`, `fixtures`, `docker`, `workflows`, `deps`, `release`.
- Own SemVer in `<VersionPrefix>` (`Directory.Build.props`) + `CHANGELOG.md`. Every merge to `main` releases the service: `.github/workflows/main-pipeline.yml` runs the gate again, builds the image from the `Dockerfile` (two stages; the package-feed token is a BuildKit secret), pushes it to GHCR (tags: the version and `sha-<commit>`) and tags the merge commit `vX.Y.Z` (annotated, naming the image digest); a version already tagged stops it — so every merge to `main` carries a new version, a dependency-only change included. Merges to `develop` are not tagged; changes gather under `## [Unreleased]`.
- `Platform:Version` (appsettings) is the **platform** release version — set manually by the owner when a platform release is declared; it is not this BFF's version.

## Build & Test Commands
```bash
dotnet build AdminBffService.sln
dotnet test AdminBffService.sln
dotnet format AdminBffService.sln
```
