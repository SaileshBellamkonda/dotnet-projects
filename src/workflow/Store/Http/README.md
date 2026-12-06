# GoldBull.Workflow.Store.Http

A workflow store that talks to a remote `GoldBull.Workflow.Api` server instead of a database. Use it for a worker that
cannot, or should not, connect to PostgreSQL directly.

## Install

```bash
dotnet add package GoldBull.Workflow.Store.Http
```

## Registration

```csharp
using System.Net.Http.Headers;
using GoldBull.Workflow.Store;

builder.Services.AddHttpWorkflowStore(
    options =>
    {
        options.BaseAddress = new Uri("https://workflow-api.example.com");
        options.HubName = "default";
        options.ApiKey = builder.Configuration["Workflow:ApiKey"]!;
    },
    configureClient: client => client.DefaultRequestHeaders.Authorization =
        new AuthenticationHeaderValue("Bearer", builder.Configuration["Workflow:AdminToken"]));
```

- The API key is sent as `X-API-Key` and needs the `workflow.store` scope.
- A worker creates its task hub at startup. That call goes to the admin API, which accepts only a bearer token, so
  attach one with `configureClient`.
- The server must map the store plane (`MapWorkflowStoreApi`), and the admin plane (`MapWorkflowAdminApi`) for hub
  creation.
- Entity operations, insights and store maintenance are not carried over HTTP by this store.
- Treat a store key as fully trusted: its holder can write any history.

## Works with

- `GoldBull.Workflow`: the worker and client that use the store.
- A server built with `GoldBull.Workflow.Api`.

## Documentation

[Store and observability: the HTTP store provider](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/workflow/store-and-observability.md#7-the-http-store-provider)
