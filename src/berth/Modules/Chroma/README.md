# GoldBull.Berth.Modules.Chroma

A throwaway Chroma vector database for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Chroma module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ChromaContainer chroma = new ChromaBuilder("chromadb/chroma:1.5.9@sha256:1e0b73a187a28757c572acba508c46f48c9e8b0acaf5c20e6d95cdedce1acdf6").Build();

await chroma.StartAsync(cancellationToken);

string baseAddress = chroma.GetBaseAddress();
```

The server has no authentication. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
