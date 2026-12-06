# GoldBull.ServiceNow.DTFx

ServiceNow automation on the Durable Task Framework: ready-made activities for the Table and Import Set APIs, and an
orchestration that finds duplicate tickets in assignment groups and, unless it is a dry run, resolves them.

## Install

```bash
dotnet add package GoldBull.ServiceNow.DTFx
```

## Usage

```csharp
using GoldBull.Http;
using GoldBull.ServiceNow.DTFx;
using Microsoft.Extensions.DependencyInjection;

// The activities use the HttpClient named "ServiceNow"; give it your instance address and authentication.
services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com/"))
    .AddOAuth2TokenHandler("ServiceNow:OAuth2");

services.AddDurableTaskWorker(worker =>
{
    worker.AddITSMServiceNowTableApiActivities();     // IServiceNowTableApiActivities
    worker.AddITSMTicketDedupOrchestration();         // the ticket-dedup orchestration
    worker.AddITSMServiceNowTicketDedupActivities();  // the activities it calls
});
```

`AddITSMServiceNowImportApiActivities` registers the Import Set activities. Pass a `serviceKey` to a registration to
work with several ServiceNow instances from one worker.

Start the dedup orchestration by its name and version (`ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME` and
`ORCH_TICKET_DEDUP_VERSION`) with a `TicketDedupInputV1`. Set `DryRun` first to see what it would resolve.

## What you also need

- A ServiceNow instance and credentials for its REST API.
- An `LLL.DurableTask` backend for the worker.
- `GoldBull.ServiceNow.DTFx.Abstractions`, `GoldBull.ServiceNow.Api.Client` and `GoldBull.DTFx.Core` are installed with
  this package.

## Documentation

- [Ticket dedup guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/itsm-ticket-dedup.md)
  (section 16 covers Durable Task)
- [DTFx overview](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/index.md)
