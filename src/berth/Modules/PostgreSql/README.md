# GoldBull.Berth.Modules.PostgreSql

A throwaway PostgreSQL container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the PostgreSql module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:15.17").Build();

await postgres.StartAsync(cancellationToken);

string connectionString = postgres.GetConnectionString();
```

A container engine with the `docker` command line has to be installed.
