# GoldBull.Berth.Modules.MySql

A throwaway MySQL container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the MySql module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MySqlContainer mySql = new MySqlBuilder("mysql:8.0.45").Build();

await mySql.StartAsync(cancellationToken);

string connectionString = mySql.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
