# GoldBull.Berth.Modules.Qdrant

A throwaway Qdrant vector database for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Qdrant module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
QdrantContainer qdrant = new QdrantBuilder("qdrant/qdrant:v1.13.4@sha256:318c11b72aaab96b36e9662ad244de3cabd0653a1b942d4e8191f18296c81af0").Build();

await qdrant.StartAsync(cancellationToken);

string httpConnectionString = qdrant.GetHttpConnectionString();
string grpcConnectionString = qdrant.GetGrpcConnectionString();
```

The server has no authentication and no TLS until `WithApiKey` and `WithCertificate` set them. `WithCertificate` takes a
certificate and its private key in PEM format; use one that is made for the test. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
