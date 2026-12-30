# GoldBull.Berth.Modules.Kusto

A throwaway Kusto emulator (Azure Data Explorer) for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the Kusto module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the emulator image is Microsoft software under the
[Azure Data Explorer Emulator license terms](https://aka.ms/adx.emulator.license), not open source, and **the module
accepts those terms for you**: it starts the container with `ACCEPT_EULA=Y`. Read them before you use it. Among them:

- the use is solely for your internal business purposes, and not in a live operating environment;
- **no use for commercial, non-profit or revenue-generating activities**: check that your use is allowed;
- no publishing of benchmark results without Microsoft's written approval.

For this reason this repository builds the tests of this module and does not run them.

```csharp
// The latest tag as published on 2026-12-25.
KustoContainer kusto = new KustoBuilder("mcr.microsoft.com/azuredataexplorer/kustainer-linux:latest@sha256:8ee6cfdc24cc9f247f12018240e71fbac6887514e25933e31485fe703b4e1cfc").Build();

await kusto.StartAsync(cancellationToken);

string connectionString = kusto.GetConnectionString();
```

The image is large, about 1.2 GB to download, and Microsoft's own example gives the container 4 GB of memory. It runs on
x64 only. The emulator has no authentication. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
