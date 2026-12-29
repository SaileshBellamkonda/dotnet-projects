# GoldBull.Berth.Modules.CockroachDb

A throwaway CockroachDB database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the CockroachDB module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the `cockroachdb/cockroach` images are under the licence terms of Cockroach Labs, which differ between
versions and release dates and are not all open source. The module sets no option that accepts them: read the terms of
your image before you use it.

```csharp
CockroachDbContainer cockroachDb = new CockroachDbBuilder("cockroachdb/cockroach:v23.1.30").Build();

await cockroachDb.StartAsync(cancellationToken);

string connectionString = cockroachDb.GetConnectionString();
```

The server runs as a single node without authentication (`--insecure`), so use it for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
