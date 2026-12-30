# GoldBull.Berth.Modules.AspireDashboard

A throwaway Aspire dashboard for tests, to receive OpenTelemetry data over OTLP and to look at it. The package is built
on `GoldBull.Berth` and is based on a modified copy of the AspireDashboard module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
AspireDashboardContainer dashboard = new AspireDashboardBuilder("mcr.microsoft.com/dotnet/aspire-dashboard:13").Build();

await dashboard.StartAsync(cancellationToken);

string otlpEndpoint = dashboard.GetOtlpGrpcAddress();
string dashboardAddress = dashboard.GetDashboardAddress();
```

`GetOtlpHttpAddress` returns the endpoint for OTLP over HTTP. **The dashboard lets everyone in without signing in**
(`DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS=true`), so use it for tests only and send it no secrets. The package needs
a [container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Aspire is published by Microsoft under the MIT
License; the image holds further software under its own licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
