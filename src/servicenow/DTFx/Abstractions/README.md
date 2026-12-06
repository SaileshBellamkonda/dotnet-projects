# GoldBull.ServiceNow.DTFx.Abstractions

The contracts for ServiceNow work on the Durable Task Framework. Reference it to write orchestrations that call the
ServiceNow activities, or to implement ticket deduplication for another ITSM product, without depending on the
implementation.

## Install

```bash
dotnet add package GoldBull.ServiceNow.DTFx.Abstractions
```

## Usage

Inside an orchestration, call an activity through its interface:

```csharp
using GoldBull.DTFx.Core;
using GoldBull.ServiceNow.Api.Client;
using GoldBull.ServiceNow.DTFx;

IServiceNowTableApiActivities tables = context.CreateClient<IServiceNowTableApiActivities>();
var response = await tables.GetV2Async<Dictionary<string, string>>(
        "incident",
        new ServiceNowParmsExtended("active=true"))
    .ConfigureAwait(true);
```

The worker that runs the activity needs the `GoldBull.ServiceNow.DTFx` package.

## What is there

- `IServiceNowTableApiActivities` and `IServiceNowImportApiActivities`.
- `ITicketDedupActivities`, with `TicketDedupActivitiesBase` for an adapter to another product.
- The ticket-dedup input, request and result types (`TicketDedupInputV1`, `TicketDedupResultV1` and others),
  `TicketDedupValidation` and `TicketComparisonRules`.
- `ServiceNowDTFxConstants`: the names and versions of the activities and the orchestration.

All namespaces are `GoldBull.ServiceNow.DTFx`.

## What you also need

`GoldBull.DTFx.Core`, `GoldBull.ServiceNow.Api.Client` and `GoldBull.Json` are installed with this package. The rules run on the JSON Logic engine of `GoldBull.Json`; register your own operators with `AddJsonLogicOperator` ([JSON guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/json.md)).

## Documentation

[Ticket dedup guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/itsm-ticket-dedup.md)
