# GoldBull.Berth.Modules.Milvus

A throwaway Milvus vector database for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Milvus module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MilvusContainer milvus = new MilvusBuilder("milvusdb/milvus:v2.3.10").Build();

await milvus.StartAsync(cancellationToken);

Uri endpoint = milvus.GetEndpoint();
```

The server runs standalone with an embedded etcd; `WithEtcdEndpoint` makes it use an external one. It has no
authentication. A container engine with the `docker` command line has to be installed.
