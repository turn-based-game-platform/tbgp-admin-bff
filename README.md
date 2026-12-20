<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/assets/mark-dark.svg">
    <img alt="" src=".github/assets/mark-light.svg" width="96" height="96">
  </picture>
</p>

# Admin BFF

Backend-for-Frontend for the Turn-Based Game Platform admin SPA. A thin YARP reverse proxy that holds OAuth tokens server-side (Redis), exposes only an HttpOnly session cookie to the browser and requires the `platform.admin` scope on every route, plus one operational overview of the platform's components.

## Stack

- **Runtime:** .NET 10, C# 14
- **Proxy:** YARP 2.3
- **Auth:** OpenIddict client (Authorization Code + PKCE) against the Identity Service, a sign-in made anew each time
- **Sessions:** Redis (server-side token storage; an hour idle, eight hours at most from the sign-in)
- **Rate limiting:** fixed windows on `/api`, writes and reads each with a limit of their own (`RateLimiting` section)
- **Logging:** Serilog (console + Seq)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (Redis), MassTransit's test harness (the bus in memory)

## Architecture

A BFF is a thin proxy — **single project**, no Domain/Application/Infrastructure layers. It stitches no domain data together: the admin SPA composes its screens from the ordinary routes. Its mechanics — the sign-in, the session and its admin policy, the token's refresh and propagation, CSRF, the sign-out, the key ring — are the platform's package `Platform.Shared.Bff`; what is here is this BFF's own.

| Folder | Responsibility |
|---|---|
| `Proxy/` | YARP routes and clusters of the services' admin endpoints and the hub |
| `Systems/` | `/api/admin/systems`, the platform version and every component's version and readiness (parallel calls, each with a timeout) |

## Auth Flow

1. Browser → `/login` → OpenIddict challenge → Identity Service `/connect/authorize` (PKCE), asking for a sign-in made anew (`prompt=login`): the admin's own step each time, never a sign-in the Identity Service still holds in the browser
2. Identity issues code → BFF exchanges at `/connect/token` → access + refresh token; a sign-in the identity token says was made before `/login` started (`auth_time`) is refused → `/?signInError=Bff.SignInFailed`
3. BFF stores tokens in **Redis** under the SHA-256 of a new random secret; the session's own id is a UUIDv7, the value the logs carry. An hour without the admin's own request ends it — a request the admin app makes by itself carries `X-Background: 1` and renews nothing, nor does the hub's connection or a token's refresh — and it lives eight hours at most from the sign-in, however it is used; the hub's connection ends with it (checked every minute)
4. Browser gets only the secret, in an `HttpOnly + SameSite=Strict` cookie, `Secure` when the BFF's public address is https
5. Every route requires a session whose access token carries `platform.admin`: no session → 401, no scope → 403
6. BFF attaches `Bearer` access token to downstream calls (YARP transform); the browser's cookies never reach a service
7. Silent refresh: BFF uses refresh token when access token nears expiry — one refresh per session at a time; the expiry is the token response's `expires_in`, else the token's own `exp`, never assumed
8. Logout: BFF deletes Redis session + calls `/connect/revoke` + clears cookie, then sends the browser to the Identity Service to end its own sign-in and back to `/signout-callback-oidc` — signing in again in the same browser asks for the password

The state of a sign-in, between `/login` and `/signin-oidc`, is protected by ASP.NET Core Data Protection, whose key ring
lives in Redis (`admin-bff:data-protection:keys`, application name `admin-bff`): a sign-in started on one instance
completes on another, and a restart loses none. The OpenIddict client's own encryption and signing keys are ephemeral — in
memory, new at each start: with Data Protection they protect nothing.

## Settings

`appsettings.json` holds only the BFF's behaviour — the log levels, the rate limits, the OpenIddict client's id, the
session's lifetimes (`Bff:SessionSlidingExpiration` an hour idle, `Bff:SessionAbsoluteExpiration` eight hours at most,
`Bff:SessionCheckInterval` a minute between the hub connection's checks) and the token's refresh window, the bus's retry
ladder (`Messaging:Retry`), the console log — and is the same everywhere. A deployment's environment comes from its
environment file, `/run/secrets/environment.json`, a JSON file shaped like `appsettings.json` and read over it when it
exists; the local stack gives the same keys as environment variables. The platform's version is the release's, which its
compose file gives (`local` on the local stack). A missing or invalid value stops the start, naming the key — a
deployment without its environment file stops at the first key it misses.

| Key | What |
|---|---|
| `ConnectionStrings:redis` | Redis — the sessions and the key ring of the sign-in |
| `RabbitMQ:Host` | The broker — the Identity Service's events that take an account's access away and end its sessions |
| `Bff:IdentityUrl`, `Bff:ChatUrl`, `Bff:GameUrl`, `Bff:NotificationUrl`, `Bff:UserBffUrl` | The components behind the proxy and in the systems overview, inside the deployment's network |
| `Bff:Authority` | The identity provider's public address: https, or plain http only when it is local |
| `Bff:RedirectUri` | The BFF's own public address of the sign-in's return (`…/signin-oidc`): https, or plain http only when it is local. Its scheme decides: on https the cookies are `Secure` and the sign-in takes only https requests |
| `Bff:PostLogoutRedirectUri` | The BFF's own public address of the return once the Identity Service ended its sign-in (`…/signout-callback-oidc`): https, or plain http only when it is local |
| `Bff:ClientSecret` | The OpenIddict client's secret at the identity provider |
| `Platform:Version` | The platform's version, which the systems overview reports — the release's (`Platform__Version` in its compose file), not this BFF's |
| `Serilog:WriteTo:Seq:Name`, `Serilog:WriteTo:Seq:Args:serverUrl` | The Seq sink (`Seq`) and its address: the logs go to Seq when the environment names the sink, and its address is then an absolute http(s) one |
| `Diagnostics:ApiDocument` | `true` publishes the API document (`/openapi/v1.json`) and the page that reads it (`/scalar/v1`, Scalar — nothing sent outward; with an admin's session it calls every route as the app does), anonymous; off without the key |
| `Diagnostics:StackTraces` | `true` puts an exception's stack into its error answer — a developer's setting; off without the key |
| `Telemetry:Endpoint` | The OpenTelemetry receiver's base address (OTLP over HTTP — Seq's is `http://<seq>/ingest/otlp`): the BFF's spans and metrics go there; nothing is shipped without it |
| `ForwardedHeaders:KnownNetworks`, `ForwardedHeaders:KnownProxies` | The edge proxies whose `X-Forwarded-*` headers are trusted — behind a proxy that takes TLS off, needed for an https `Bff:RedirectUri` (otherwise every sign-in fails) |

## Routes

| Route | Proxied To |
|---|---|
| `/api/admin/accounts/**`, `/api/admin/email-templates/**` | Identity Service admin endpoints — the accounts' registry and every action on an account (ban, deactivation, the admin role), the email templates |
| `/api/admin/conversations/**` | Chat Service admin endpoints |
| `/api/admin/sessions/**` | Game Service admin endpoints |
| `/hubs/notifications/**` | Notification Service (SignalR, negotiation included, `admin:monitoring`) |
| `/api/admin/systems` | First-party: the platform version + version and readiness of every deployable component |

`/login`, `/signin-oidc`, `/logout`, `/signout-callback-oidc` and the process's own `/health`, `/ready`, `/version` are anonymous, and so are the API document and its page where the deployment publishes them (`Diagnostics:ApiDocument`). Every `/api` request carries `X-CSRF: 1`.

A request's body is at most 64 KB, past it a 413; an email template's create or change takes 256 KB — what the
Identity Service takes there, a template's HTML.

## Build & Test

Restoring takes the platform's packages from GitHub Packages, which asks for a token even for a public package — a
classic one with `read:packages`: [how to give it](https://github.com/turn-based-game-platform/tbgp-deploy#build-a-service-from-source).
The tests start their own containers: Docker must run.

```bash
dotnet build AdminBffService.sln
dotnet test AdminBffService.sln
```

A service runs within the whole platform: [the platform host](https://github.com/turn-based-game-platform/tbgp-platform-host)
starts every one with its environment on .NET Aspire, and [the release](https://github.com/turn-based-game-platform/tbgp-deploy#run-it-locally)
runs them from their images.

## License

AGPLv3
