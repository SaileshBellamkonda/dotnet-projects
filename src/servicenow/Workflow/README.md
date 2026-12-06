# GoldBull.ServiceNow.Workflow

Adds ServiceNow to the GoldBull Workflow engine: steps for the Table and Import Set APIs, and a ready-made workflow
that finds duplicate tickets in assignment groups and, unless it is a dry run, resolves them.

## Install

```bash
dotnet add package GoldBull.ServiceNow.Workflow
```

## Usage

```csharp
using GoldBull.Http;
using GoldBull.ServiceNow.Workflow;
using GoldBull.Workflow;
using Microsoft.Extensions.DependencyInjection;

// The steps use the HttpClient named "ServiceNow"; give it your instance address and authentication.
services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com/"))
    .AddOAuth2TokenHandler("ServiceNow:OAuth2");

services.AddWorkflowWorker(worker =>
{
    worker.AddITSMServiceNowTableApiSteps();     // IServiceNowTableApiSteps
    worker.AddITSMTicketDedupWorkflow();         // the workflow ITSM/Ticket/Dedup V1
    worker.AddITSMServiceNowTicketDedupSteps();  // the steps it calls
});
```

Inside a workflow of your own:

```csharp
IServiceNowTableApiSteps snow = context.CreateClient<IServiceNowTableApiSteps>();
StepResponse<Dictionary<string, object>> incident =
    await snow.CreateV2Async<Dictionary<string, object>, Dictionary<string, object>>(
        "incident",
        new Dictionary<string, object> { ["short_description"] = "Order fulfillment failed" });
```

`AddITSMServiceNowImportApiSteps` registers the Import Set steps. Pass a `serviceKey` to a registration to work with
several ServiceNow instances from one worker.

## What you also need

- A ServiceNow instance and credentials for its REST API.
- A workflow store, such as `GoldBull.Workflow.Store.PostgreSQL` or `GoldBull.Workflow.Store.Http`.
- `GoldBull.Workflow`, `GoldBull.ServiceNow.Workflow.Abstractions` and `GoldBull.ServiceNow.Api.Client` are installed
  with this package.

## Documentation

- [Ticket dedup guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/itsm-ticket-dedup.md)
- [Step libraries](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/workflow/step-libraries.md)
