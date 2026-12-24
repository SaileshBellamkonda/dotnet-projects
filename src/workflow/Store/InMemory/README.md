# GoldBull.Workflow.Store.InMemory

A workflow store that keeps its data in the memory of the process. Use it for demos, tests and local development that
should run without a database. It keeps everything in process memory only: all data is lost when the process ends, and
only one process can use it. It is not for production.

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

## Good to know

- The store is disposed asynchronously: a synchronous `Dispose` of the service provider throws once the store has been
  resolved. Use `DisposeAsync`.
- A claim delivers every due message; it is not bounded to 100.
- Ids and workflow names are compared ordinally, so they are case-sensitive.

## Works with

- `GoldBull.Workflow`: the worker and client that use the store.

## Documentation

[The in-memory store](https://saileshbellamkonda.github.io/dotnet-projects/workflow/store-and-observability.html#9-the-in-memory-store)
