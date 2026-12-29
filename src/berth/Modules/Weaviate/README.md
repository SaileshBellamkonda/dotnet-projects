# GoldBull.Berth.Modules.Weaviate

A throwaway Weaviate vector database for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the Weaviate module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
WeaviateContainer weaviate = new WeaviateBuilder("semitechnologies/weaviate:1.26.14@sha256:be4afbbbb56bd35457076c5c01a5eb5d0aa544563706bd5477d4bfa68cc03a5c").Build();

await weaviate.StartAsync(cancellationToken);

string baseAddress = weaviate.GetBaseAddress();
```

Anonymous access is turned on, so use the server for tests only. The gRPC interface listens on
`WeaviateBuilder.WEAVIATE_GRPC_PORT`. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
