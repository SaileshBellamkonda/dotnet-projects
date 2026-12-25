# GoldBull.Workflow.Steps.Connections

Tests a named connection to an external service from a workflow. The connections are the ones of `GoldBull.Connections`.

The package is under construction: the step and the workflow are registered and do nothing yet.

```csharp
services.AddConnections(configuration);
services.AddWorkflowWorker(builder => builder.AddConnectionSteps().AddConnectionTestWorkflow());
```

The step `Connections/Test` takes the name of a connection and returns whether it passed, the class of the status, the
time it took and a reason code. The workflow `Connections/TestWorkflow` runs that step, so whoever may start workflows
may then test any connection that lists no `AllowedSteps`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Connections
```
