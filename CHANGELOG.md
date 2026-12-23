# Changelog

All notable changes to the Admin BFF are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.9.2] - 2026-12-23

### Changed

- CI: the pull request's checks and the release on a merge to `main` are the platform's own, one for every process —
  the organization's `.github`, called by its commit.
- CI: on the shared pipelines **2.0.0** — a pull request to `main` checks the version its merge would release; a
  release runs its gate with a token that only reads, stops on a version tagged on another commit, one not above the
  last or one whose release before never ran, and on a run again of its own commit finishes one cut short (only a
  missing page is made).

### Security

- **The workflows call every action by its commit**, not by a tag its author could move to other code, its version in
  a comment; Dependabot proposes the next one by a pull request (`.github/dependabot.yml`).
- **No long-lived token in the pipelines:** the platform's packages are read with the run's own token, not a personal
  access token kept as a secret.
- **The image carries the attestation of its build** (`actions/attest`, a provenance the release signs with the run's
  own identity, kept by GitHub): that the image is this workflow's build of this commit —
  `gh attestation verify oci://<the image>@<its digest> --owner turn-based-game-platform`.

### Dependencies

- **Platform.Shared 1.41.0** (breaking), past 1.39.2: the C# style comes with the shared checks — a namespace
  file-scoped and every statement's body in braces are errors, `var` and a primary constructor are suggested — where
  `.editorconfig` held it so far; a vulnerable package, transitive ones too, fails the restore — its settings are in
  `Directory.Packages.props`, as a restore reads none of a package's — and the shared checks hold them and
  `.editorconfig` to the platform's text. The code is the same.
- The build image `sdk:10.0.405-resolute` at the digest it was rebuilt under: the same SDK, the base system's updates.

## [0.9.1] - 2026-12-19

### Security

- **On the .NET security servicing release 10.0.16** (from 10.0.15; CVE-2026-128145, a denial of service): the
  platform's libraries 1.39.2, the .NET packages 10.0.16, the SDK 10.0.405, the runtime image `aspnet:10.0.16`, by
  digest.

### Changed

- **The image holds its own platform's files alone:** restored and published for the platform it is built for
  (`-a $TARGETARCH`), so a package's native files for any other platform stay out.
- The pull request's checks run with a token that reads the repository and nothing else.

## [0.9.0] - 2026-12-08

### Changed

- **OpenIddict's lines start at Warning:** its client wrote a line at Information for every request of a sign-in or a
  refresh — the request it sent with its parameters, the PKCE verifier among them, and the answer it read; the BFF's own
  lines tell a sign-in.

### Dependencies

- **Platform.Shared 1.39.1** (1.39.0 breaking), past 1.37.1: the BFF's spans and metrics go to the receiver its
  environment names (`Telemetry:Endpoint`) — a request a trace of its steps: the call it proxies, its calls to the
  identity provider and to the components for the systems overview; a probe and a background poll none — and its
  metrics: the runtime's, the requests', the outgoing calls', the bus's. Its own reference to OpenTelemetry's hosting
  package goes: the libraries bring it. A client gone while the BFF answers it with an error is a closed request (499),
  no longer two Errors and a request line "responded 500". Past 1.38.0 and 1.38.1 as well: the platform's own error
  codes as constants and two fixes of the API document.
- **TurnBasedGame.Contracts 1.4.0**, past 1.3.0: every event described; the events are the same.
- **Platform.Shared 1.37.1** (1.37.0 breaking), past 1.36.0: the API document says everything the admin app calls —
  this BFF's own routes and every admin route the proxy carries, read from the services' documents under the paths the
  app calls, each asking for the session's cookie and `X-CSRF` — in the platform's one form, which its test holds; its
  page is Scalar at `/scalar/v1`, sending nothing outward, where it was Swagger UI at `/swagger`. The systems overview is
  `GetSystemsOverview`, its records described; a readiness check's status is the platform's type — the JSON is the same.
- **Platform.Shared 1.36.0**, past 1.35.0: a request to `/api` with no client address is refused rather than counted
  under one budget every such request shared (a host on Kestrel always has an address); the packages describe their
  whole public API. The HTTP client factory writes from Warning: a sign-in's and a refresh's calls to the identity
  provider and the systems overview's calls to the components no longer leave four lines each at Information, their
  addresses among them.

## [0.8.0] - 2026-12-02

### Security

- **An admin signs in anew each time:** `/login` asks the Identity Service for a sign-in made there and then
  (`prompt=login`) — the admin's own step, never a sign-in the Identity Service still holds in the browser — and a
  sign-in its identity token says was made before the sign-in started (`auth_time`) is refused:
  `/?signInError=Bff.SignInFailed`, no session.
- **A session lives eight hours at most, and an hour without the admin ends it:** eight hours from its sign-in, however
  it is used (`Bff:SessionAbsoluteExpiration`), its next request is a 401; the idle hour (`Bff:SessionSlidingExpiration`)
  is renewed only by the admin's own requests — not by those the admin app marks as its own (`X-Background: 1`), not by
  the hub's connection, not by a token's refresh. The notification hub's connection ends once its session is gone,
  checked every minute (`Bff:SessionCheckInterval`).
- **The services no longer see the browser's cookies:** a proxied request carried the browser's `Cookie` header — the
  session's secret among them — to the service behind, which knows the admin by the token alone.

### Added

- **What an account signs in with changed ends its sessions here:** on the Identity Service's
  `identity-service.account-credentials-changed` (a password changed or reset, an e-mail address changed) every session
  of the account ends at once, as on a ban, a closed account or the admin's rights taken — its next request is a 401.
- **A signed-in caller refused for want of the admin scope is a line of the log:** a Warning naming the route's path.

### Changed

- **The API document names every answer, and the deployment decides where it is published:** the systems overview
  answers `SystemsOverviewDto` (it named no body), every error answer is the platform's problem, the sign-in's routes
  are redirects (302); the document (`/openapi/v1.json`) and the page that reads it (`/swagger`) are published, anonymous,
  where `Diagnostics:ApiDocument` says so — no longer in Development by the environment's name; an exception's stack in
  its error answer likewise only by `Diagnostics:StackTraces`.
- **The environment file and the Seq sink are what the deployment says, in any environment:** the environment file is
  read when it exists (it was required in Production) — a deployment without it stops at the first key its settings'
  check misses, naming it; the logs go to Seq when the environment names the sink, whose address must then be an
  absolute http or https one (it was required in Production).

### Dependencies

- Bumped `TurnBasedGame.Contracts` to **1.3.0**: the event of what an account signs in with changed (only added).
- Bumped `Platform.Shared.*` to **1.34.0**, past **1.33.1** (the request log writes only the levels `Logging:LogLevel`
  lets through — at the default of Information a probe that answers is no longer written); the tests take
  `Microsoft.Extensions.TimeProvider.Testing` again, for a clock a test moves. The commit `/version` reports is read by
  the SDK's own Source Link: the repository's step that asked git for it is gone, and a test holds the stamp.

## [0.7.0] - 2026-11-29

### Changed

- **The BFF's mechanics come from the platform's package** (`Platform.Shared.Bff`): the sign-in by Authorization Code +
  PKCE with the admin scope, the session in Redis behind the cookie's secret, an admin session required everywhere (no
  session 401, no admin scope 403), the silent refresh, the CSRF header, the sign-out with revocation, the key ring in
  Redis and the platform's version. This BFF keeps what is its own — the routes it proxies, the systems overview, its
  limits. The cookie `tbgp.admin.session` and the key ring `admin-bff:data-protection:keys` keep their names; the
  sessions' keys change in this release (see the sign-out below: everyone signs in again once). Its tests hold what it
  adds; the package's own tests hold its mechanics.
- **The expiry of an access token is never assumed:** a token response without `expires_in` takes the token's own
  `exp`, and with neither the sign-in or the refresh fails as the identity provider's fault (502
  `General.UpstreamFailure`) — the BFF took five minutes.
- **One refresh per session at a time:** the parallel calls of a page whose token is due wait for the one refresh the
  first started; the lock that held them was kept per session for the process's whole life.
- **The accounts' routes in place of the players':** `/api/admin/accounts/**` reaches the Identity Service's
  `/admin/accounts/**` — the registry and every admin and owner action on an account; `/api/admin/players/**` is gone.
  Deactivation is one of those actions, `POST /api/admin/accounts/{id}/deactivate`, so the route of its own, onto the
  player's `/players/{id}/deactivate`, is gone too. A registry row carries one id, the account's, a nickname and an
  optional display name.
- **An account's access taken away ends its sessions at once:** a ban, a closed account or the admin's rights taken —
  the Identity Service's events — ends every session the account holds here, so its next request is a 401, not only
  its next token refresh (the bus, `RabbitMQ:Host`; no database: ending a session twice changes nothing).
- **Sign-out ends the sign-in at the Identity Service too:** `/logout` sends the browser to the Identity Service's end
  of the sign-in and back to `/signout-callback-oidc` (`Bff:PostLogoutRedirectUri`), so signing in again in the same
  browser asks for the password; a sign-in the Identity Service refuses leads to `/?signInError=…` instead of a bare
  error page. The sessions' keys are new — everyone signs in again once.

### Dependencies

- Bumped `Platform.Shared.*` to **1.33.0**, past 1.32.0, and took `Platform.Shared.Bff` in place of the platform's web,
  security and caching packages, YARP, the OpenIddict client and the Data Protection key ring's package, which it
  brings; took `Platform.Shared.Messaging` and `TurnBasedGame.Contracts` **1.2.0** — the Identity Service's events;
  dropped the tests' `Microsoft.Extensions.TimeProvider.Testing`. The tests assert an error answer — its status, its
  error code and its trace id — with the platform's helper (`ShouldBeProblemAsync`) in place of a copy of their own.

## [0.6.0] - 2026-11-27

### Security

- **A request's body is bounded:** at most 64 KB on any route (the platform's default, which was Kestrel's own, about
  28.6 MB), past it a 413 as it is read; an email template's create or change takes 256 KB — the Identity Service's
  own limit of those routes, a template's HTML.

### Added

- **A release page on GitHub for every version:** the main pipeline publishes it after the tag — the version's section of this changelog, the image by digest and the changes since the version before. A version without a section here stops the run before anything is published.
- **The platform's shared checks hold every project** (`Platform.Shared.Build`, a global package reference): the .NET
  analyzers as errors, the banned APIs (the clock read directly among them), the reference checks, the audit of
  vulnerable packages. Every pull request is read by gitleaks too: secrets and the platform's text rules, over its
  commits.

### Changed

- **The time is the BFF's clock** (`TimeProvider`): whether a session's access token is near its expiry, and the
  expiry assumed when a token response names none, are read from the registered clock, not from the machine's directly.

### Dependencies

- Bumped `Platform.Shared.*` to **1.30.0**, past 1.29.0 and 1.28.0 (the request body limit): the probes are logged at
  Debug; nothing in this BFF's code changes.
- **One .NET SDK, pinned by `global.json`** (10.0.404), locally, in CI and in the image: the runner image also carries
  a newer SDK, which `dotnet` took without the file — its analyzers differ from the ones a developer runs.

## [0.5.0] - 2026-11-21

### Added

- **Docker learns that the BFF is ready, not only started:** the image's health check runs the BFF itself with
  `--healthcheck`, which asks the running process's `/ready` on the loopback and exits 0 or 1 without starting
  (`Platform.Shared.*` **1.27.0**; the image has no shell, so the check is the BFF) — every 5 seconds in its first
  minute, every 30 seconds after. `docker compose up --wait` and `depends_on: service_healthy` wait for it.

### Dependencies

- Bumped `Platform.Shared.*` to **1.27.0** (the readiness probe), past 1.26.0 (the object storage, which this BFF does
  not use).
- CI: the main pipeline's Docker actions move to the versions that run on Node.js 24 (`docker/setup-buildx-action@v4`,
  `docker/login-action@v4`, `docker/build-push-action@v7`); the earlier ones ran on Node.js 20, which GitHub's runners
  deprecated.

## [0.4.0] - 2026-11-20

### Added

- The service image: a two-stage `Dockerfile` — built in the .NET SDK image, run on the chiseled ASP.NET Core 10.0.15
  runtime (no shell, a non-root user), both base images pinned by digest; the package-feed token is a BuildKit secret
  that never lands in a layer.
- The main pipeline: a merge to `main` runs the gate again, pushes the image to GHCR (tags: the version and
  `sha-<commit>`) and puts the annotated tag `vX.Y.Z`, naming the image digest, on the merge commit; a version already
  tagged stops the run, so every merge to `main` carries a new version.

### Changed

- **The platform's version comes from the release** (`Platform:Version`): it left `appsettings.json` for the platform's
  compose file, which gives both BFFs one, so a platform release no longer takes a release of this BFF; the local
  stack gives `local`. A start without it still stops, naming the key.
- **A deployment's environment comes from its environment file** (`Platform.Shared.*` **1.25.0**): the BFF reads `/run/secrets/environment.json` over `appsettings.json` as its last configuration layer, and in Production it does not start without it. `appsettings.json` keeps only the behaviour — the log levels, the rate limits, the client's id, the session's lifetimes, the console log: the components behind the proxy, the identity provider, the BFF's own public address, the client secret, Redis and Seq left it with their `localhost` defaults and the local client secret, so a deployment that forgets one stops at start, naming the key, instead of reaching for `localhost`. The local stack gives the same keys as environment variables.
- **HTTPS is decided by the BFF's public address**, `Bff:RedirectUri`, not by the environment's name: on https the session cookie and the sign-in's correlation cookie are `Secure` and the sign-in takes only https requests; plain http is accepted only for a local address (`localhost`, a name under `.localhost`, a loopback address), and any other http `Bff:RedirectUri` or `Bff:Authority` stops the start, naming the key. It was `Development` that lifted both: a stack on `localhost` running as Production could not sign in over http, and a deployment left in Development would have sent its cookies without `Secure`. Behind an edge proxy that takes TLS off, the proxy must be trusted in `ForwardedHeaders`, or every sign-in fails.
- **The OpenIddict client's keys are ephemeral** — in memory, new at each start — instead of development certificates created in the machine's certificate store: the client needs keys to start, but with Data Protection they protect nothing.
- **The logs go to Seq when the environment names it:** in Production `Serilog:WriteTo:Seq:Args:serverUrl` is required, elsewhere optional — the tests no longer ship their logs to a local Seq (they also run in about half the time).
- **Redis is read from `ConnectionStrings:redis` only** (the name the local stack gives it); `Redis:ConnectionString` is gone.

### Fixed

- **A browser could never complete a sign-in over plain http** (a local address): the sign-in's correlation cookie
  went out as `SameSite=None` without `Secure`, which browsers drop, so the return to `/signin-oidc` failed (ID2129);
  test clients keep such a cookie, which hid it. It is `SameSite=Lax` now, over https too — the identity provider
  returns by a top-level GET, which Lax lets through.
- **A sign-in in progress failed across a restart, a new container or a second instance:** the keys protecting its state (ASP.NET Core Data Protection) lived in the process's file system — lost with the container, never shared. They live in Redis now (`admin-bff:data-protection:keys`), under the BFF's own application name, so a sign-in started on one instance completes on another.
- **A proxied request's query reached the logs:** YARP wrote "Proxying to" the service's address with its query at
  Information — a registry's search text and filters, the hub's connection token, shipped to Seq. The `Yarp`
  category starts at Warning now, and a test checks that no line carries a proxied request's query.

### Security

- **Each package is restored from one source only** (`packageSourceMapping` in `nuget.config`): `Platform.Shared.*`
  from the platform's feed, everything else from nuget.org — the image's build too. NuGet took a package from
  whichever source answered first, so the same id and version published on nuget.org could have reached a build (the
  warning NU1507 said so).

### Dependencies

- Moved the .NET packages to the security servicing release **10.0.15** (from 10.0.13), the pinned `System.Security.Cryptography.Pkcs` and `.Xml` with them.
- Bumped `Platform.Shared.*` to **1.23.1** (its own .NET packages on 10.0.15; nothing changes here), then **1.25.0** (the environment file; Redis read from one key; Seq required in Production).
- Added `Microsoft.AspNetCore.DataProtection.StackExchangeRedis` **10.0.15** (the key ring in Redis).

## [0.3.0] - 2026-11-09

### Added

- **BFF session authentication — the default scheme; an admin session is required everywhere by default.** The session cookie names the server-side session in Redis, and a live session becomes the request's principal, carrying the scopes of its access token. Every route needs an admin session unless it says otherwise — the proxy routes, the notification hub and the BFF's own endpoints: no session → 401, a session without `platform.admin` → 403 (decided by the platform's admin requirement, the one the services apply), both with the platform problem body in the BFF; nothing reaches a service. Anonymous by declaration: `/login`, `/signin-oidc`, `/logout` and the process's own `/health`, `/ready`, `/version`.
- **The session cookie holds a random secret.** It was the session's id, which is also what the logs wrote. The cookie now carries 32 random bytes that the server does not keep; the session's key in Redis is their SHA-256, and the logs carry the session's own id, which opens nothing. Sessions opened before this change end.
- **CSRF header on the API.** Every `/api` request must carry `X-CSRF: 1` (on top of the `SameSite=Strict` cookie); without it → 403 with `errorCode` `Bff.CsrfHeaderMissing`, and nothing is proxied.
- **`GET /api/admin/systems` — the systems overview** (replaces `GET /api/admin/version`, new shape): the platform version (`platformVersion`) and, for every component — the four services, the user BFF and this BFF — its version, its readiness as its `/ready` reports it (`Ready`, `Degraded` while a soft dependency such as the broker is down, `Unready`, `Unreachable`) and the checks it listed; `degraded` is set when any component is not `Ready`. This BFF's own readiness comes from its own health checks, in-process (it was always reported healthy).

### Changed

- **Reports platform release 0.4.0** in the systems overview (`platformVersion`; `Platform:Version` was 0.3.0).
- **The error pipeline runs first.** `UsePlatformWeb()` now comes right after request logging (it ran last), so a failure anywhere below it and every bodyless error status (401, 403, 404, 429, 502) answer with `errorCode` + `traceId`.
- **The proxy obtains the session's access token before forwarding**, as a step of the proxy pipeline (the transform only attaches it): an unreachable Identity Service during a refresh → 502 `General.UpstreamFailure` with the session kept; a refresh token the Identity Service rejects → 401, the session deleted and the cookie cleared. Before, every failure there was a bare 502.
- **A crash at startup exits with a failure code** (it was logged and swallowed, so the orchestrator saw a clean exit).
- **Explicit nulls** (`Platform.Shared.*` **1.10.0**): the BFF's own responses and its Redis session entries write a null property as `"field": null` instead of omitting it. Proxied responses are the services' own.
- **Redis through the platform** (`AddPlatformRedis`): the sessions use the platform's one shared Redis connection, which also brings Redis's readiness check.
- **The sign-in milestones are logged:** a sign-in, a sign-out and a session ended by a rejected refresh token each write one Information line naming the session by its own id; a sign-in also names the account. No line carries the cookie's secret or a token. Every line is a source-generated method (`[LoggerMessage]`).
- **The BFF does not start without valid settings** (`Platform.Shared.*` **1.22.0** and its own sections): `Bff` (every address absolute http(s), the client's id and secret, a positive session lifetime), `Platform:Version` (it fell back to `0.0.0`), `RateLimiting` and `ForwardedHeaders` — a missing or invalid value stops the start with the key's name.
- **Reads have a rate limit of their own** (`Platform.Shared.*` **1.22.0**): GET and HEAD under `/api`, per admin, `RateLimiting:ReadPermitLimit` (300) per `RateLimiting:ReadWindowSeconds` (60), counted apart from writes; PATCH now counts as a write.
- **Log levels come only from `Logging:LogLevel`** (`Platform.Shared.*` **1.22.0**): Serilog writes, it no longer filters (`Serilog:MinimumLevel` is gone).
- **The client's address behind a proxy** is read from `X-Forwarded-For` only when the request comes from a proxy listed in `ForwardedHeaders:KnownProxies` / `ForwardedHeaders:KnownNetworks` (none by default — the header is ignored), so the limits per address and the logs see the admin, not the proxy (`Platform.Shared.*` **1.22.0**).
- **The systems overview states this BFF as its own `/ready` and `/version` do**, build time included (it reported none).

### Removed

- **The composite `/api/admin/dashboard`** (whole unpaginated player and session lists): the admin SPA composes its screens from the ordinary routes.
- **The manual admin-scope checks** in the proxy transform and in the BFF's own endpoints — the default authorization policy decides once, for every route.

### Fixed

- **After every sign-in an admin's calls failed for about nine minutes.** The session took the access token's expiry from the sign-in's state (15 minutes after the challenge) instead of the token response, so with five-minute access tokens the BFF kept sending an expired one until it finally refreshed.
- **The owner could not make or unmake admins through the admin app, and an admin could not deactivate a player:** the routes were missing. `/api/admin/players/**` now reaches every admin action of the Identity Service on a player, `grant-admin` and `revoke-admin` included, and `POST /api/admin/players/{id}/deactivate` reaches its `/players/{id}/deactivate`.
- **A session store that was temporarily unreachable answered 500** (`General.Internal`); it now answers `503 General.ServiceUnavailable` with `Retry-After` (`Platform.Shared.*` **1.22.0**). A request the client aborted is no longer logged as an error.
- **The silent token refresh never worked.** The OpenIddict client did not enable the refresh grant, so once the access token neared expiry every proxied call failed (502) for as long as the session lived; a rejected refresh token would have failed the same way instead of ending the session.
- **Logout with the Identity Service down** answered 500 and left the session alive. The session and the cookie now go first; revoking the refresh token is best effort.
- **The notification hub could not be reached through the BFF.** The proxy route matched only the exact path `/hubs/notifications`, so a SignalR client's negotiation (`/hubs/notifications/negotiate`) got 404; the route now covers the whole hub path.
- **`/ready` answered 500 and checked nothing.** It now checks Redis, the session store (`Platform.Shared.*` **1.13.0**): while Redis is down the BFF is unready (503) but alive.
- **The version matrix misreported the components:** it showed every one unhealthy (every `/ready` answered 500 before `Platform.Shared.*` 1.13.0) and, reading only the status code, would have shown a degraded one as healthy. The systems overview reads the `/ready` body.

### Dependencies

- Bumped `Platform.Shared.*` to **1.10.0**, then **1.11.0**, then **1.13.0**, then **1.22.0**, then **1.23.0** (test helpers of the services, nothing changes here); the tests run on the platform's Redis 8.6, the version the local stack runs (they ran on Redis 7), and take the stand-in for the Identity Service from `Platform.Shared.Testing`.
- Dropped the tests' unused `Microsoft.Extensions.Caching.StackExchangeRedis` and `NSubstitute` (the unit tests over a faked token service gave way to HTTP tests against a protocol-level stand-in for the Identity Service); the tests use `Platform.Shared.Testing` and `Microsoft.AspNetCore.Mvc.Testing`, and read the milestone lines with `Microsoft.Extensions.Diagnostics.Testing` **10.11.0**.
- CI: the PR pipeline runs on `ubuntu-24.04` (pinned deliberately) with `actions/checkout@v7` and `actions/setup-dotnet@v6` (Node 24); the format gate also runs the analyzers.

## [0.2.3] - 2026-10-27

### Changed

- **Reports platform release 0.3.0** in the admin version matrix `GET /api/admin/version` (`Platform:Version` was 0.2.0). Platform 0.3.0 is the virtual release that bundles the server-authoritative game redesign with the realtime per-player push; its authoritative record is the platform's bill of materials.

## [0.2.2] - 2026-10-27

### Changed

- **One JSON policy for every channel.** The BFF registers `AddPlatformJson()`: its own HTTP endpoints (dashboard, version matrix) follow the platform policy (camelCase, **null fields omitted**, **enums as strings**), and the Redis session store serializes with the injected policy instead of its own `JsonSerializerDefaults.Web` (existing sessions stay readable). Proxied downstream responses pass through unchanged.

### Dependencies

- Bumped `Platform.Shared.*` to **1.9.0** (unified platform JSON policy; the BFF uses neither the message bus nor the shared cache — dependency bump only, no behavioural change).

## [0.2.1] - 2026-10-27

### Added

- **BFFs in the admin version matrix** `GET /api/admin/version` — the matrix now covers every deployable component, not just the four backend services. The user BFF is fanned out over HTTP (new `Bff:UserBffUrl` config, `http://localhost:5200`), and the admin BFF reports its own version in-process (read from its entry assembly, always `healthy` — it is the one answering) rather than calling its own `/version` over HTTP.

## [0.2.0] - 2026-10-27

### Added

- **Platform version in the admin version matrix** `GET /api/admin/version` — the response now carries the platform release version (`platform`) alongside each component's own version. The value comes from the `Platform:Version` config (source of truth: the platform's release manifest).

### Dependencies

- Bumped `Platform.Shared.*` to **1.7.0** (the product integration events moved to `TurnBasedGame.Contracts`; the BFF does not consume them — dependency bump only, no behavioural change).
- Bumped `Platform.Shared.*` to **1.8.0** (typed error contract in the shared libs; the BFF only proxies downstream `ProblemDetails` through unchanged — dependency bump only, no behavioural change).

## [0.1.0] - 2026-10-25

Baseline — the functionally-complete, green service at the start of continuous changelog tracking.

### Added

- **BFF auth flow (OpenIddict client 7.7, Authorization Code + PKCE):** same server-side-token model as the User BFF (Redis session, `HttpOnly` cookie `tbgp.admin.session`, silent refresh, logout + revoke).
- **`platform.admin` scope enforcement:** the BFF decodes the access token and rejects non-admin requests with 403 **before** proxying (defense-in-depth; downstream services also enforce).
- **YARP reverse proxy** (admin routes): `/api/admin/players/**` → Identity, `/api/admin/conversations/**` → Chat, `/api/admin/sessions/**` → Game, `/hubs/notifications` → Notification (`admin:monitoring`).
- **Composite `/api/admin/dashboard`** (parallel Identity + Game) with timeout + graceful degradation.
- **Rate limiting:** platform fixed-window limiter on `/api` write methods.
- **Platform conventions:** single `.Api` project (no layers), Serilog (console + Seq), centralized `IExceptionHandler`, downstream URLs from configuration.
