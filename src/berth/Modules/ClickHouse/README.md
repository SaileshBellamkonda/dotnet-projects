# GoldBull.Berth.Modules.ClickHouse

A throwaway ClickHouse database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the ClickHouse module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ClickHouseContainer clickHouse = new ClickHouseBuilder("clickhouse/clickhouse-server:23.6.3").Build();

await clickHouse.StartAsync(cancellationToken);

string connectionString = clickHouse.GetConnectionString();
```

The connection string points at the HTTP interface. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
