# Changelog

All notable changes to the Admin BFF are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- **Explicit nulls** (`Platform.Shared.*` **1.10.0**): the BFF's own responses (admin dashboard, version matrix) and its Redis session entries write a null property as `"field": null` instead of omitting it. Proxied responses are the services' own.
- **Redis through the platform** (`AddPlatformRedis`): the sessions use the platform's one shared Redis connection, which also brings Redis's readiness check.

### Fixed

- **`/ready` answered 500 and checked nothing.** It now checks Redis (`Platform.Shared.*` **1.13.0**). The version matrix showed every component unhealthy for the same reason; with the services on 1.13.0 it shows their real readiness (a component reporting `degraded` still reads as healthy here).

### Dependencies

- Bumped `Platform.Shared.*` to **1.10.0**, then **1.11.0**, then **1.13.0**.
- Dropped the tests' unused `Microsoft.Extensions.Caching.StackExchangeRedis`; the readiness test uses `Platform.Shared.Testing` and `Microsoft.AspNetCore.Mvc.Testing`.

## [0.2.3] - 2026-10-27

### Changed

- **Reports platform release 0.3.0** in the admin version matrix `GET /api/admin/version` (`Platform:Version` was 0.2.0). Platform 0.3.0 is the virtual release that bundles the server-authoritative game redesign with the realtime per-player push; its authoritative record is the platform BOM (`release-train.md` in the architecture docs), which moved there from the aggregator root.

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

- **Platform version in the admin version matrix** `GET /api/admin/version` — the response now carries the platform release version (`platform`) alongside each component's own version. The value comes from the `Platform:Version` config (source of truth: `RELEASE-TRAIN.md`).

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
