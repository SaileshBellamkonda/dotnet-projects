# GoldBull.Berth.Modules.PostgreSql

A throwaway PostgreSQL container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the PostgreSql module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:15.17@sha256:f30e3de0ac9cc938dac627ef2231099867c694b5f949fadb924c8c977428c399").Build();

await postgres.StartAsync(cancellationToken);

string connectionString = postgres.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
