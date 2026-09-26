# GoldBull.NetTiller.Workflow.Abstractions

The contracts of the NetTiller workflows: the step interfaces, the inputs and results of the device, fleet, backup, push
and port-down workflows, and their names and versions. Reference it from an application that starts these workflows or
reads their results, without referencing their implementation.

## Install

```shell
dotnet add package GoldBull.NetTiller.Workflow.Abstractions
```

## Usage

Start a workflow from a client (`IWorkflowClient client`):

```csharp
DeviceTargetV2 target = new("core-sw1", "core-sw1.example.net", DeviceType: "cisco_ios");
DeviceRunInputV2 input = new(target, new CommandRunSpecV2(["show version"]) { Intent = DeviceCommandIntent.ReadOnly });

await client.StartWorkflowAsync(
    NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME,
    NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_VERSION,
    input,
    cancellationToken);
```

Inputs carry no credentials: those are configured on the worker that runs the steps.

The step interfaces are `INetTillerCommandSteps`, `INetTillerConfigSteps` and `INetTillerFileSteps`. The namespace is
`GoldBull.NetTiller.Workflow`.

## You also need

- `GoldBull.Workflow` (installed as a dependency).
- On the worker: `GoldBull.NetTiller.Workflow` and `GoldBull.NetTiller.Workflow.Steps`.

## Documentation

[Workflow steps guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/11-workflow-steps.md)
