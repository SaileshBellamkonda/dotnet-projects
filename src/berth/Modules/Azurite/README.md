# GoldBull.Berth.Modules.Azurite

A throwaway Azurite storage emulator for tests: Azure Blob, Queue and Table Storage. The package is built on
`GoldBull.Berth` and is based on a modified copy of the Azurite module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
AzuriteContainer azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.36.0").Build();

await azurite.StartAsync(cancellationToken);

string connectionString = azurite.GetConnectionString();
```

The emulator uses the account name and key that Azurite publishes for development, so they are no secret. `WithSsl`
serves the endpoints over TLS with a certificate and key of your own. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
