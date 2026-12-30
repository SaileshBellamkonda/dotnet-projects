# GoldBull.Berth.Modules.Milvus

A throwaway Milvus vector database for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Milvus module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MilvusContainer milvus = new MilvusBuilder("milvusdb/milvus:v2.3.10@sha256:cf484d4ed5a29d4f33664152a0793aeff6b19a03da8f7ce07a9a4834ce2ed2dd").Build();

await milvus.StartAsync(cancellationToken);

Uri endpoint = milvus.GetEndpoint();
```

The server runs standalone with an embedded etcd; `WithEtcdEndpoint` makes it use an external one. It has no
authentication. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
