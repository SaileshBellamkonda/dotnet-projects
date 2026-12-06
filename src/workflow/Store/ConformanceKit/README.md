# GoldBull.Workflow.Store.ConformanceKit

xUnit suites that check that your own workflow store behaves as the engine expects: claiming and leases, atomic
checkpoints, timers, message order, entities, approvals and more. It also has a suite for approval gates, and in-memory
approval doubles.

## Install

Add it to an xUnit v3 test project:

```bash
dotnet add package GoldBull.Workflow.Store.ConformanceKit
```

## Usage

Tell the suite how to create your store, then derive from the suite:

```csharp
using GoldBull.Workflow.Store;
using GoldBull.Workflow.Store.Conformance;

public sealed class MyStoreFactory : IWorkflowStoreFactory
{
    // Short enough for a test to wait past it, long enough to renew in time.
    public TimeSpan LeaseDuration => TimeSpan.FromSeconds(2);

    public Task<IWorkflowStore> CreateStoreAsync(string hubName, CancellationToken cancellationToken = default)
        => Task.FromResult<IWorkflowStore>(new MyStore(hubName, LeaseDuration));
}

public sealed class MyStoreConformance() : WorkflowStoreConformanceTests(new MyStoreFactory());
```

`MyStore` is your implementation. The store must use the lease duration the factory reports, and each hub name must give
an isolated task hub.

Other suites:

- `WorkflowStateStoreConformanceTests`, with `IWorkflowStateStoreFactory`, for the read side.
- `WorkflowApprovalGateConformanceTests`, for an `IWorkflowApprovalGate`.

`InMemoryWorkflowApprovalStore` and `InMemoryWorkflowApprovalGate` are in the same namespace.

## Works with

- `GoldBull.Workflow.Abstractions`: the store contract (installed with this package).
- `xunit.v3` and a test runner, which you add.

## Documentation

[Store and observability](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/workflow/store-and-observability.md)
