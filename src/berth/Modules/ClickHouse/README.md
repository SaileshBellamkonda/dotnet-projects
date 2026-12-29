# GoldBull.Berth.Modules.ClickHouse

A throwaway ClickHouse database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the ClickHouse module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ClickHouseContainer clickHouse = new ClickHouseBuilder("clickhouse/clickhouse-server:26.8.80.15-alpine@sha256:fafcca516bcb58be40b57d948e80b0e2cffa8d0dad3b8e1caa08043dc19ff5aa").Build();

await clickHouse.StartAsync(cancellationToken);

string connectionString = clickHouse.GetConnectionString();
```

The connection string points at the HTTP interface. With `ClickHouse.Driver`, keep the module's own wait strategy:
`UntilDatabaseIsAvailable` does not wait, because the driver opens a connection without calling the server. Version
1.7.0 of the driver also needs a newer server than 23.6.

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
