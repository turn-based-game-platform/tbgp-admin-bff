# Admin BFF

Backend-for-Frontend for the Turn-Based Game Platform admin SPA. A thin YARP reverse proxy + composite aggregation service that holds OAuth tokens server-side (Redis), exposes an HttpOnly session cookie, and enforces the `platform.admin` scope before proxying to admin endpoints.

## Stack

- **Runtime:** .NET 10, C# 14
- **Proxy:** YARP 2.3
- **Auth:** OpenIddict client (Authorization Code + PKCE) against the Identity Service
- **Sessions:** Redis (sliding expiration, server-side token storage)
- **Rate limiting:** fixed-window on write endpoints (`/api` POST/PUT/DELETE), configurable via `RateLimiting` section
- **Logging:** Serilog (console + Seq)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (Redis)

## Architecture

A BFF is a thin proxy + aggregation service — **single project**, no Domain/Application/Infrastructure layers (blueprint §21).

| Folder | Responsibility |
|---|---|
| `Auth/` | OpenIddict client flow, Redis session store, token refresh/revoke, login/logout endpoints |
| `Proxy/` | YARP routes/clusters + Bearer token propagation + `platform.admin` scope enforcement |
| `Dashboard/` | Composite `/api/admin/dashboard` endpoint (parallel downstream calls) |
| `Versioning/` | `/api/admin/version` systems matrix (parallel fan-out + timeout + graceful degrade) |

## Auth Flow (blueprint §12.1-12.2)

1. Browser → `/login` → OpenIddict challenge → Identity Service `/connect/authorize` (PKCE)
2. Identity issues code → BFF exchanges at `/connect/token` → access + refresh token
3. BFF stores tokens in **Redis** keyed by random `SessionId` (sliding expiration 1h)
4. Browser gets only `SessionId` in `HttpOnly + SameSite=Strict` cookie
5. BFF checks `platform.admin` scope on the access token, then attaches it as `Bearer` downstream
6. Silent refresh: BFF uses refresh token when access token nears expiry
7. Logout: BFF deletes Redis session + calls `/connect/revoke` + clears cookie

## Routes (spec §6.3)

| Route | Proxied To |
|---|---|
| `/api/admin/players/**` | Identity Service admin endpoints |
| `/api/admin/conversations/**` | Chat Service admin endpoints |
| `/api/admin/sessions/**` | Game Service admin endpoints |
| `/hubs/notifications` | Notification Service (SignalR, admin:monitoring) |
| `/api/admin/dashboard` | Composite (Identity + Game) |
| `/api/admin/version` | Systems matrix — platform version + version/health of every deployable component |

## Build & Test

```bash
dotnet build AdminBffService.sln
dotnet test AdminBffService.sln
```

## License

AGPLv3