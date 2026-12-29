# GoldBull.Berth.Modules.MongoDb

A throwaway MongoDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the MongoDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MongoDbContainer mongo = new MongoDbBuilder("mongo:6.0.27@sha256:03cda579c8caad6573cb98c2b3d5ff5ead452a6450561129b89595b4b9c18de2").Build();

await mongo.StartAsync(cancellationToken);

string connectionString = mongo.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no MongoDB software. The container images you name are licensed by their publishers: MongoDB
Community Server is under the Server Side Public License (SSPL), version 1, which is not an open source license approved
by the Open Source Initiative and sets conditions on offering the server as a service. Check that it permits your use.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
