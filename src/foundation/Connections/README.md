# GoldBull.Connections

Named connections to external services, defined in configuration, over the contracts of
`GoldBull.Connections.Abstractions`.

The package is under construction: definitions and secrets are read and requests are authenticated; the HTTP client and
testing of a connection are not there yet.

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

## Install

```bash
dotnet add package GoldBull.Connections
```
