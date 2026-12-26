# GoldBull.Berth.Modules.Weaviate

A throwaway Weaviate vector database for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the Weaviate module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
WeaviateContainer weaviate = new WeaviateBuilder("semitechnologies/weaviate:1.26.14").Build();

await weaviate.StartAsync(cancellationToken);

string baseAddress = weaviate.GetBaseAddress();
```

Anonymous access is turned on, so use the server for tests only. The gRPC interface listens on
`WeaviateBuilder.WeaviateGrpcPort`. A container engine with the `docker` command line has to be installed.
