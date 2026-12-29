# GoldBull.Workflow.Abstractions

The contracts between the GoldBull workflow engine and its storage. Reference it to write your own storage backend, a
custom payload serializer or an approval gate. An application that only runs workflows gets it through
`GoldBull.Workflow` and does not need to add it.

## Install

```bash
dotnet add package GoldBull.Workflow.Abstractions
```

## What is in it

| Namespace | Main types |
|---|---|
| `GoldBull.Workflow` | `WorkflowSnapshot`, `WorkflowStatus`, `WorkflowInstanceId`, `IWorkflowApprovalGate`, `IWorkflowChatMessageStore`, `WorkflowChatCardValue`, `WorkflowSlackCardIds`, `WorkflowTeamsCardIds`, `WorkflowFailureProperties`, `WorkflowInfrastructureMeter` |
| `GoldBull.Workflow.Store` | `IWorkflowStore` and its optional facets, such as `IWorkflowEntityStore`, `IWorkflowApprovalStore` and `IWorkflowLogStore` |
| `GoldBull.Workflow.History` | The history event records, such as `ExecutionStartedRecord` and `StepCompletedRecord` |
| `GoldBull.Workflow.Serializing` | `IPayloadSerializer`, `JsonPayloadSerializer`, `WorkflowJson` |
| `GoldBull.Workflow.ApiKeys` | `IWorkflowApiKeyStore` |
| `GoldBull.Workflow.Store.Exceptions` | The exceptions a store throws, such as `LeaseLostException` |

A store implements `IWorkflowStore`. The facets are optional: a store that does not offer entities or approvals
does not implement those interfaces.

The package has no package or project dependencies of its own. It is not marked as compatible with native AOT or
trimming, because it serializes by reflection.

## Works with

- `GoldBull.Workflow`: the engine.
- `GoldBull.Workflow.Store.PostgreSQL` and `GoldBull.Workflow.Store.Http`: ready-made stores.
- `GoldBull.Workflow.Store.InMemory`: a store in process memory, for demos and tests.
- `GoldBull.Workflow.Store.ConformanceKit`: xUnit suites that check your own store.

## Documentation

[Store and observability](https://saileshbellamkonda.github.io/dotnet-projects/workflow/store-and-observability.html)
