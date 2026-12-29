# GoldBull.Berth.Modules.FirebirdSql

A throwaway Firebird database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Firebird module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
FirebirdSqlContainer firebird = new FirebirdSqlBuilder("jacobalberty/firebird:v4.0.2@sha256:aebff0bb0b7833d38608c707b8d183356e811b864b790e88232c10159d8c5b81").Build();

await firebird.StartAsync(cancellationToken);

string connectionString = firebird.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html). The
module is made for the `jacobalberty/firebird` images.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
