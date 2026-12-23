# GoldBull.Workflow.Store.InMemory

A workflow store that keeps its data in the memory of the process. Use it for demos, tests and local development that
should run without a database. All data is lost when the process ends, and processes do not share it, so it is not a
store for production.

## Install

```bash
dotnet add package GoldBull.Workflow.Store.InMemory
```

## Registration

```csharp
using GoldBull.Workflow.Store;

builder.Services.AddInMemoryWorkflowStore(options => options.HubName = "default");
```

A task hub keeps one set of workflows apart from another. A client and a worker that use the same hub have to run in the
same process. For several hubs, pass `serviceKey`.

## Works with

- `GoldBull.Workflow`: the worker and client that use the store.

## Documentation

[Workflow store and observability](https://saileshbellamkonda.github.io/dotnet-projects/workflow/store-and-observability.html)
