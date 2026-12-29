# GoldBull.Berth.Modules.Cassandra

A throwaway Apache Cassandra container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Cassandra module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
CassandraContainer cassandra = new CassandraBuilder("cassandra:5.0.6").Build();

await cassandra.StartAsync(cancellationToken);

string connectionString = cassandra.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no Cassandra software. Apache Cassandra is licensed under the Apache License, Version 2.0; its
`LICENSE` file names the parts it includes and their licenses. The image you name also holds a Java runtime and the
software of its base system, under licenses of their own.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
