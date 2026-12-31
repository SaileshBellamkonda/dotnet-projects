# GoldBull.Workflow.Api

A REST API for the GoldBull workflow engine, as a library you add to your own ASP.NET Core host: list, start and control
workflow instances, with JWT bearer or API-key authentication and a scope per operation. Optional route sets serve
remote workers (store plane), hub and key administration (admin plane) and approvals.

## Install

```bash
dotnet add package GoldBull.Workflow.Api
```

## Hosting

The library selects no storage. Register a keyed store and client for each task hub, using the hub's route segment as
the key. This example uses `GoldBull.Workflow.Store.PostgreSQL`:

```csharp
using GoldBull.Workflow;
using GoldBull.Workflow.Api;
using GoldBull.Workflow.Api.Configuration;
using GoldBull.Workflow.Store;
using Npgsql;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

WorkflowApiOptions apiOptions = builder.Configuration
    .GetSection(WorkflowApiOptions.SECTION_NAME)
    .Get<WorkflowApiOptions>() ?? new WorkflowApiOptions();

builder.Services.AddWorkflowApi(apiOptions, builder.Environment);

foreach ((string route, TaskHubOptions hub) in apiOptions.TaskHubs)
{
    builder.Services.AddKeyedSingleton(route, (_, _) => NpgsqlDataSource.Create(hub.ConnectionString));
    builder.Services.AddPostgreSqlWorkflowStore(
        options => options.HubName = hub.HubName ?? route, serviceKey: route, npgsqlDataSourceServiceKey: route);
    builder.Services.AddWorkflowClient(serviceKey: route);
}

WebApplication app = builder.Build();
app.MapWorkflowApi();
app.Run();
```

```json
{
  "WorkflowApi": {
    "TaskHubs": { "default": { "ConnectionString": "Host=localhost;Database=workflow" } },
    "Authentication": { "Authority": "https://issuer.example.com", "Audience": "workflow-api" }
  }
}
```

Routes start at `/v1/api/{taskHub}`. A hub is created in the store when a worker starts against it. Also available:
`MapWorkflowStoreApi`, `MapWorkflowAdminApi`, `MapWorkflowApprovalApi` and `MapWorkflowLimitApi` (step limits and
fairness), each opt-in.

`MapWorkflowWebhookApi` receives webhooks: a verified delivery to a hook of `WorkflowApi:Webhooks` starts a workflow or
raises an event, once. A host with hooks also registers the connection services, which read the secrets.

The fairness key of a start or a schedule comes from a registered `IWorkflowFairnessKeyResolver`, and from the
`fairnessKey` of the body only while `AllowCallerFairnessKey` is on. A webhook takes the `FairnessKey` of its hook.

Failed API keys are throttled: 10 failures per client address and 50 per key prefix in a one-minute window end in
`429 Too Many Requests` with `Retry-After`, even for a valid key. Set it under
`WorkflowApi:Authentication:ApiKeyFailureThrottle`, or switch it off with `Enabled = false`. Behind a reverse proxy call
`UseForwardedHeaders` with the trusted proxies, or every caller shares the proxy's address.

## Works with

- `GoldBull.Workflow` (installed with this package) and a store such as `GoldBull.Workflow.Store.PostgreSQL`.
- `GoldBull.Workflow.Api.Client` for .NET callers.
- An identity provider that issues JWTs, or API keys.

## Documentation

[REST API and clients](https://saileshbellamkonda.github.io/dotnet-projects/workflow/rest-api-and-clients.html),
[Workflow webhooks](https://saileshbellamkonda.github.io/dotnet-projects/workflow/webhooks.html)
