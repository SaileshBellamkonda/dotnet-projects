# GoldBull.NetTiller.Health

Health checks for an application that uses NetTiller. They report the state of the engine, the session pool, device
slots, session closes and each credential domain, so that your usual health endpoint can show problems.

## Install

```shell
dotnet add package GoldBull.NetTiller.Health
```

## Usage

```csharp
using Microsoft.Extensions.Diagnostics.HealthChecks;

builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureObservability(static observability => observability.AddHealthChecks());

// NetTiller does not add itself to the health check service of the host. Add the registrations yourself.
IHealthChecksBuilder checks = builder.Services.AddHealthChecks();

foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations())
{
    checks.Add(registration);
}
```

With keyed credential domains, pass their keys, where `null` is the default domain:
`NetTillerHealthChecks.CreateRegistrations([null, "lab"])`, and call `AddHealthChecks` on each domain.

The registrations carry the tags `NetTillerHealthChecks.LIVE_TAG` or `NetTillerHealthChecks.READY_TAG`. Thresholds are
set on `NetTillerHealthOptions`:

```csharp
observability.AddHealthChecks(options => options.Window = TimeSpan.FromMinutes(10));
```

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- The health check service of the host (`AddHealthChecks` on the service collection): part of ASP.NET Core, otherwise
  the package `Microsoft.Extensions.Diagnostics.HealthChecks`.

## Documentation

[Telemetry, logging and health guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/10-telemetry-and-logging.md)
