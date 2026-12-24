# GoldBull.Connections.Abstractions

The contracts of named connections to external services: a `ConnectionDefinition` holds the type of a service, its
settings and the steps that may use it. It uses base class library types only.

The package is under construction: the definition and its settings reader are there, the services that look a connection
up are not.

- A name has 1 to 64 ASCII letters, digits, `.`, `_` or `-`. Setting keys use `:` between levels and ignore case.
- `GetRequired`, `GetOptional`, `GetBoolean`, `GetInt32`, `GetTimeSpan` and `GetList` read the settings. A failure names the
  connection and the key, never the value. A list stands under `key:0`, `key:1` and so on.
- `AllowedSteps` limits which steps may use a connection; `*` stands for any characters. Without a list every caller is
  admitted, except for a connection type that a step library guards.

## Install

```bash
dotnet add package GoldBull.Connections.Abstractions
```
