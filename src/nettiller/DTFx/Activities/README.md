# GoldBull.NetTiller.DTFx.Activities

The implementation of the NetTiller Durable Task activities: send commands, test and detect devices, read, send, save
and commit configuration, and transfer files. Schedule them from the NetTiller orchestrations or your own.

## Install

```shell
dotnet add package GoldBull.NetTiller.DTFx.Activities
```

## Usage

```csharp
services.AddNetTiller(configure: null)
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddCiscoIosTemplates());

services.AddDurableTaskWorker(worker =>
    worker.AddNetTillerActivities(configurationSectionName: "NetTiller", validateOptionsOnStart: true));
```

Name the `configurationSectionName` argument. A single string, `AddNetTillerActivities("NetTiller")`, is read as a
service key.

This binds `NetTillerOptions` from the section and `NetTillerActivityOptions` from `NetTiller:Activities`. A host that
runs start-up validation does not start unless it has a driver other than `generic` and an output parser or template
engine.

## You also need

- `GoldBull.NetTiller.Core`, `GoldBull.NetTiller.DTFx.Abstractions` and `GoldBull.DTFx.Core` (installed as
  dependencies).
- A protocol package and driver packages.
- A template engine (`GoldBull.NetTiller.Templates.TextExtract`, installed as a dependency) with template packs, or an
  output parser of your own.
- A Durable Task storage provider.

## Documentation

[Durable Task activities guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/durable-task/activities.md)
