# GoldBull.NetTiller.DTFx

Durable orchestrations for network devices on the Durable Task Framework: run commands on one device or a fleet, wait
until a device is reachable, back up configuration (once, across a fleet or on a schedule), push configuration with a
guard, verification and rollback (one device or rolling across a fleet), and diagnose and repair a down port.

## Install

```shell
dotnet add package GoldBull.NetTiller.DTFx
```

## Usage

```csharp
services.AddNetTiller(configure: null)
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddCiscoIosTemplates());

services.AddDurableTaskWorker(worker =>
{
    worker.AddNetTillerOrchestrations();
    worker.AddNetTillerActivities(configurationSectionName: "NetTiller", validateOptionsOnStart: true);
});
```

Names and versions are the `ORCH_*` constants of `NetTillerDTFxConstants`.

## You also need

- `GoldBull.NetTiller.DTFx.Abstractions` and `GoldBull.DTFx.Core` (installed as dependencies).
- `GoldBull.NetTiller.DTFx.Activities` (`AddNetTillerActivities`), or your own implementation of the activity interfaces.
- A Durable Task storage provider.
- A protocol package, driver packages and `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Durable Task orchestrations guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/durable-task/orchestrations.md)
