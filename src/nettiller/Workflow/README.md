# GoldBull.NetTiller.Workflow

Ready-made durable workflows for network devices: run commands on one device or a fleet, wait until a device is
reachable, back up configuration (once, across a fleet or on a schedule), push configuration with a guard, verification
and rollback (one device or rolling across a fleet), and diagnose and repair a down port.

## Install

```shell
dotnet add package GoldBull.NetTiller.Workflow
```

## Usage

Register the workflows and the steps they call on a worker:

```csharp
services.AddNetTiller(configure: null)
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddCiscoIosTemplates());

services.AddWorkflowWorker(worker =>
{
    worker.AddNetTillerWorkflows();
    worker.AddNetTillerSteps(configurationSectionName: "NetTiller", validateOptionsOnStart: true);
});
```

Names and versions are the `WORKFLOW_*` constants of `NetTillerWorkflowConstants`.

## You also need

- `GoldBull.NetTiller.Workflow.Abstractions` and `GoldBull.Workflow` (installed as dependencies).
- `GoldBull.NetTiller.Workflow.Steps` (`AddNetTillerSteps`), or your own implementation of the step interfaces.
- A workflow store, for example `GoldBull.Workflow.Store.PostgreSQL`.
- A protocol package, driver packages and `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Workflows guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/12a-catalogue-replay-and-push-flow.html)
