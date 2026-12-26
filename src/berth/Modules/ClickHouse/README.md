# GoldBull.Berth.Modules.ClickHouse

A throwaway ClickHouse database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the ClickHouse module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ClickHouseContainer clickHouse = new ClickHouseBuilder("clickhouse/clickhouse-server:23.6.3").Build();

await clickHouse.StartAsync(cancellationToken);

string connectionString = clickHouse.GetConnectionString();
```

The connection string points at the HTTP interface. A container engine with the `docker` command line has to be
installed.
