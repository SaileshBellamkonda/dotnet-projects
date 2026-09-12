# GoldBull.NetTiller.DTFx.Abstractions

The contracts of the NetTiller activities and orchestrations on the Durable Task Framework: the activity interfaces,
their requests and results, orchestration inputs, and the names and versions. Reference it from an application that
starts orchestrations or reads their results.

## Install

```shell
dotnet add package GoldBull.NetTiller.DTFx.Abstractions
```

## Usage

Start an orchestration with the `TaskHubClient client` of your application:

```csharp
DeviceTargetV2 target = new("core-sw1", "core-sw1.example.net", DeviceType: "cisco_ios");
DeviceRunInputV2 input = new(target, new CommandRunSpecV2(["show version"]) { Intent = DeviceCommandIntent.ReadOnly });

await client.CreateOrchestrationInstanceAsync(
    NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME,
    NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION,
    Guid.NewGuid().ToString("N"),
    input);
```

Create the client with `TypelessJsonDataConverter`. Inputs carry no credentials: those are configured on the worker.

The activity interfaces are `INetTillerCommandActivities`, `INetTillerConfigActivities` and `INetTillerFileActivities`.
The namespace is `GoldBull.NetTiller.DTFx`.

## You also need

- `GoldBull.DTFx.Core` (installed as a dependency).
- On the worker: `GoldBull.NetTiller.DTFx` and `GoldBull.NetTiller.DTFx.Activities`.

## Documentation

[Durable Task activities guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/durable-task/activities.md)
