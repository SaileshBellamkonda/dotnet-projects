# GoldBull.Workflow.Api.Client

A typed .NET client for the GoldBull workflow REST API, built on Refit. Use it from an application that starts, watches
or controls workflows on a remote server. It does not depend on the engine.

## Install

```bash
dotnet add package GoldBull.Workflow.Api.Client
```

## Usage

```csharp
using System.Text.Json;
using GoldBull.Workflow.Api.Client;
using Refit;

builder.Services.AddTransient<MyCredentialHandler>();
builder.Services
    .AddWorkflowApiClient(new Uri("https://workflow-api.example.com"))
    .AddHttpMessageHandler<MyCredentialHandler>(); // your DelegatingHandler that adds the bearer token or API key

// In a service that receives IWorkflowApiClient as "client":
ApiResponse<StartWorkflowResponse> started = await client.StartWorkflowAsync("default", new StartWorkflowRequest
{
    Name = "OrderWorkflow",
    Version = "V1",
    InstanceId = "order-42",
    Input = JsonSerializer.SerializeToElement(new { orderId = 42 }),
});

ApiResponse<WorkflowInstanceResponse> current = await client.GetWorkflowAsync("default", "order-42");
if (current.IsSuccessStatusCode)
{
    Console.WriteLine(current.Content!.Status);
}
```

- No authentication is added for you.
- Methods return `ApiResponse<T>`: check the status code. A server that lacks a capability answers `501`.
- A call times out after 30 seconds by default (`WorkflowApiClientOptions.RequestTimeout`).
- `AddWorkflowAdminApiClient`, `AddWorkflowApprovalApiClient`, `AddWorkflowScheduleApiClient` and
  `AddWorkflowLimitApiClient` register the clients for the admin, approval, schedule and limit routes.
- The routes are fixed at `/v1/api/...`, so the server must keep the default route prefix.

## Works with

A server built with `GoldBull.Workflow.Api`.

## Documentation

[REST API and clients: the Refit client](https://saileshbellamkonda.github.io/dotnet-projects/workflow/rest-api-and-clients-hosting-and-the-refit-client.html#6-the-refit-client)
