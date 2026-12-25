# GoldBull.Connections

Named connections to external services, defined in configuration, over the contracts of
`GoldBull.Connections.Abstractions`.

The package is under construction: definitions and secrets are read; the HTTP client, authentication and testing of a
connection are not there yet.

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

## Install

```bash
dotnet add package GoldBull.Connections
```
