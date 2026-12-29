# GoldBull.Berth.Modules.MongoDbAtlasLocal

A throwaway MongoDB Atlas Local container for tests: a MongoDB server with Atlas Search and Vector Search. The package
is built on `GoldBull.Berth` and is based on a modified copy of the MongoDbAtlasLocal module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MongoDbAtlasLocalContainer mongo = new MongoDbAtlasLocalBuilder("mongodb/mongodb-atlas-local:8.0.32@sha256:1985314b0ded756ba965e0f400d17406b7a89bec659d4763a490f42f006e4fbd").Build();

await mongo.StartAsync(cancellationToken);

string connectionString = mongo.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the image

The package contains no MongoDB software. The container images you name are licensed by their publisher. The search
process of the Atlas Local image, `mongot`, is licensed **only on condition of a purchased MongoDB Atlas subscription**,
for testing and development only, and it may not be redistributed. Do not use the image unless you meet that condition.
The license is the file `/licenses/mongodb/mongot/LICENSE.txt` in the image; the other parts of the image have licenses
of their own.

For that reason this repository builds the tests of this module and does not run them.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
