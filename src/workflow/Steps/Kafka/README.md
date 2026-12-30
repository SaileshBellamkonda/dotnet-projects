# GoldBull.Workflow.Steps.Kafka

Produces to an Apache Kafka topic as the workflow step `Kafka/Produce`, and turns the records of a topic into workflow
starts and events. Connections of type `kafka` hold the bootstrap servers of a cluster and how to sign in to it.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Kafka
```

The package depends on the Confluent client, which brings the native library librdkafka for Windows, Linux and macOS.

## Usage

```csharp
using GoldBull.Workflow.Steps.Kafka;

builder.Services.AddConnections(builder.Configuration);

// The step: every topic has to be listed.
builder.Services.AddWorkflowWorker(worker => worker.AddKafkaSteps());
builder.Services.Configure<KafkaStepOptions>(options => options.AllowedDestinations.Add("orders.shipped"));

// The consumer: the topics have to exist. Without a dead letter topic a rejected record stops its partition.
builder.Services.AddWorkflowClient();
builder.Services.AddKafkaWorkflowConsumer("orders", options =>
{
    options.Connection = "events";
    options.Topic = "orders";
    options.GroupId = "order-workflows";
    options.DeadLetterTopic = "orders.dead";
    options.Trigger.WorkflowName = "Orders/Process";
    options.Trigger.MessageKeyExpression = "body.orderId";
});
```

The host also registers the connection services with `AddConnections`; it fails at start without them. The consumer
needs a workflow store and the workflow client.

Delivery is at least once. The [messaging guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/messaging.html)
describes the connection, the message key, offsets, dead letters, stopped partitions and the other limits.

## Connection

```json
{
  "Connections": {
    "events": {
      "Type": "kafka",
      "BootstrapServers": "broker.example.com:9093",
      "SecurityProtocol": "SaslSsl",
      "SaslMechanism": "SCRAM-SHA-512",
      "User": "workflow",
      "Password": "secret:env:KAFKA_PASSWORD"
    }
  }
}
```

`Plaintext` and `SaslPlaintext` use no TLS and need `KafkaStepOptions.AllowPlaintext`.
