# GoldBull.Connections.Abstractions

The contracts of named connections to external services: a `ConnectionDefinition` holds the type of a service, its
settings and the steps that may use it. It uses base class library types only.

The package is under construction: it holds the contracts, and no package implements them yet.

- A name has 1 to 64 ASCII letters, digits, `.`, `_` or `-`. Setting keys use `:` between levels and ignore case.
- `GetRequired`, `GetOptional`, `GetBoolean`, `GetInt32`, `GetTimeSpan` and `GetList` read the settings. A failure names the
  connection and the key, never the value. A list stands under `key:0`, `key:1` and so on.
- `AllowedSteps` limits which steps may use a connection; `*` stands for any characters. Without a list every caller is
  admitted, except for a connection type that a step library guards.
- A step reaches a connection through `IConnectionSource.GetForStepAsync`, `IConnectionHttpClientProvider` or
  `IConnectionPager`, which check the step. A refusal is a `ConnectionException`, whose message holds the name, the reason
  and the status only.
- `ConnectionRequestUri.Create` builds the URI of a request from the address of a connection and a relative path. It
  refuses a path that could leave the address, such as `..` in any percent encoding or `//host`.
- The other contracts cover secrets (`ISecretResolver`, `IConnectionSecrets`), authentication and access tokens, testing,
  rate limit hints and the redaction of secrets from the text of a service.

## Install

```bash
dotnet add package GoldBull.Connections.Abstractions
```
