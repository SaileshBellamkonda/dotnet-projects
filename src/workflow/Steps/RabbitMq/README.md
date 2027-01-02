# GoldBull.Workflow.Steps.RabbitMq

Publishes to RabbitMQ with publisher confirms as the workflow step `RabbitMq/Publish`, and turns the messages of a queue
into workflow starts and events. Connections of type `rabbitmq` hold the address and the credentials of a broker.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.RabbitMq
```

## Usage

```csharp
using GoldBull.Workflow.Steps.RabbitMq;

builder.Services.AddConnections(builder.Configuration);

// The step: every destination has to be listed.
builder.Services.AddWorkflowWorker(worker => worker.AddRabbitMqSteps());
builder.Services.Configure<RabbitMqStepOptions>(options => options.AllowedDestinations.Add("/orders.done"));

// The consumer: the queues have to exist.
builder.Services.AddWorkflowClient();
builder.Services.AddRabbitMqWorkflowConsumer("orders", options =>
{
    options.Connection = "rabbitmq";
    options.Queue = "orders.in";
    options.DeadLetterQueue = "orders.dead";
    options.Trigger.WorkflowName = "Orders/Process";
    options.Trigger.MessageKeyExpression = "body.orderId";
});
```

The host also registers the connection services with `AddConnections`; it fails at start without them. The consumer
needs a workflow store and the workflow client.

Delivery is at least once. The [messaging guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/messaging.html)
describes the connection, the message key, dead letters, the acknowledgement timeout and the other limits.

## Connection

TLS is the default. A broker without it needs `Tls` set to `false` and `RabbitMqStepOptions.AllowPlaintext`.

```json
{
  "Connections": {
    "rabbitmq": {
      "Type": "rabbitmq",
      "Host": "broker.example.com",
      "Auth": { "UserName": "workflow", "Password": "secret:env:RABBITMQ_PASSWORD" }
    }
  }
}
```
