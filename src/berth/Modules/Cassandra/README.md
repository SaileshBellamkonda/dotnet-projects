# GoldBull.Berth.Modules.Cassandra

A throwaway Apache Cassandra container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Cassandra module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
CassandraContainer cassandra = new CassandraBuilder("cassandra:5.0.6").Build();

await cassandra.StartAsync(cancellationToken);

string connectionString = cassandra.GetConnectionString();
```

A container engine with the `docker` command line has to be installed.

## License of the server

The package contains no Cassandra software. Apache Cassandra is licensed under the Apache License, Version 2.0; its
`LICENSE` file names the parts it includes and their licenses. The image you name also holds a Java runtime and the
software of its base system, under licenses of their own.
