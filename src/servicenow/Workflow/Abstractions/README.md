# GoldBull.ServiceNow.Workflow.Abstractions

The contracts for ServiceNow work on the GoldBull Workflow engine. Reference it to write workflows that call the
ServiceNow steps, or to implement ticket deduplication for another ITSM product, without depending on the
implementation.

## Install

```bash
dotnet add package GoldBull.ServiceNow.Workflow.Abstractions
```

## Usage

Inside a workflow, call a step through its interface:

```csharp
using GoldBull.ServiceNow.Api.Client;
using GoldBull.ServiceNow.Workflow;
using GoldBull.Workflow;

IServiceNowTableApiSteps snow = context.CreateClient<IServiceNowTableApiSteps>();
StepResponse<IEnumerable<Dictionary<string, string>>> incidents = await snow.GetV2Async<Dictionary<string, string>>(
    "incident",
    new ServiceNowParmsExtended("active=true"));
```

The worker that runs the step needs the `GoldBull.ServiceNow.Workflow` package.

## What is there

- `IServiceNowTableApiSteps` and `IServiceNowImportApiSteps`.
- `ITicketDedupSteps`, with `TicketDedupStepsBase` for an adapter to another product.
- The ticket-dedup input, request and result types (`TicketDedupInputV1`, `TicketDedupResultV1` and others),
  `TicketDedupValidation` and `TicketComparisonRules`.
- `ServiceNowWorkflowConstants`: the names and versions of the workflow and its steps.

All namespaces are `GoldBull.ServiceNow.Workflow`.

## What you also need

`GoldBull.Workflow`, `GoldBull.ServiceNow.Api.Client` and `GoldBull.Json` are installed with this package. The rules run on the JSON Logic engine of `GoldBull.Json`; register your own operators with `AddJsonLogicOperator` ([JSON guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/json.md)).

## Documentation

- [Ticket dedup guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/itsm-ticket-dedup.md)
- [Step libraries](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/workflow/step-libraries.md)
