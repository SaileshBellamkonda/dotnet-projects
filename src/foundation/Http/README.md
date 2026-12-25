# GoldBull.Http

Call JSON APIs through one ready-made client interface instead of declaring a Refit interface for each API, add an
OAuth2 access token to any `HttpClient`, keep a client away from internal addresses, and keep credentials out of your
HTTP logs.

## Install

```bash
dotnet add package GoldBull.Http
```

## Usage

```csharp
using System.Text.Json.Nodes;
using GoldBull.Http;
using Microsoft.Extensions.DependencyInjection;

services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://api.example.com/"))
    .AddOAuth2TokenHandler("Orders:OAuth2");     // the configuration section with the token settings
services.AddJsonHttpClient("orders");

// later, from the service provider
IJsonHttpClient orders = provider.GetRequiredKeyedService<IJsonHttpClient>("orders");
using var response = await orders.GetAsync<JsonObject>("orders/42");
```

Configuration for the token handler:

```json
{
  "Orders": {
    "OAuth2": {
      "TokenEndpoint": "https://identity.example.com/oauth2/token",
      "ClientId": "orders-client",
      "ClientSecret": "",
      "Scope": "orders.read"
    }
  }
}
```

The grant type is client credentials by default; authorization code, password and refresh token are also supported.

## What is there

- `IJsonHttpClient`: GET, POST, PUT, PATCH and DELETE with optional body, query and headers. By default it reads and
  writes `System.Text.Json` document types (`JsonNode`, `JsonObject` and so on). For your own types, pass
  `RefitSettings.ForJsonContext(...)` with your source-generated context to `AddJsonHttpClient`.
- `AddOAuth2TokenHandler`: adds the token to the requests of an `HttpClient`.
- `AddOAuth2AccessTokenProvider`: `IOAuth2AccessTokenProvider` gives a token to code that sends no request through such a
  client. The handler gets its tokens from it too.
- `AddOutboundAddressGuard`: refuses requests to internal and other blocked addresses (see below).
- `UseCredentialSafeLogging`: replaces the default `HttpClient` loggers by one that never writes headers, query
  strings or bodies. The two registrations above apply it for you.

## Where tokens are kept

Tokens are kept in an `IOAuth2TokenStore`, in memory unless the host registers one of its own, so a cached token and a
refresh token that the server replaced survive the handler chains that `IHttpClientFactory` rebuilds (every two minutes
by default). The token handler used to hold the token itself and lost both at each rebuild.

The store key is the caller's name followed by a SHA-256 over the token endpoint, client id, grant type, scope, user
name, authorization code and redirect URI. It holds no secret in readable form, and the client secret and password are
no part of it. The token handler's name is `handler:{section}` or `handler:{section}/{serviceKey}`, with `%` and `/`
inside either written as `%25` and `%2F`.

- Clients with the same configuration section and service key share one token. A service key belongs to one section: a
  second section under it is refused at registration.
- A change of any of the seven values gives a new key, and what was kept under the old one is not read again. A client
  whose refresh token is replaced at each use then has to be authorized anew.
- A change of only the client secret or password keeps the key: the cached token is used until it expires or the server
  rejects it.
- A configured refresh token that changes wins over the stored one.
- A token without `expires_in` is used for at most one hour. A token is given up 30 seconds before it expires; one that
  lives no longer than that still goes to the calls that waited for it.

A token request does not end with the call that started it, because the server may replace the refresh token as soon as
it has the request. It runs for at most 100 seconds and its tokens are stored. A `tokenClient` that you give the
provider has to stay usable until then.

The default token client follows no redirect: a `307` or `308` would send the form, and the secrets in it, to another
address. Turn redirects off in a token client of your own, whether you name it with `HttpClientName` or pass it to the
provider.

A store of your own holds secrets: encrypt what it writes outside the process and do not log it. `UpdateAsync` has to be
exclusive for a key among every user of the store, so that a refresh token replaced at each use is used only once.

## Refusing internal addresses

Add the guard to a client whose target address comes from a user or a database, so that a request cannot reach your
internal network or a cloud metadata service.

```csharp
services.AddHttpClient("webhooks").AddOutboundAddressGuard(new OutboundAddressGuardOptions());
```

The guarded client resolves the target name, refuses it when any of its addresses is blocked, and connects only to an
address it checked. A request that is blocked fails with `OutboundAddressBlockedException`, whose message holds no
address. Only public addresses are allowed by default:

| Addresses | Allowed |
|---|---|
| Public | yes |
| Private (RFC 1918, shared address space, IPv6 unique local) | with `AllowPrivate` |
| Loopback | with `AllowLoopback` |
| Link-local, cloud metadata and platform services, multicast, unspecified, reserved, documentation, benchmarking, Teredo | never |

An IPv4-mapped, 6to4 or `64:ff9b::/96` NAT64 address is judged by the IPv4 address it carries.
`OutboundAddressGuard.IsBlocked` applies the same table to one address.

A guarded client also:

- follows no redirect and keeps no cookie;
- uses no proxy, not even one from the environment, unless you name one;
- refuses `localhost` (unless `AllowLoopback`), `metadata.google.internal` and `metadata.goog` by name, and does not use
  HTTP/3.

You may change other settings of its handler, such as TLS options, with `ConfigurePrimaryHttpMessageHandler`. Creating
the client fails when the primary handler was replaced or its connect callback, redirect, cookie or proxy setting was
changed.

**With a proxy**, set `Proxy` (an `http` or `https` address) and `ProxyEnforcesAddressPolicy`; without the second the
registration throws. The proxy itself may have a private or loopback address. The **proxy resolves the target name**, so
the guard only refuses blocked IP literals, `localhost` and the two metadata names. A name that resolves to an internal
address, and a redirect that the proxy follows, are for the proxy to refuse. A `Host` header set by the caller is not
checked either.

### Without `IHttpClientFactory`

For a client that the factory does not build, `OutboundAddressGuard.CreateHandler(options)` gives a handler that you
dispose:

```csharp
using HttpClient client = new(OutboundAddressGuard.CreateHandler(new OutboundAddressGuardOptions()));
```

It guards as a guarded client does: the same address check on the connection, the same refusals by name and IP literal,
no redirect, no cookie, no proxy but the one you name under the same rule, and no HTTP/3. It gets nothing the factory
adds: no handler or default of the host, so no logging, retry or other resilience, and no replacement of the handler
over time (a connection is given up after two minutes). What the next section lists, it does not cover either.

The handler is a `DelegatingHandler` whose `InnerHandler` is the `SocketsHttpHandler` that connects. Before the first
request you may change what the guard does not rest on, such as TLS options, client certificates, time limits, pool
sizes, `ActivityHeadersPropagator` and `MeterFactory`. A change of `ConnectCallback`, `PlaintextStreamFilter`,
`AllowAutoRedirect`, `UseCookies`, `UseProxy` or `Proxy`, or another inner handler, voids the guard, and this handler
does not notice it. Requests sent through the inner handler alone skip the refusals by name.

### What the guard does not cover

- **The OAuth2 token request.** `AddOAuth2TokenHandler` requests its token through another client, which is not guarded.
  Where the token endpoint comes from untrusted settings, add the guard to that client too: the one named by
  `HttpClientName`, else `OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME`.
- **A handler replaced later.** An `IHttpMessageHandlerBuilderFilter`, or a `PostConfigure<HttpClientFactoryOptions>`
  registered after the guard, can replace the handler unnoticed. A handler added that way runs below the check of the
  target, as does any handler that answers or sends a request itself.
- **Your own NAT64 prefix.** Only `64:ff9b::/96` is read as NAT64. With another prefix, or ISATAP or another translation
  form, the IPv4 address inside is not checked.
- **Public addresses that lead inside**, such as the host's own public address, internal networks on public ranges or a
  public service that forwards inward.
- **Other clients and SDKs** that do not use this client or have an HTTP stack of their own.

`OutboundAddressBlockedException` is an `HttpRequestException`, so a retry policy retries it unless you exclude it. Other
resolution and connection failures keep the usual .NET message, which names the host and port.

## Metrics

The token handler records on the meter `GoldBull.Http` (`HttpTelemetry.METER_NAME`). Subscribe to it with `AddMeter`.

| Instrument | Type | Records |
|---|---|---|
| `http.oauth2.token.requests` | counter | each time a request needed a token, tagged `http.oauth2.outcome` |
| `http.oauth2.token.duration` | histogram, ms | each call of the token endpoint |

`http.oauth2.outcome` is `acquired`, `reused` (the cached token), `refreshed_after_401`, `failed` or `cancelled` (the request
was cancelled while it waited for the token). No client name, URL, scope or client id is a tag.

## What you also need

Nothing beyond this package. `Refit`, `Microsoft.Extensions.Http` and the options packages are installed with it.

## Documentation

[HTTP client logging](https://saileshbellamkonda.github.io/dotnet-projects/logging.html)
(section 18)
