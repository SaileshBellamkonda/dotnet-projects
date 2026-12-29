# GoldBull.Berth.Modules.MariaDb

A throwaway MariaDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the MariaDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MariaDbContainer mariaDb = new MariaDbBuilder("mariadb:10.10.7@sha256:334b315c10e5d0db1dc2305bfa27f7760335272a157364158dc30b10b70dfa9b").Build();

await mariaDb.StartAsync(cancellationToken);

string connectionString = mariaDb.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
