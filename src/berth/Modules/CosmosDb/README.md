# GoldBull.Berth.Modules.CosmosDb

A throwaway Azure Cosmos DB emulator for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the Cosmos DB module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the emulator image is Microsoft software under Microsoft's licence terms, not open source. The module sets no
option that accepts them: using the image is using the emulator under those terms, so read them before you use it.

```csharp
// Release EN20261202.
CosmosDbContainer cosmosDb = new CosmosDbBuilder("mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-preview@sha256:84c17aaea89478e4bad9a6136ef3980952c4e19d482d82306c8d756127082c37").Build();

await cosmosDb.StartAsync(cancellationToken);

CosmosClientOptions options = new()
{
    ConnectionMode = ConnectionMode.Gateway,
    HttpClientFactory = () => cosmosDb.HttpClient,
};
using CosmosClient client = new(cosmosDb.GetConnectionString(), options);
```

The client has to run in gateway mode and to use the `HttpClient` or `HttpMessageHandler` of the container, which send
its requests to the mapped port. The image is about 0.4 GB to download. The account key is the one that Microsoft
publishes for the emulator, so it is no secret. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
