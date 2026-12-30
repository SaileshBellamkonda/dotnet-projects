# GoldBull.Berth.Modules.CouchDb

A throwaway Apache CouchDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the CouchDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
CouchDbContainer couchDb = new CouchDbBuilder("couchdb:3.3.3@sha256:307a3f5276f64c0db28f226b7b5c180b8f2c851afa681cfb4fbb1b1fe7fd5587").Build();

await couchDb.StartAsync(cancellationToken);

string connectionString = couchDb.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no CouchDB software. Apache CouchDB is licensed under the Apache License, Version 2.0; its
`LICENSE` file names further licenses of parts it includes, among them the Erlang Public License. The image you name
also holds the software of its base system, under licenses of their own.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
