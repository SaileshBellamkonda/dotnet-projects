# GoldBull.NetTiller.Workflow.Steps

The implementation of the NetTiller workflow steps: send commands, test and detect devices, read, send, save and commit
configuration, and transfer files. Use them in the NetTiller workflows or in workflows of your own.

## Install

```shell
dotnet add package GoldBull.NetTiller.Workflow.Steps
```

## Usage

```csharp
services.AddNetTiller(configure: null)
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddCiscoIosTemplates());

services.AddWorkflowWorker(worker =>
    worker.AddNetTillerSteps(configurationSectionName: "NetTiller", validateOptionsOnStart: true));
```

Name the `configurationSectionName` argument. A single string, `AddNetTillerSteps("NetTiller")`, is read as a service key.

This binds `NetTillerOptions` from the section and `NetTillerStepOptions` (timeouts and size limits) from
`NetTiller:Steps`. A host that runs start-up validation does not start unless it has a driver other than `generic` and
an output parser or template engine.

## You also need

- `GoldBull.NetTiller.Core`, `GoldBull.NetTiller.Workflow.Abstractions` and `GoldBull.Workflow` (installed as
  dependencies).
- A protocol package and driver packages.
- A template engine (`GoldBull.NetTiller.Templates.TextExtract`, installed as a dependency) with template packs, or an
  output parser of your own.
- A workflow store, for example `GoldBull.Workflow.Store.PostgreSQL`.

## Documentation

[Workflow steps guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/11-workflow-steps.md)
