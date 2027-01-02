# Messaging with RabbitMQ, Azure Service Bus, Kafka and Amazon SQS

A workflow publishes to RabbitMQ, sends to Azure Service Bus or Amazon SQS, or produces to Apache Kafka with a step, and
a consumer turns the messages of a queue, subscription or topic into workflow starts or into events for running
workflows. All use a [connection](connections.md), so a workflow names the broker and never holds a password.

Sections 2 to 6 describe RabbitMQ, [section 7](#7-azure-service-bus) Service Bus, [section 8](#8-apache-kafka) Kafka and
[section 9](#9-amazon-sqs) SQS. What [a message does](#4-what-a-message-does) is the same for all four, apart from the
differences sections 7 to 9 list.

> [!WARNING]
> Delivery is at least once in both directions. Make whatever reads a published message able to take it twice, and read
> [what a message does](#4-what-a-message-does) before you rely on the consumer.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.RabbitMq` | the `RabbitMq/Publish` step, the consumer | `AddRabbitMqSteps`, `AddRabbitMqWorkflowConsumer` |
| `GoldBull.Workflow.Steps.ServiceBus` | the `ServiceBus/Send` step, the consumer | `AddServiceBusSteps`, `AddServiceBusWorkflowConsumer` |
| `GoldBull.Workflow.Steps.Kafka` | the `Kafka/Produce` step, the consumer | `AddKafkaSteps`, `AddKafkaWorkflowConsumer` |
| `GoldBull.Workflow.Steps.Sqs` | the `Sqs/Send` step, the consumer | `AddSqsSteps`, `AddSqsWorkflowConsumer` |
| `GoldBull.Workflow.Triggers` | the rules from a message to a workflow, installed with any package above | nothing to call |
| `GoldBull.Connections` | [connections](connections.md), which steps and consumers need | `AddConnections` |

A host without `AddConnections` fails at start.

## 2. Connect to the broker

```json
{
  "Connections": {
    "rabbitmq": {
      "Type": "rabbitmq",
      "Host": "broker.example.com",
      "Auth": {
        "UserName": "workflow",
        "Password": "secret:env:RABBITMQ_PASSWORD"
      }
    }
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `Host` | required | The host name of the broker |
| `Port` | 5671, or 5672 without TLS | The AMQP port |
| `VirtualHost` | `/` | The virtual host |
| `Tls` | `true` | Whether the connection uses TLS |
| `Auth:UserName`, `Auth:Password` | required | The sign-in; `Basic` is the only kind |

TLS checks the certificate of the broker against the trust store of the system and the host name. There is no setting for
a client certificate or a certificate authority of your own.

> [!IMPORTANT]
> The TLS path was not tested against a broker. The tests of the package run against a broker without TLS. Try your
> connection before you depend on it.

A broker without TLS needs `Tls` set to `false` on the connection and `AllowPlaintext` on the options of the host. The
password and every message then cross the network as they are.

```csharp
builder.Services.Configure<RabbitMqStepOptions>(options => options.AllowPlaintext = true);
```

The consumer and the connection test read `AllowPlaintext` from these unkeyed options, also when the steps are
registered under a service key.

The type `rabbitmq` is guarded: without `AllowedSteps`, only the steps and the consumer of this library get the
connection. A connection that does list `AllowedSteps` has to admit `RabbitMq/Publish` for the step and
`RabbitMq/Consume` for the consumer, or `RabbitMq/*` for both.
[Which steps may use a connection](connections.md#which-steps-may-use-a-connection) has the rules.

The broker's permissions are the access control. Give the user of the connection only the virtual host, exchanges and
queues it needs. The address guard of connections does not cover the RabbitMQ client, so nothing in the host limits which
address a connection names. Every worker that can run the step, and every host that runs a consumer, needs the same
connections.

[Test a connection](connections.md#3-test-a-connection) works for this type: it signs in to the broker and sends nothing.

## 3. Publish from a workflow

Register the step on the worker and list the destinations it may publish to:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddRabbitMqSteps());
builder.Services.Configure<RabbitMqStepOptions>(options =>
{
    options.AllowedDestinations.Add("orders/order.*"); // exchange "orders"
    options.AllowedDestinations.Add("/invoices");      // default exchange, queue "invoices"
});
```

A destination is written `{exchange}/{routingKey}`, and the default exchange as `/{queue}`. An entry that ends in `*`
matches by prefix. The list is empty by default, which refuses every publish. An exchange whose name holds `/` cannot be
published to.

```csharp
IRabbitMqSteps rabbit = context.CreateRetryableClient<IRabbitMqSteps>(
    new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 5));

await rabbit.PublishV1Async(new RabbitMqPublishRequestV1(
    "rabbitmq",
    Exchange: "orders",
    RoutingKey: "order.shipped",
    Body: body,
    MessageId: context.NewGuid().ToString(),
    ContentType: "application/json")).ConfigureAwait(true);
```

The message is persistent and the step returns when the broker confirmed it. The step fails when the broker refuses it,
when no queue is bound to take it, or when no confirmation arrives within 30 seconds. The library declares no exchange
and no queue.

Publishing is at least once. After a lost confirmation the broker can hold the message already, and a repeated step sends
it again. Take the message id from `context.NewGuid()`, so every attempt carries the same one and the reader can drop the
second copy.

Body and headers are step input, so they are kept in the history of the instance. Keep secrets out of them.

## 4. What a message does

### Register a consumer

The consumer needs a workflow store, the workflow client and the connections. It runs in a host of its own or beside a
worker.

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowClient();
builder.Services.AddRabbitMqWorkflowConsumer("orders", options =>
{
    options.Connection = "rabbitmq";
    options.Queue = "orders.in";
    options.DeadLetterQueue = "orders.dead";
    options.Trigger.WorkflowName = "Orders/Process";
    options.Trigger.MessageKeyExpression = "body.orderId";
    options.Trigger.Filter = "body.type == 'created'";
});
```

The first argument names the subscription: up to 100 characters of letters, digits, `-`, `_` and `@`. It is part of every
instance id the subscription derives, so renaming it makes old messages new again. The delegate runs more than once, so
it only sets options.

The workflow name and the event name come from these options only, never from a message. Whoever may publish to the queue
can start the workflow with an input of their choice.

### Options

Every expression is JMESPath. It sees `subscription`, `messageId`, `subject` (the routing key), `contentType`, `body`,
`headers` and `sentAt`. The body has to be JSON or empty.

| Option of `Trigger` | Default | Meaning |
|---|---|---|
| `Action` | `Start` | `Start` a workflow, or `RaiseEvent` on a running one |
| `WorkflowName`, `WorkflowVersion` | required, none | The workflow started or addressed |
| `EventName` | none | Required for `RaiseEvent` |
| `MessageKeyExpression` | message id | The key by which a repeated message is known |
| `InstanceIdExpression` | none | The end of the instance id, or the target of an event |
| `Filter` | none | Only a message for which it is `true` is handled |
| `Input` | the whole event | The workflow input or the event data |
| `HeaderAllowList` | empty | The headers that expressions and the input see |
| `MaxBodyBytes` | 262,144 | The largest body |
| `MaxConcurrency` | 8 | The prefetch: unacknowledged messages a consumer holds |
| `MaxDispatchAttempts` | 10 | Tries of a message that keeps failing |
| `MissingTargetRetry` | 5 minutes | How long a missing event target is looked for |
| `Backoff` | 1 second to 1 minute | The delays between repeats |
| `ClientServiceKey` | none | The service key of the workflow client and store |

### The message key

Choose `MessageKeyExpression` on a business key, such as an order number. A message id belongs to one publish, so a sender
that publishes the same order again gives it a new id and starts a second workflow. A configured expression decides alone:
a message for which it gives no text or number, or a blank one, is rejected as `no-key`, even if it has a message id.
Without the expression, a message without a message id is rejected the same way.

### Start a workflow

The instance id is `msg:{subscription}:{SHA-256 of the key}`. A value of `InstanceIdExpression` takes the place of the
hash, not of the prefix. A second message with the same key starts nothing.

A message is acknowledged once the start is committed, not when the workflow completes. An instance that fails later is not
started again by a redelivery: [rewind it or start it again](authoring-guide-retries-entities-and-registration.md)
yourself.

A repeated message is recognised for as long as the instance is retained. After a purge the same key is new. Keep the
retention longer than the time in which a sender or the broker can repeat a message.

### Raise an event

With `Action` set to `RaiseEvent`, `InstanceIdExpression` names the target instance and `EventName` the event. A hidden
relay workflow sends the event, so a worker of the task hub has to register it with `AddEventRelayWorkflow()`. While none
does, the message is held. A repeated message is recognised for as long as the relay is retained.

- A started relay is not a delivered event. A target that finishes after it was checked drops the event.
- A second copy of a message that is processed at the same moment can be reported as `target-finished` and dead lettered,
  although the first copy delivered the event.
- A message whose target does not exist yet keeps its prefetch slot until the target appears or `MissingTargetRetry`
  ends. `MaxConcurrency` such messages stop the queue for that long.

### Outcomes and dead letters

| Result | What happens to the message |
|---|---|
| Started, or the event sent | Acknowledged |
| Handled before, or dropped by `Filter` | Acknowledged |
| The store or the relay is away | Held and repeated, with no limit on the number of tries |
| Dispatch fails while the store answers | Repeated up to `MaxDispatchAttempts` times, then rejected |
| It can never be handled | Rejected at once |

While a message is held, the consumer takes no new one. The tries are counted in the process, so a redelivery starts from
one again.

A rejected message needs a place to go. Set exactly one of these:

| Setting | What the consumer does | What you set up |
|---|---|---|
| `DeadLetterQueue` | Publishes a copy there, then acknowledges | The queue, other than the consumed one |
| `UseBrokerDeadLettering = true` | Rejects without requeue | A dead letter exchange on the consumed queue |

> [!CAUTION]
> With `UseBrokerDeadLettering` and no dead letter exchange on the queue, the broker discards a rejected message.

The copy keeps the body and properties, without `user_id`, `expiration`, `CC` and `BCC`, and carries the reason in the
header `goldbull-dead-letter-reason`. While the copy cannot be published, for example because the queue is missing, the
consumer keeps the original and tries again. A stop between the copy and the acknowledgement gives two copies.

The reasons are `invalid-body`, `too-large`, `no-key`, `expression-failed`, `invalid-instance-id`, `other-workflow`,
`target-not-found`, `target-finished`, `start-refused` and `dispatch-failed`.

## 5. Run the consumer

### Queues and prefetch

The consumer declares no queue and no exchange. Declare them as durable queues before you start it; quorum queues survive
the loss of a broker node. The prefetch is `MaxConcurrency`, so each process holds at most that many unacknowledged
messages. Several processes can consume one queue, and messages are not handled in order.

A consumer that cannot reach the broker, finds no queue, loses its channel or is cancelled by the broker subscribes again,
with the delays of `Backoff`. The host keeps running, so watch the log.

The consumer also gives its subscription up, and subscribes again with the same delays, when a message fails in a way it
does not expect, such as a `ClientServiceKey` that names no client or an acknowledgement that cannot be sent. The broker
then delivers the unsettled messages again. A message that fails like this every time keeps coming back, so it needs a
delivery limit and a dead letter exchange on the queue to leave it.

### The acknowledgement timeout

RabbitMQ gives a consumer 30 minutes by default to acknowledge a message. From RabbitMQ 4.3 only quorum queues have this
timeout; earlier brokers apply it to classic queues too. A message is held that long when the store stays away, or with a
`MissingTargetRetry` above the timeout.

When the timeout ends, the broker takes the message back and ends the subscription, and the consumer subscribes again. The
redelivery starts its tries from one. A message that times out every time is therefore never dead lettered by the
consumer. A quorum queue also has a delivery limit of its own, after which the broker discards a message or sends it to
the dead letter exchange of the queue. Whether a timeout counts towards that limit was not tested, so give a quorum queue
a dead letter exchange with either setting above.

Keep `MissingTargetRetry` well below the timeout, or raise the timeout on the broker.

### Logs and metrics

The consumer logs a rejected message with its subscription, message id and reason code, and no body or header. The
`GoldBull.Workflow.Infrastructure` meter carries these counters:

| Counter | Tags |
|---|---|
| `goldbull.workflow.triggers` | `subscription`, `outcome` |
| `goldbull.workflow.triggers.retries` | `subscription`, `cause` |
| `step.rabbitmq.runs`, `step.rabbitmq.failures` | `step.name` |

A rising retry count means a subscription is held.

## 6. Try it

The [workflow demo](demo.md#consume-and-publish-with-rabbitmq) consumes one queue and publishes to another when you give
it a broker.

## 7. Azure Service Bus

### Connect to the namespace

A connection of type `servicebus` has exactly one of these two settings:

| Setting | Meaning |
|---|---|
| `ConnectionString` | A connection string with a shared access key or signature, normally from a secret |
| `Namespace` | The fully qualified name, such as `name.servicebus.windows.net`, for Microsoft Entra sign-in |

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

With `Namespace` the host registers a `TokenCredential` as a keyed service under the name of the connection. The package
of this library does not reference `Azure.Identity`, so the host adds the package of the credential it uses.

```csharp
builder.Services.AddKeyedSingleton<TokenCredential>("orders-bus", new ManagedIdentityCredential());
```

The type `servicebus` is guarded: without `AllowedSteps`, only the step and the consumer of this library get the
connection. A connection that does list `AllowedSteps` has to admit `ServiceBus/Send` for the step and
`ServiceBus/Consume` for the consumer, or `ServiceBus/*` for both.

Give the key or the identity the Send right for the step and the Listen right for the consumer. Neither needs Manage. The
address guard of connections does not cover the Service Bus client. It connects with AMQP, and there is no setting for
AMQP over WebSockets.

The client uses TLS. A connection string with `UseDevelopmentEmulator=true`, which the
[Service Bus emulator](https://learn.microsoft.com/azure/service-bus-messaging/overview-emulator) needs, does not, and
is refused unless the host allows it:

```csharp
builder.Services.Configure<ServiceBusStepOptions>(options => options.AllowPlaintext = true);
```

The consumer and the connection test read `AllowPlaintext` from these unkeyed options, also when the steps are
registered under a service key. The emulator is licensed for development and test use only.

[Test a connection](connections.md#3-test-a-connection) opens a link to the service and sends nothing. With an
`EntityPath` in the connection string it opens that queue or topic. Otherwise it asks for a queue that does not exist,
and the answer that there is none counts as success. An identity or key whose rights cover only one queue or topic is
therefore reported as unauthorized, even when a send to that queue or topic works.

### Send from a workflow

Register the step on the worker and list the queues and topics it may send to:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddServiceBusSteps());
builder.Services.Configure<ServiceBusStepOptions>(options => options.AllowedDestinations.Add("orders"));
```

An entry that ends in `*` matches by prefix. The list is empty by default, which refuses every send.

```csharp
IServiceBusSteps bus = context.CreateRetryableClient<IServiceBusSteps>(
    new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 5));

await bus.SendV1Async(new ServiceBusSendRequestV1(
    "orders-bus",
    Destination: "orders",
    Body: body,
    MessageId: context.NewGuid().ToString(),
    ContentType: "application/json")).ConfigureAwait(true);
```

The request also takes `Subject`, `SessionId`, `Properties` (the application properties) and `ScheduledTime`, the time
at which receivers first see the message. A `MessageId` has at most 128 characters. The step returns when the service
accepted the message, and fails when it refuses the message or does not answer within 30 seconds. The library creates no
queue and no topic.

Sending is at least once: a repeated step sends the message again. Turn on duplicate detection when you create the queue
or topic, and the service drops a copy with the same message id within its detection window. Take the id from
`context.NewGuid()`, so every attempt carries the same one.

### Register a consumer

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowClient();
builder.Services.AddServiceBusWorkflowConsumer("orders", options =>
{
    options.Connection = "orders-bus";
    options.Queue = "orders-in"; // or options.Topic and options.Subscription
    options.Trigger.WorkflowName = "Orders/Process";
    options.Trigger.MessageKeyExpression = "body.orderId";
});
```

| Option | Default | Meaning |
|---|---|---|
| `Queue` | none | The queue to read |
| `Topic`, `Subscription` | none | The subscription of a topic to read, instead of a queue |
| `MaxLockRenewalDuration` | 1 hour | How long the lock of a message that is being handled is renewed |
| `Trigger` | | The options of [section 4](#options) |

Expressions see the subject of the message as `subject`, the allowed application properties as `headers` and the time it
was enqueued as `sentAt`. `MaxConcurrency` is the number of messages handled at once, each under a lock, and nothing is
fetched ahead.

A queue or subscription that requires sessions is not supported. The consumer asks the service at host start, and the
host fails to start with a message that names the source. The same question can delay the start by up to 10 seconds when
the service cannot be reached. The host then starts and the consumer keeps trying; if the source turns out to require
sessions, it logs that on every try and receives nothing.

### Locks, outages and dead letters

A message stays locked while it is handled, and the lock is renewed for up to `MaxLockRenewalDuration`. A message is
completed when it was accepted, was handled before or was dropped by `Filter`. A rejected one is moved to the dead letter
queue of its source, with the reason code as `DeadLetterReason`. The reasons are those of
[section 4](#outcomes-and-dead-letters); there is nothing to set up.

An outage that lasts longer than the lock renewal lets the locks expire. The service then delivers the messages again and
counts every delivery, and after `MaxDeliveryCount` deliveries it dead letters a message that was never at fault.

- Set `MaxLockRenewalDuration` to the longest outage you want to sit out, and give the queue or subscription a
  `MaxDeliveryCount` that leaves room beyond it.
- Do not set `MaxLockRenewalDuration` below the time a failing message is repeated for, about four minutes with the
  default `MaxDispatchAttempts` and `Backoff`. Below it the consumer never dead letters such a message itself.
- A consumer that stops leaves its messages locked until the lock expires, so they come again after at most the lock
  duration of the queue.

A consumer that cannot reach the service is retried by the client. When the service refuses the sign-in, or the queue or
subscription is gone or disabled, the consumer opens a new link with the delays of `Backoff` and reads the connection
settings again. The host keeps running, so watch the log.

The counters `step.servicebus.runs` and `step.servicebus.failures` carry `step.name`; the trigger counters of
[Logs and metrics](#logs-and-metrics) cover this consumer too.

## 8. Apache Kafka

`GoldBull.Workflow.Steps.Kafka` uses the Confluent client, which runs the native library librdkafka. The NuGet package
`librdkafka.redist` brings that library for Windows, Linux and macOS, so an application that uses the steps ships native
files with it.

On Linux x64 the client first tries a build that needs `libsasl2.so.3` (Cyrus SASL). Where that file is missing it loads
a build without it. The connection types here sign in with `PLAIN` and `SCRAM` only, which need no Cyrus SASL, so there
is nothing to install. The tests of the package ran on a system without `libsasl2.so.3`.

### Connect to the cluster

```json
{
  "Connections": {
    "events": {
      "Type": "kafka",
      "BootstrapServers": "broker1.example.com:9093,broker2.example.com:9093",
      "SecurityProtocol": "SaslSsl",
      "SaslMechanism": "SCRAM-SHA-512",
      "User": "workflow",
      "Password": "secret:env:KAFKA_PASSWORD"
    }
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `BootstrapServers` | required | The brokers to reach first, as `host:port` separated by commas |
| `SecurityProtocol` | `Ssl` | `Ssl`, `SaslSsl`, `Plaintext` or `SaslPlaintext` |
| `SaslMechanism` | required for SASL | `PLAIN`, `SCRAM-SHA-256` or `SCRAM-SHA-512` |
| `User`, `Password` | required for SASL | The sign-in |

With TLS the client checks the certificate of the broker against the trust store of the system and the host name. There is
no setting for a client certificate or a certificate authority of your own.

> [!IMPORTANT]
> TLS and SASL were not tested against a broker. The tests of the package run against a broker without either. Try your
> connection before you depend on it.

`Plaintext` and `SaslPlaintext` use no TLS, so they need `AllowPlaintext` on the options of the host. The password and
every record then cross the network as they are.

```csharp
builder.Services.Configure<KafkaStepOptions>(options => options.AllowPlaintext = true);
```

The consumer and the connection test read `AllowPlaintext` from these unkeyed options, also when the steps are
registered under a service key.

The type `kafka` is guarded: without `AllowedSteps`, only the step and the consumer of this library get the connection. A
connection that does list `AllowedSteps` has to admit `Kafka/Produce` for the step and `Kafka/Consume` for the consumer,
or `Kafka/*` for both.

The permissions of the cluster are the access control. The address guard of connections does not cover the Kafka client,
and the client also connects to the addresses the brokers advertise.

[Test a connection](connections.md#3-test-a-connection) asks the cluster for its metadata and produces nothing. It does
not check that the account may produce to or read a topic.

### Produce from a workflow

Register the step on the worker and list the topics it may produce to:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddKafkaSteps());
builder.Services.Configure<KafkaStepOptions>(options => options.AllowedDestinations.Add("orders.*"));
```

An entry that ends in `*` matches by prefix. The list is empty by default, which refuses every topic.

```csharp
IKafkaSteps kafka = context.CreateRetryableClient<IKafkaSteps>(
    new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 5));

await kafka.ProduceV1Async(new KafkaProduceRequestV1(
    "events",
    Topic: "orders.shipped",
    Value: body,
    MessageId: context.NewGuid().ToString(),
    Key: orderId)).ConfigureAwait(true);
```

The request also takes `Headers`. The message id is sent in the header `goldbull-message-id`. The step returns the
partition and offset once every in-sync replica has the record. It fails when the cluster refuses the record, or does not
persist it within 30 seconds; this limit cannot be changed. The library creates no topic.

The producer is idempotent, so its own retries write a record once. A repeated step writes it again: take the message id
from `context.NewGuid()`, so every attempt carries the same one and the reader can drop the second copy.

### Consume a topic

```csharp
builder.Services.AddConnections(builder.Configuration);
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

| Option | Default | Meaning |
|---|---|---|
| `Topic` | required | The topic to read |
| `GroupId` | required | The consumer group, which holds the committed offsets |
| `DeadLetterTopic` | none | Where a rejected record is written; not the consumed topic |
| `AutoOffsetReset` | `Earliest` | Where a group without a committed offset starts |
| `Trigger` | | The options of [section 4](#options) |

Expressions see the key of the record as `subject`, the header `content-type` as `contentType`, the allowed headers as
`headers` and the time of the record as `sentAt`.

The message id is the header `goldbull-message-id`. A record without it gets the id of the topic with its partition and
offset, so a redelivery is recognised, but a producer that writes the same order twice starts two workflows. Choose
`MessageKeyExpression` on a business key. A broker without topic ids is named by its cluster id instead, so a topic that is
deleted and created again there repeats ids.

`MaxConcurrency` is the number of records handled at once. Records of one partition can be handled out of order. Several
processes with the same `GroupId` share the partitions of the topic.

### Offsets, outages and dead letters

The consumer commits the offset of a partition only up to the first record that is not finished. A consumer that stops, or
loses a partition in a rebalance, therefore leaves unfinished records to be read again, and can read a finished one again
that came after them. A record that is accepted, was handled before or is dropped by `Filter` is finished.

While the store is away, the consumer pauses its partitions and keeps polling, so the group does not count it as gone.
Polling goes on also while a record takes long to handle. That this holds beyond `max.poll.interval.ms`, five minutes by
default, was not proven against a real broker.

A rejected record is written to `DeadLetterTopic` with its key, value and headers, plus the reason in the header
`goldbull-dead-letter-reason`, over the connection of the consumer. It counts as finished once the cluster has persisted
the copy, so a stop in between can give two copies. The reasons are those of [section 4](#outcomes-and-dead-letters).
Create the topic first, and give it room for the reason header: a record at the size limit of the consumed topic does not
fit otherwise.

A write that fails is tried again, except when the cluster refuses the record for good: it is too large
(`MsgSizeTooLarge`, `RecordListTooLarge`), invalid for the topic (`InvalidRecord`, `PolicyViolation`), the topic name is
invalid (`TopicException`) or the account may not write to it (`TopicAuthorizationFailed`).

> [!CAUTION]
> Without a `DeadLetterTopic`, or when it refuses a record for good, the partition of a rejected record stops. Nothing more
> of it is handled until the consumer is restarted.

A stopped partition is logged, with the reason and no part of the record, and counted in `step.kafka.stopped_partitions`
with the tag `subscription`. Watch that counter. The other partitions go on. A rebalance that gives the partition out
again reads the record again as well.

After a restart the consumer meets the same record. Set or fix the dead letter topic first, or stop the consumers of the
group and move its offset past the record.

A consumer that cannot reach the cluster or is refused logs it and keeps trying. The counters `step.kafka.runs` and
`step.kafka.failures` carry `step.name`; the trigger counters of [Logs and metrics](#logs-and-metrics) cover this
consumer too.

## 9. Amazon SQS

`GoldBull.Workflow.Steps.Sqs` uses the AWS SDK for .NET. It also works with services that speak the SQS protocol; the
tests of the package run against [ElasticMQ](https://github.com/softwaremill/elasticmq).

> [!IMPORTANT]
> The package was not tested against Amazon SQS itself, and no test uses TLS. Try your connection and queues before you
> depend on it.

### Connect to the queues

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

| Setting | Default | Meaning |
|---|---|---|
| `Region` | required without `ServiceUrl` | The AWS region of the queues; with a `ServiceUrl`, the region the requests are signed for (`us-east-1`) |
| `ServiceUrl` | the endpoint of the region | The address of an SQS compatible service: `http` or `https`, with no user, path, query or fragment |
| `Auth:AccessKeyId`, `Auth:SecretAccessKey` | the default credential chain of the AWS SDK | The access key; set both or neither |

A `ServiceUrl` that starts with `http:` uses no TLS and needs `AllowPlaintext` on the options of the host. Every message
then crosses the network as it is.

```csharp
builder.Services.Configure<SqsStepOptions>(options => options.AllowPlaintext = true);
```

The consumer and the connection test read `AllowPlaintext` from these unkeyed options, also when the steps are
registered under a service key.

The type `sqs` is guarded: without `AllowedSteps`, only the step and the consumer of this library get the connection. A
connection that does list `AllowedSteps` has to admit `Sqs/Send` for the step and `Sqs/Consume` for the consumer, or
`Sqs/*` for both.

The IAM permissions of the key are the access control:

| Used by | Permissions |
|---|---|
| The step | `sqs:GetQueueUrl`, `sqs:SendMessage` |
| The consumer | `sqs:GetQueueUrl`, `sqs:ReceiveMessage`, `sqs:ChangeMessageVisibility`, `sqs:DeleteMessage`, and `sqs:SendMessage` on the dead letter queue |
| The connection test | `sqs:ListQueues` |

The address guard of connections does not cover the AWS SDK, so nothing in the host limits which address a connection
names.

[Test a connection](connections.md#3-test-a-connection) lists one queue and sends nothing. A key that may only send or
receive is therefore reported as not authorized, although the step or the consumer works.

### Queue names

A request and the consumer options name a queue, never a URL: up to 80 letters, digits, `-` and `_`, with `.fifo` at
the end for a FIFO queue. The service is asked for the URL of that name. Only its path is used, at the address of the
connection, and a path that names another queue is refused. A queue of another AWS account cannot be named.

### Send from a workflow

Register the step on the worker and list the queues it may send to:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddSqsSteps());
builder.Services.Configure<SqsStepOptions>(options => options.AllowedDestinations.Add("orders"));
```

An entry that ends in `*` matches by prefix. The list is empty by default, which refuses every send.

```csharp
ISqsSteps sqs = context.CreateRetryableClient<ISqsSteps>(
    new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 5));

await sqs.SendV1Async(new SqsSendRequestV1(
    "orders-sqs",
    Queue: "orders",
    Body: body,
    MessageId: context.NewGuid().ToString())).ConfigureAwait(true);
```

The request also takes `Attributes` (text message attributes), `Delay` (up to 15 minutes, not for a FIFO queue) and
`GroupId`, which a FIFO queue needs. The body cannot be empty. The message id is sent in the attribute
`goldbull-message-id`; SQS takes ten attributes in all, so leave at most nine for your own. The step returns when the
service gave the message an id. The library creates no queue.

Sending is at least once: a repeated step, or a retry inside the AWS SDK, can send the message again. A FIFO queue gets
the message id as its deduplication id and drops a copy within its five minute window. Take the id from
`context.NewGuid()`, so every attempt carries the same one.

### Consume a queue

```csharp
builder.Services.AddConnections(builder.Configuration);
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

| Option | Default | Meaning |
|---|---|---|
| `Queue` | required | The queue to read |
| `DeadLetterQueue` | required | Where a rejected message is sent; another queue, FIFO exactly when `Queue` is |
| `VisibilityTimeout` | 60 seconds | How long a received message stays invisible before the consumer extends it: 2 seconds to 12 hours |
| `Trigger` | | The options of [section 4](#options) |

Expressions see the string and number attributes of the message as `headers`, once you allow them, and the time it was
sent as `sentAt`. There is no `subject` and no `contentType`. The message id is the attribute `goldbull-message-id`,
else the id SQS gave the message. A producer that writes the same order twice gets two such ids, so choose
`MessageKeyExpression` on a business key.

SQS allows a body of up to 1 MiB, and `MaxBodyBytes` is 262,144 by default: raise it, or a larger message is rejected
as `too-large`.

`MaxConcurrency` is the number of messages handled at once. A receive takes no more than are free, at most ten, and waits
up to 20 seconds. Several processes can consume one queue.

On a FIFO queue, the messages of one group that arrive in one receive are handled at the same time, so their workflows
are not started in the order of the group. Do not rely on FIFO order.

### Visibility, outages and redrive

While a message is handled, the consumer extends its visibility at half of `VisibilityTimeout`. A message is deleted when
it was accepted, was handled before or was dropped by `Filter`. While the store is away nothing further is received; a
receive that was already waiting can still return messages, which wait with the others.

SQS keeps a received message invisible for 12 hours at most, counted from the receive. After that the consumer stops
extending, logs a warning, and the service gives the message out again. A consumer that stops leaves its messages
invisible until the visibility timeout ends.

Give the consumed queue a redrive policy. It is what removes a message that the consumer can neither finish nor dead
letter.

- Set `maxReceiveCount` high enough for restarts and long outages, for example 10. Every receive counts, also one that
  ended because the consumer stopped, and a message of an outage can be moved although it was never at fault.
- Use a queue other than `DeadLetterQueue` for the redrive policy, so that you can tell the two apart. A message moved by
  SQS carries no reason.

### Dead letters

A rejected message is sent to `DeadLetterQueue` with its body and attributes, plus the reason in the attribute
`goldbull-dead-letter-reason`, over the connection of the consumer. It is deleted only when the service gave the copy an
id, so a stop in between can give two copies (a FIFO queue drops the second within five minutes). The reasons are those
of [section 4](#outcomes-and-dead-letters). A message that already has ten attributes, the most SQS takes, is sent
without the reason; the consumer logs the reason with the message id.

A send that fails leaves the message in its queue, and the consumer logs it. It tries once each time the message is
received, so it comes again after the visibility timeout. A queue that was missing or a permission that was not granted
is picked up by a later try.

> [!CAUTION]
> A dead letter queue that refuses a message for good, one with a smaller maximum message size for example, ends only
> through the redrive policy of the consumed queue. Without one the message comes again until the retention period of the
> queue drops it, and on a FIFO queue its group does not move meanwhile.

Give `DeadLetterQueue` a maximum message size no smaller than that of the consumed queue. The reason attribute adds a few
bytes, so a message at the size limit does not fit.

A consumer that cannot reach the service, is refused or finds no queue logs it and keeps trying, with the delays of
`Backoff`. It reads the connection settings again then. The host keeps running, so watch the log. The counters
`step.sqs.runs` and `step.sqs.failures` carry `step.name`; the trigger counters of
[Logs and metrics](#logs-and-metrics) cover this consumer too.
