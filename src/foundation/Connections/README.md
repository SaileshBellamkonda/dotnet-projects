# GoldBull.Connections

Named connections to external services, defined in configuration, over the contracts of
`GoldBull.Connections.Abstractions`.

The package gives named connections to external services: definitions, secrets and an HTTP client with authentication,
retry, rate limits, paging and a test of the connection.

```csharp
services.AddConnections(configuration);
```

```json
{
  "ConnectionSecrets": { "FileRoot": "/var/run/secrets/connections" },
  "Connections": {
    "crm": {
      "Type": "http",
      "AllowedSteps": [ "Http/*" ],
      "BaseAddress": "https://crm.example.com/api/",
      "Auth": { "Kind": "Bearer", "Token": "secret:file:crm/token" }
    }
  }
}
```

`IConnectionSource` gives the definitions and `IConnectionSecrets` the setting values. A value of the form
`secret:{scheme}:{reference}` is resolved each time it is read. A value that starts with `secret:` without that whole form
is refused, and any other value is taken as it is. `env` names an
environment variable, `config` a configuration key, and `file` a file of at most 64 KiB below `FileRoot`, from which one
trailing line end is removed. `AddSecretResolver<T>` adds a scheme.

## Authentication

`Auth:Kind` names how requests are authenticated; without it they carry no credentials. A kind that nothing answers to
stops the host at start. `AddConnectionAuthenticator<T>` adds a kind or replaces a built-in one.

| Kind     | Settings below `Auth` |
|----------|-----------------------|
| `ApiKey` | `Key`, and one of `Header` or `QueryParameter` |
| `Basic`  | `UserName`, `Password`; one of the two may be empty |
| `Bearer` | `Token` |
| `OAuth2` | `TokenUrl`, `ClientId`, `ClientSecret`, `Scope`; with `RefreshToken` the refresh token grant is used and `ClientSecret` is optional |

A secret or token that holds CR, LF or NUL is refused. `IConnectionAccessTokenProvider` gives the access token of an
`OAuth2` connection to code that sends no HTTP request.

The token request goes to `TokenUrl` under the network settings of the connection, below `Network`: internal addresses
are refused unless `AllowPrivate` or `AllowLoopback` permits them, and no redirect is followed. With `Proxy` it goes
through that proxy, with `ProxyUserName` and `ProxyPassword` when set; `ProxyEnforcesAddressPolicy` has to be `true`,
which states that the proxy blocks internal and metadata addresses.

## HTTP client

`IConnectionHttpClientProvider.GetClientAsync(name, stepName, ct)` gives the client of a connection that the step may use.
Its `BaseAddress` is the configured one; build request addresses with `ConnectionRequestUri.Create`. All steps share the
client, so do not change its headers.

The client keeps to the base path and the `Limits` of the connection, follows no redirect, keeps no cookie, blocks internal
addresses unless `Network:AllowPrivate` or `Network:AllowLoopback` is true, and fails a response larger than
`MaxResponseBytes` (1 MiB by default). The authentication kind of `Auth:Kind` is applied to each request; a request body
of more than 4 MiB is refused then. A request that may be repeated keeps its body in memory: one of more than 4 MiB is
sent once, or refused when its length is not known in advance. It sends asynchronously only.

A proxy is named in `Network:Proxy` and needs `Network:ProxyEnforcesAddressPolicy` true. A bad limit or such a proxy
stops the host at start.

### Time limits, retries and rate

| Setting | Default | Meaning |
|---|---|---|
| `Timeout` | `00:01:40` | One request with its attempts and the waits between them |
| `Retry:AttemptTimeout` | `00:00:30` | One attempt |
| `Retry:MaxRetries` | `3` | Sends after the first one, up to 10; `0` sends once |
| `Retry:Delay` | `00:00:01` | Wait before the first retry, doubling after it |
| `RateLimit:PermitsPerSecond` | none | Requests a second, counted in this process only |
| `RateLimit:Burst` | the rate, rounded up | Requests that may go at once |

`GET`, `HEAD`, `OPTIONS` and a request with an idempotency key are repeated after a network failure, a slow attempt, a
rate limit refusal and the statuses 408, 500, 502, 503 and 504. Any other write is sent once. `Retry-After`, or the delay
that an `IRateLimitHintParser` of the connection type reads, is kept when it fits into the time limit. When the
authenticator has new credentials after a 401, the request is sent once more, writes included. A request that runs out of
time, or whose turn under the rate would come after `Timeout`, fails with `ConnectionFailureReason.Timeout`.

`ConnectionRequestOptions` changes one request: `RetryMode` (`Never`, or `RateLimitOnly` to repeat a write that was
refused for the rate), `IdempotencyKey` (allows retries; add the header of the service yourself), `Timeout`,
`MaxResponseBytes` (lowers the limit of the connection) and `Streaming` (the body is not read in advance; send with
`HttpCompletionOption.ResponseHeadersRead`, and limit the time of reading it with your own token).

## Secret addresses and redaction

A `BaseAddress` that is a `secret:` reference is treated as a credential: the client makes no trace of its requests and
publishes its transport metrics under another meter, and a failure is a `ConnectionException` without the message and
the inner exception of the transport. Host and port can still appear in .NET connection and name resolution telemetry.
An API key sent in the query is kept out of traces in the same way. The request that was sent holds the full address,
so do not log it.

Run a text of a service through a redaction before you return or log it:

```csharp
IConnectionRedaction redaction = await redactor.CreateAsync(connection, response.RequestMessage, cancellationToken);
string safe = redaction.Redact(body);
```

It replaces the configured secrets and their previous values, the Basic credential, the last access tokens, what was
added to the sent request and, for a secret address, the address, its path, its query values and its path segments of
eight characters or more, each as written and percent encoded. A value that the service changed otherwise is not found.

## Paging

`IConnectionPager.ReadAllAsync(name, stepName, request, ct)` reads a list page by page, each with a `GET` that carries
the headers of the request, through the client of the connection.

| `Style` | Next page | Needs |
|---|---|---|
| `Offset` | The number of items read, as `ParameterName` | `ParameterName` |
| `PageNumber` | The page number plus one, as `ParameterName` | `ParameterName` |
| `Cursor` | The value of `NextExpression`, as `ParameterName` | `ParameterName`, `NextExpression` |
| `LinkHeader` | The `Link` header with `rel="next"` | nothing |
| `NextLink` | The address that `NextExpression` selects | `NextExpression` |

`ItemsExpression` and `NextExpression` are JMESPath; write a name with a dot in quotes, such as `"@odata.nextLink"`.
Without `ItemsExpression` the body is the list. A number that `Path` gives for `ParameterName` is where counting starts,
otherwise offsets start at 0 and pages at 1. `PageSize` is not sent: put the size parameter of the service into `Path`.
A page with fewer items than `PageSize` ends an `Offset` or `PageNumber` list, as an empty page always does.

A read stops at `MaxPages` (100), `MaxItems` (10000) or `MaxTotalBytes` (10 MiB) and sets `Truncated`; a page that
would pass the byte limit is left out. A next page stays at the scheme, host, port and base path of the connection and
within its `Limits`; another address, or one already read, fails with `ConnectionFailureReason.RequestRefused`. A page
without a success status fails with its `StatusCode`, and after the first page `PagesRead` says how many were taken.

## Testing a connection

The `IConnectionTester` of the type `http` sends one `GET` to `TestPath`, a path below the base address that is empty
when not set, through the client of the connection. It does not retry and does not read the body. The result holds
whether it passed, the class of the status, the time it took and a `ConnectionFailureReason`: `Unauthorized` for 401 and
403, `Rejected` for any other status without success, `RequestRefused` also for settings that cannot be used. The tester
does not check `AllowedSteps`; look the connection up with `GetForStepAsync` first.

## Install

```bash
dotnet add package GoldBull.Connections
```
