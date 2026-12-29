# GoldBull.Berth.Modules.QuestDb

A throwaway QuestDB database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the QuestDB module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
QuestDbContainer questDb = new QuestDbBuilder("questdb/questdb:10.0.1").Build();

await questDb.StartAsync(cancellationToken);

string connectionString = questDb.GetConnectionString();
string httpAddress = questDb.GetBaseAddress();
string influxLineAddress = questDb.GetIlpAddress();
```

The connection string uses the PostgreSQL wire protocol. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
