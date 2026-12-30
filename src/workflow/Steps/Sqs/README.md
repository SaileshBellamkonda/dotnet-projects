# GoldBull.Workflow.Steps.Sqs

Sends to an Amazon SQS queue as the workflow step `Sqs/Send`, and turns the messages of a queue into workflow starts and
events. Connections of type `sqs` hold the region or the address of the service and how to sign in to it.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Sqs
```

The package depends on the AWS SDK for .NET.

## Usage

```csharp
using GoldBull.Workflow.Steps.Sqs;

builder.Services.AddConnections(builder.Configuration);

// The step: every queue has to be listed.
builder.Services.AddWorkflowWorker(worker => worker.AddSqsSteps());
builder.Services.Configure<SqsStepOptions>(options => options.AllowedDestinations.Add("orders-shipped"));

// The consumer: the queues have to exist. Give the consumed queue a redrive policy.
builder.Services.AddWorkflowClient();
builder.Services.AddSqsWorkflowConsumer("orders", options =>
{
    options.Connection = "orders-sqs";
    options.Queue = "orders";
    options.DeadLetterQueue = "orders-rejected";
    options.Trigger.WorkflowName = "Orders/Process";
    options.Trigger.MessageKeyExpression = "body.orderId";
});
```

The host also registers the connection services with `AddConnections`; it fails at start without them. The consumer
needs a workflow store and the workflow client.

Delivery is at least once, and FIFO order is not kept in the workflow starts. The
[messaging guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/messaging.html) describes the
connection, permissions, visibility, redrive, dead letters and the other limits.

## Connection

```json
{
  "Connections": {
    "orders-sqs": {
      "Type": "sqs",
      "Region": "eu-west-1",
      "Auth": {
        "AccessKeyId": "secret:env:SQS_ACCESS_KEY_ID",
        "SecretAccessKey": "secret:env:SQS_SECRET_ACCESS_KEY"
      }
    }
  }
}
```

Without the two keys the default credential chain of the AWS SDK is used. A `ServiceUrl` that starts with `http:` uses
no TLS and needs `SqsStepOptions.AllowPlaintext`.
