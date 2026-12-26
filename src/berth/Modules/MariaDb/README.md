# GoldBull.Berth.Modules.MariaDb

A throwaway MariaDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the MariaDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MariaDbContainer mariaDb = new MariaDbBuilder("mariadb:10.10.7").Build();

await mariaDb.StartAsync(cancellationToken);

string connectionString = mariaDb.GetConnectionString();
```

A container engine with the `docker` command line has to be installed.
