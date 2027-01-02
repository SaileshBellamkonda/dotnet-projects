# GoldBull.Workflow.Steps.Connections

Tests a named connection to an external service from a workflow. The connections are the ones of `GoldBull.Connections`.

```csharp
services.AddConnections(configuration);
services.AddWorkflowWorker(builder => builder.AddConnectionSteps().AddConnectionTestWorkflow());
```

The step `Connections/Test` takes the name of a connection and returns whether it passed, the class of the status, the
time it took and a reason code. It asks the tester of the connection's type once. `GoldBull.Connections` has the tester
of the `http` type; another type needs an `IConnectionTester` of its own.

A connection is tested only when it admits `Connections/Test`. One with `AllowedSteps` has to match that name, and one
whose type a step library guards has to list it. The workflow `Connections/TestWorkflow` runs the step, so whoever may
start workflows may then test every connection that admits it.

Declaring connections, and the limits of what protects them, are in the
[connections guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/connections.html).

## Wait for an Azure operation

```csharp
services.AddWorkflowWorker(builder => builder.AddAzureOperationSteps().AddAzureOperationWorkflow());
```

The workflow `Connections/AwaitAzureOperation` waits on durable timers for a long running Azure Resource Manager
operation, from the `Azure-AsyncOperation` or `Location` header of the answer that started it. The connection has to
list `Connections/GetAzureOperation` in `AllowedSteps` and set `Limits:AllowedPathPrefixes`. The body of the last
answer is returned, and so kept in history, only with `IncludeBody`. The
[cloud sign-in guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/cloud-sign-in.html) describes it.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Connections
```
