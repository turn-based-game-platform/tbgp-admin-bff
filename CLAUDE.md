# tbgp-admin-bff — AI Agent Instructions

## Project Type
.NET 10 Backend-for-Frontend (BFF) — a thin YARP reverse proxy plus one operational overview. Single project, no Domain/Application/Infrastructure layers.

## Domain Responsibility
The only entry point for the admin SPA. Holds OAuth tokens server-side (Redis), exposes an HttpOnly session cookie to the browser, requires an admin session on every route and proxies REST/WebSocket to the services' admin endpoints. It stitches no domain data together: the one aggregate it serves is operational, the systems overview (every component's version and readiness).

## Technology Stack
- **Runtime:** .NET 10, C# 14
- **The BFF's mechanics:** `Platform.Shared.Bff` — the sign-in (OpenIddict client 7.7.2, Authorization Code + PKCE,
  the admin scope, made anew each time) against the Identity Service, the session in Redis (server-side token storage,
  an idle time only the person renews, a cap from the sign-in, the platform JSON policy), an admin session required
  everywhere, the silent refresh, the CSRF header, the sign-out, the key ring, the release version; it brings YARP 2.3
- **Proxy:** YARP — this BFF's routes and clusters in code (`Proxy/ProxyConfig.cs`)
- **Rate limiting:** `AddPlatformRateLimiting` (Platform.Shared.Web) — fixed windows on `/api`, writes and reads each with a limit of their own, the `RateLimiting` section
- **Logging:** Serilog (console + Seq)
- **Access:** the package's session policy with `Platform.Shared.Security`'s admin requirement (`PlatformAdminRequirement`) on the session's scopes
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (Redis — the platform's `TestImages`), `Platform.Shared.Testing` (`FakeIdentityServer`, the OIDC authority — the prompt each sign-in asked for, when the account signed in; `RouteAccess`, `ApiDocumentChecks`, `ShouldBeNone`, `ShouldBeProblemAsync` — an error answer's status, code and trace id), `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogger`, for the lines a query must stay out of), `Microsoft.Extensions.TimeProvider.Testing` (`FakeTimeProvider`, a clock a test moves — `AdminBff.CreateOnClock`), MassTransit's test harness (the bus in memory on every test host, `AdminBff.Create` — no broker runs in the tests)

## Forbidden Patterns
- **Tokens on the frontend** — the browser only ever holds a random secret in a cookie; access/refresh tokens live in Redis only
- **Password grant** — Authorization Code + PKCE only
- **Controllers** — Minimal APIs only
- **Business logic and composites of domain data** — the BFF proxies; it owns no domain, and the SPA composes its screens from the ordinary routes
- **try/catch in endpoints** — centralized `IExceptionHandler` via `Platform.Shared.Web`
- **Hardcoded downstream URLs** — service addresses come from configuration

## Architectural Rules
- **Single project:** `TurnBasedGame.AdminBffService.Api` (`.Api` suffix — any HTTP API project carries it)
- **The mechanics are the platform's package:** `AddPlatformBff(configuration, AdminBffApplication.Definition)`,
  `UsePlatformBff()`, `MapPlatformBffSignIn()`, `MapPlatformBffProxy()` — the session scheme and its admin policy
  (`RequiresAdmin`), the sign-in, the token's refresh and its propagation, CSRF, the key ring, `Platform:Version`; the
  package's own tests prove them, this BFF's tests hold what it adds (its routes and their access, the systems overview,
  its limits, its names). Nothing of the mechanics is copied here. `AdminBffApplication.Definition` names it —
  `admin-bff` in Redis, the cookie `tbgp.admin.session`: what a deployment already holds, so it stays — and says what
  sets the admin app apart: the admin scope required (`RequiresAdmin`), a sign-in made anew each time (`SignsInAnewEachTime`)
- **A sign-in made anew each time:** `/login` asks the Identity Service for `prompt=login` — the admin's own step, never a
  sign-in the Identity Service still holds in the browser — and a sign-in whose identity token's `auth_time` is older
  than the sign-in's start is refused (`/?signInError=Bff.SignInFailed`, no session); `SignInTests`
- **The session's lifetime:** an hour without the admin's own request ends it (`Bff:SessionSlidingExpiration`), and it
  lives eight hours at most from its sign-in, however it is used (`Bff:SessionAbsoluteExpiration`); only the person's
  requests renew the idle time — the admin app marks the requests it makes by itself (`X-Background: 1`: a refresh on a
  timer, the hub's negotiation), and neither they, nor the hub's connection, nor a token's refresh renew it. With the cap,
  the notification hub's connection ends once its session is gone, checked every `Bff:SessionCheckInterval` (a minute).
  The package proves the mechanism; `SettingsTests` reads the lifetimes this BFF runs with, `SessionLifetimeTests` its cap
- **Session cookie:** `HttpOnly`, `SameSite=Strict`, `Secure` when the BFF's public address is https; its value is a random secret (`SessionSecret`, 32 bytes) the server does not keep. The session's key in Redis is the secret's SHA-256, and the session's own id (a UUIDv7) is what the logs carry
- **HTTPS by the public address:** the scheme of `Bff:RedirectUri` decides, never the environment's name — https: the session and correlation cookies are `Secure` and OpenIddict takes the sign-in only over https; a local address over plain http (the local stack) lifts both. `Bff:Authority` and `Bff:RedirectUri` are https, or plain http only when local; anything else stops the start. Behind an edge proxy that takes TLS off, `ForwardedHeaders` must trust it, or every sign-in fails (a 500: a deployment error)
- **Key ring:** the Data Protection keys (they protect the sign-in's state between `/login` and `/signin-oidc`) live in Redis under `admin-bff:data-protection:keys`, application name `admin-bff` (the package's `KeyRing`), unencrypted by choice — that Redis holds the sessions' tokens anyway. The OpenIddict client's encryption and signing keys are ephemeral (in memory, new at each start): with Data Protection they protect nothing
- **Access:** the BFF session is the default authentication scheme and a fallback policy requires an admin session everywhere — no session → 401, a session without `platform.admin` → 403; an exception declares `.AllowAnonymous()` — only the sign-in flow (`/login`, `/signin-oidc`, `/logout`, `/signout-callback-oidc`), the probes and the API document where the deployment publishes it do, which `BffAccessTests` holds (`RouteAccess`). Every `/api` request carries `X-CSRF: 1`
- **The API document:** registered by the process (`AddOpenApi(o => o.UsePlatformDocument(…))`); beside this BFF's own routes (`GetSystemsOverview` under `Systems`) the platform's package puts in every admin route the proxy carries, read from the services' documents under the path the app calls, asking for the session's cookie and `X-CSRF` — so its page (Scalar, `/scalar/v1`) calls them with an admin's session; the components' stand-in serves a document, as every service the proxy carries must. `MapPlatformOpenApi()` publishes `/openapi/v1.json` and the page, anonymous, where `Diagnostics:ApiDocument` says so — the deployment's setting, never the environment's name (the test host turns it on); every answer of this BFF's own routes is named — a typed success (`SystemsOverviewDto`), each error the platform's problem — and `ApiDocumentTests` holds it (`ApiDocumentChecks`). A route that refuses something of its own declares it (`ProducesProblem`)
- **The admin decision:** the session's principal carries the `scope` claims of its access token as they are (the token is read, not validated: it came over the back channel and never left the store), and the platform's `PlatformAdminRequirement` decides on them. The services check the same scope themselves; the owner's actions (`grant-admin`, `revoke-admin`) are decided by the Identity Service
- **Request bodies:** at most 64 KB on any route (the platform's default, `RequestLimits`); the one route that takes more declares it as its route's `MaxRequestBodySize` — the email templates (`/api/admin/email-templates/**`, `ProxyConfig.EmailTemplateBodyBytes`: the Identity Service's own limit of those routes, which the platform host's consistency checks hold it equal to). `RequestBodyLimitTests` lists it; a new one goes there
- **Silent refresh:** the package checks the access token's expiry before each downstream call and refreshes it within `Bff:RefreshWindow` of expiry, one refresh per session at a time; the expiry is the token response's `expires_in`, else the token's own `exp`, else the sign-in or refresh fails as the identity provider's fault (502). It runs as a step of the proxy pipeline, the transform only attaches the token — and drops the browser's `Cookie`, so the session's secret never reaches a service: YARP turns an exception from a transform into a bare 502. The refreshed token's scopes decide from the next request on
- **Time:** "now" comes from the registered `TimeProvider` — whether a session's token is near its expiry, whether a session is past its cap
- **Logout:** delete Redis session + revoke refresh token at Identity (`/connect/revoke`) + clear cookie + end the Identity Service's own sign-in (RP-Initiated Logout: a redirect to its end-session endpoint, back to `/signout-callback-oidc`, `Bff:PostLogoutRedirectUri`; `/?signOutError=Bff.SignOutIncomplete` when it cannot be reached), so signing in again in the same browser asks for the password
- **An account's access taken away:** `AccountAccessEndedConsumer` ends every session of the account on the Identity Service's events (ban, closed account, admin rights taken, what it signs in with changed) — the bus for a process with no database (`AddPlatformMassTransitConsumers`), no inbox: ending sessions twice changes nothing; `AccountSessionsEndTests`
- **Tests:** one Redis, one identity stand-in, one set of components and one BFF host for the run (`TestEnvironment`, a `[SetUpFixture]`) and one fixture at a time (`LevelOfParallelism(1)`); a fixture keeps its sessions under keys of its own, so none cleans after another; a host that needs other settings (a lower limit, a component down) or a clock it moves (`AdminBff.CreateOnClock`) is a factory of its own
- **The shared checks:** `Platform.Shared.Build` is a global package reference — analyzers as errors, the C# style (a file-scoped namespace and braces as errors, `var` and a primary constructor suggested; the restore's settings in `Directory.Packages.props` and `.editorconfig` the platform's text — a restore and an editor read no package, the build checks both), the banned APIs (no `DateTime.UtcNow`, no `Guid.NewGuid` in code), the reference checks, the audit of vulnerable packages
- **Errors:** `UsePlatformWeb()` runs first in the pipeline, right after `UsePlatformRequestLogging()`, so a failure anywhere below it and every bodyless error status (401, 403, 404, 429, 502) answer with `errorCode` + `traceId`; an exception's stack goes into its answer only where the deployment says so (`Diagnostics:StackTraces`)
- **Temporary failures:** a session store that cannot be reached is a 503 + `Retry-After`, an Identity Service that cannot be reached during a refresh a 502 with the session kept
- **Systems overview:** the components are called in parallel, each call bounded by a timeout; a component that does not answer is reported as such (`Unreachable`) and never fails the overview. This BFF states itself in-process, through the same platform methods as its own `/ready` and `/version` — the commit it was built from among them: the .NET SDK stamps it from the repository (its built-in Source Link), the image's build is given it (`SOURCE_REVISION`). It answers typed (`SystemsOverviewDto`) and refuses nothing of its own
- **Routes:** every admin endpoint of a service is reachable, and `AdminRoute_ShouldReachItsService` lists them; a new one goes into that test
- **Settings checked at start:** `Bff` — the components' addresses (`AdminBffOptions`, `AdminBffOptionsValidator`; the proxy and the systems overview read the checked options) and the sign-in's and session's keys (the package's `BffOptions`), `Platform:Version`, `RateLimiting`, `ForwardedHeaders`, `ConnectionStrings:redis`, `RabbitMQ:Host`, `Messaging:Retry` — a missing or invalid value stops the start with the key's name
- **Settings:** `appsettings.json` holds only the BFF's behaviour (log levels, the rate limits, `Bff:ClientId`, the session's lifetimes — `Bff:SessionSlidingExpiration`, `Bff:SessionAbsoluteExpiration`, `Bff:SessionCheckInterval` — and `Bff:RefreshWindow`, the bus's retry ladder `Messaging:Retry`, the console log), and `SettingsTests` keeps it so. The platform's version (`Platform:Version`) is the release's: the platform's compose file gives it, the local stack gives `local`. The deployment's environment — `ConnectionStrings:redis`, `RabbitMQ:Host`, the `Bff` addresses, `Bff:Authority`, `Bff:RedirectUri`, `Bff:PostLogoutRedirectUri`, `Bff:ClientSecret`, the Seq sink, what the BFF shows a developer (`Diagnostics:ApiDocument`, `Diagnostics:StackTraces`), `Telemetry:Endpoint` (where its spans and metrics go — none without it) — comes from the environment file (`UsePlatformEnvironmentFile`, the first call after the builder: `/run/secrets/environment.json`, read when it exists — a deployment without it stops at the first key it misses, `EnvironmentFileTests`); the local stack gives the same keys as environment variables. The tests set them on their host (`AdminBff.Create`)
- **Logs:** levels only from `Logging:LogLevel`; the package's explicit lines are source-generated: a sign-in, a refused sign-in (a Warning), a sign-out, a session ended by a rejected refresh token, a revocation at logout that failed (a Warning), an account's sessions ended, a signed-in caller refused for want of the admin scope (a Warning naming the path). A line names the session by its own id and never carries the cookie's secret or a token
- **A query stays out of the logs:** a request is logged by its path; a query is the admin's (a registry's search text and filters, the hub's connection token). YARP writes "Proxying to" the address with its query at Information, so the `Yarp` category starts at Warning, and `AProxiedRequest_ShouldWriteNoLineCarryingItsQuery` checks every line — its message, properties, exception and scopes. OpenIddict's client writes each request of a sign-in or a refresh at Information, its parameters with it (the PKCE verifier among them), so the `OpenIddict` category starts at Warning too (`SettingsTests.OpenIddictsLines_ShouldStartAtWarning`)
- **Seq sink:** `Serilog.Sinks.Seq` beside the console sink of `appsettings.json`, named by the environment (`Serilog:WriteTo:Seq`: `Name`, `Args:serverUrl`): the logs go to Seq when the environment names the sink, whose address must then be an absolute http(s) one, in any environment — the tests ship their logs nowhere

## Naming Conventions
- Solution: `AdminBffService.sln`
- Project: `TurnBasedGame.AdminBffService.Api`
- Redis key prefix: `admin-bff:` (sessions `admin-bff:sessions:…`, the account index `admin-bff:account:{id}:sessions`, the key ring `admin-bff:data-protection:keys`)
- Session cookie: `tbgp.admin.session`

## Endpoints
| Method | Route | Purpose |
|---|---|---|
| `GET` | `/login` | Start Authorization Code + PKCE flow, asking for a sign-in made anew (`prompt=login`) |
| `GET` | `/signin-oidc` | OAuth callback (store tokens, set cookie); a refused sign-in, or one made before `/login` started → `/?signInError=…` |
| `POST` | `/logout` | Delete session + revoke + end the sign-in at Identity (redirect to its end session endpoint) |
| `GET` | `/signout-callback-oidc` | The Identity Service's return once it ended its sign-in → the app |
| `GET` | `/api/admin/systems` | The systems overview: the platform version + every component's `/version` and `/ready` (4 services + user-bff over HTTP, this BFF in-process), `degraded` flag |
| `GET` | `/version`, `/health`, `/ready` | This BFF's own build version + probes (the image's `HEALTHCHECK` runs the BFF with `--healthcheck`, which asks its `/ready` — `ReadinessProbe`, the first statement of `Program.cs`) |
| `GET` | `/openapi/v1.json`, `/scalar/v1` | The API document and the page that reads it — only where `Diagnostics:ApiDocument` is on |
| `*` | `/api/admin/accounts/**`, `/api/admin/email-templates/**` | YARP proxy → Identity `/admin/**` (the accounts' registry and every admin and owner action on an account, deactivation included; the email templates — the owner's) |
| `*` | `/api/admin/conversations/**` | YARP proxy → Chat `/admin/**` |
| `*` | `/api/admin/sessions/**` | YARP proxy → Game `/admin/**` |
| `*` | `/hubs/notifications/**` | YARP proxy → Notification hub (`admin:monitoring`) |

## Commits & versioning
- `type(scope): description`, single line, no body, no co-author. Scope = the area in this repo: `auth`, `proxy`, `systems`, `config`, `logging`, `fixtures`, `docker`, `workflows`, `deps`, `release`; a document — `readme`, `claude`, `changelog`, and `comments`.
- **The pull request's checks** (`.github/workflows/pr-pipeline.yml`, on a pull request to `develop` or `main` — the platform's own, one for every process: `process-pr.yml` of the organization's `.github`, called by its commit; the job `checks / build-test-format`, required by the branch's ruleset): restore (the platform's packages read with the run's own token), gitleaks over the pull request's commits (the platform's text rules from the shared checks' package, extending `.gitleaks.toml`; the image pinned by digest), build, the format gate (whitespace, style, analyzers), the tests, and on a pull request to `main` the version its merge would release, as the release checks it (the call names the release's project). The SDK is the one `global.json` names, in CI and in the image too. Every action a workflow calls is pinned by its commit, its version in a comment, which Dependabot moves on (`.github/dependabot.yml`).
- Own SemVer in `<VersionPrefix>` (`Directory.Build.props`) + `CHANGELOG.md`. Every merge to `main` releases the service: `.github/workflows/main-pipeline.yml` — the organization's `process-main.yml`, called by its commit — runs the gate again with a token that only reads, builds the image from the `Dockerfile` (two stages; the run's token for the package feeds is a BuildKit secret), pushes it to GHCR (tags: the version and `sha-<commit>`) with the attestation of its build (`actions/attest`, kept by GitHub — `gh attestation verify oci://<image>@<digest> --owner turn-based-game-platform`) and tags the merge commit `vX.Y.Z` (annotated, naming the image digest), then publishes the version's release page on GitHub (its `CHANGELOG.md` section, the image by digest, the changes since the version before). A version tagged on another commit, one not above the last, one without its changelog section or one whose section before is not the last release (GitHub keeps one pending run of a release and drops the one before it for the next, so a release that never ran is run first) stops it before anything is published — so every merge to `main` carries a new version, a dependency-only change included; a run again on the commit of its own tag finishes a release cut short (only a missing page is made). Merges to `develop` are not tagged; changes gather under `## [Unreleased]`.
- `Platform:Version` is the **platform** release version, not this BFF's: the platform's compose file gives it, cut by the owner with a platform release — no release of this BFF follows from it.

## Build & Test Commands
```bash
dotnet build AdminBffService.sln
dotnet test AdminBffService.sln
dotnet format AdminBffService.sln
```
