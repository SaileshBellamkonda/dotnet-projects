# GoldBull.Berth.Modules.CouchDb

A throwaway Apache CouchDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the CouchDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
CouchDbContainer couchDb = new CouchDbBuilder("couchdb:3.3.3").Build();

await couchDb.StartAsync(cancellationToken);

string connectionString = couchDb.GetConnectionString();
```

A container engine with the `docker` command line has to be installed.

## License of the server

The package contains no CouchDB software. Apache CouchDB is licensed under the Apache License, Version 2.0; its
`LICENSE` file names further licenses of parts it includes, among them the Erlang Public License. The image you name
also holds the software of its base system, under licenses of their own.
