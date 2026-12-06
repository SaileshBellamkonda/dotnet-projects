# GoldBull.Workflow.Ui.Approvals

An approval inbox for Blazor: signed-in users see the approvals their groups can decide, open one, and approve or deny
it. It is an opt-in module added to a host that already has the GoldBull workflow screens.

## Install

```bash
dotnet add package GoldBull.Workflow.Ui.Approvals
```

## Registration

Add it after `AddWorkflowUi`, in the server host and also in the browser project when pages run there:

```csharp
using GoldBull.Workflow.Ui;
using GoldBull.Workflow.Ui.Approvals;

builder.Services.AddWorkflowUi(builder.Configuration);
builder.Services.AddWorkflowApprovalsUi(); // must come after AddWorkflowUi
```

The module adds an "Approvals" navigation entry and the pages under `hubs/{hub}/approvals` of the workflow screens.

## What the API must offer

- The server maps the approval routes with `MapWorkflowApprovalApi()` and registers an `IWorkflowApprovalAuthorizer`
  (`AddWorkflowApprovalClaimAuthorizer` is a ready-made one).
- Reading needs the `workflow.approvals.read` scope; deciding needs `workflow.approvals.decide` and a signed-in user.

A denial requires a reason, which is kept in the instance's history and visible to everyone who may read the instance.

## Works with

- `GoldBull.Workflow.Ui`: the workflow screens, on a GoldBull UI shell host (installed with this package).
- A server built with `GoldBull.Workflow.Api`.

## Documentation

- [Workflow screens: approval inbox](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/ui/workflow-screens.md#approval-inbox-opt-in)
- [UI shell](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/ui/shell.md)
