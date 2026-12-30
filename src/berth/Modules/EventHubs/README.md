# GoldBull.Berth.Modules.EventHubs

A throwaway Azure Event Hubs emulator for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the EventHubs module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the emulator image is Microsoft software under the Microsoft Software License Terms, not open source, for
development and test only:
[license terms](https://github.com/Azure/azure-event-hubs-emulator-installer/blob/main/EMULATOR_EULA.md). **You accept
them with `WithAcceptLicenseAgreement(true)`**; without it `Build` throws. The terms say that the software may interact
with Microsoft products that collect data and send it to Microsoft.

```csharp
EventHubsServiceConfiguration configuration = EventHubsServiceConfiguration.Create()
    .WithEntity("eh-1", 2, "cg-1");

// Version 1.0.0, published on 2026-06-30.
EventHubsContainer eventHubs = new EventHubsBuilder("mcr.microsoft.com/azure-messaging/eventhubs-emulator:latest@sha256:be413f0d59541621879e6d197d73f64f3b3ac5fa45861641fdc1430252b8b44b")
    .WithAcceptLicenseAgreement(true)
    .WithConfigurationBuilder(configuration)
    .Build();

await eventHubs.StartAsync(cancellationToken);

string connectionString = eventHubs.GetConnectionString();
```

The emulator needs Azurite. Unless you pass your own with `WithAzuriteContainer`, `Build` also creates a network and an
Azurite container (`mcr.microsoft.com/azure-storage/azurite:3.28.0`). The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
