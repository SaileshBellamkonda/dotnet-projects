# GoldBull.Workflow.Steps.ServiceBus

Sends to an Azure Service Bus queue or topic as the workflow step `ServiceBus/Send`, and turns the messages of a queue or
subscription into workflow starts and events. Connections of type `servicebus` hold the connection string or the
namespace of a Service Bus.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.ServiceBus
```

## Usage

```csharp
using GoldBull.Workflow.Steps.ServiceBus;

builder.Services.AddConnections(builder.Configuration);

// The step: every destination has to be listed.
builder.Services.AddWorkflowWorker(worker => worker.AddServiceBusSteps());
builder.Services.Configure<ServiceBusStepOptions>(options => options.AllowedDestinations.Add("orders-done"));

// The consumer: the queue has to exist and must not require sessions.
builder.Services.AddWorkflowClient();
builder.Services.AddServiceBusWorkflowConsumer("orders", options =>
{
    options.Connection = "orders-bus";
    options.Queue = "orders-in";
    options.Trigger.WorkflowName = "Orders/Process";
    options.Trigger.MessageKeyExpression = "body.orderId";
});
```

The host also registers the connection services with `AddConnections`; it fails at start without them. The consumer
needs a workflow store and the workflow client.

Delivery is at least once. The [messaging guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/messaging.html)
describes the connection, the message key, dead letters, lock renewal during an outage and the other limits.

## Connection

```json
{
  "Connections": {
    "orders-bus": {
      "Type": "servicebus",
      "ConnectionString": "secret:env:SERVICEBUS_CONNECTION_STRING"
    }
  }
}
```

A connection has either `ConnectionString` or `Namespace`; with `Namespace` the host registers a `TokenCredential` as a
keyed service under the name of the connection. The Service Bus emulator uses no TLS, so it needs
`ServiceBusStepOptions.AllowPlaintext`; it is licensed for development and test use only.
