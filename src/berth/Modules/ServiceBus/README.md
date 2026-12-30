# GoldBull.Berth.Modules.ServiceBus

A throwaway Azure Service Bus emulator for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the ServiceBus module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the emulator image is Microsoft software under the Microsoft Software License Terms, not open source, for
development and test only:
[license terms](https://github.com/Azure/azure-service-bus-emulator-installer/blob/main/EMULATOR_EULA.txt). **You accept
them with `WithAcceptLicenseAgreement(true)`**; without it `Build` throws. The terms say that the software may interact
with Microsoft products that collect data and send it to Microsoft.

**SQL Server licence:** the emulator stores its data in Microsoft SQL Server. Unless you pass your own container with
`WithMsSqlContainer`, `Build` creates one from `mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04` with
`ACCEPT_EULA=Y`, so **it accepts the SQL Server licence terms for you**. Read the terms of that image, and use the module
only if you accept them.

```csharp
// Version 1.0.0, published on 2026-07-01.
ServiceBusContainer serviceBus = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest@sha256:5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3")
    .WithAcceptLicenseAgreement(true)
    .Build();

await serviceBus.StartAsync(cancellationToken);

string connectionString = serviceBus.GetConnectionString();
```

`GetHttpConnectionString` returns the connection string for the `ServiceBusAdministrationClient`, and `WithConfig` takes
your own configuration file. The SQL Server image is large, about 580 MB to download, and runs on x64 only. The package
needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
