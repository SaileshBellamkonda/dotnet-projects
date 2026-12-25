# GoldBull.Http

Call JSON APIs through one ready-made client interface instead of declaring a Refit interface for each API, add an
OAuth2 access token to any `HttpClient`, and keep credentials out of your HTTP logs.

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
- `UseCredentialSafeLogging`: replaces the default `HttpClient` loggers by one that never writes headers, query
  strings or bodies. The two registrations above apply it for you.

Tokens are kept in an `IOAuth2TokenStore`, in memory unless the host registers one of its own, so a cached token and a
refresh token that the server replaced survive the handler chains that `IHttpClientFactory` rebuilds. A token is used
again by every handler with the same section and service key, and a change of the token endpoint, client id, grant type,
scope or user name starts afresh. A configured refresh token that changes wins over the stored one. A token without
`expires_in` is used for at most one hour.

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
