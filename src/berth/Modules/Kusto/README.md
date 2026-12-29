# GoldBull.Berth.Modules.Kusto

A throwaway Kusto emulator (Azure Data Explorer) for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the Kusto module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the emulator image is Microsoft software under the Microsoft Software License Terms, not open source, and
**the module accepts those terms for you**: it starts the container with `ACCEPT_EULA=Y`. Read them before you use it.
Microsoft offers the emulator for development and test, not for production or benchmarks.

```csharp
KustoContainer kusto = new KustoBuilder("mcr.microsoft.com/azuredataexplorer/kustainer-linux:latest").Build();

await kusto.StartAsync(cancellationToken);

string connectionString = kusto.GetConnectionString();
```

The image is large, about 1.2 GB to download, and Microsoft's own example gives the container 4 GB of memory. It runs on
x64 only. The emulator has no authentication. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
