# Messaging with RabbitMQ

A workflow publishes to RabbitMQ with a step, and a consumer turns the messages of a queue into workflow starts or into
events for running workflows. Both use a [connection](connections.md), so a workflow names the broker and never holds a
password.

> [!WARNING]
> Delivery is at least once in both directions. Make whatever reads a published message able to take it twice, and read
> [what a message does](#4-what-a-message-does) before you rely on the consumer.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.RabbitMq` | the `RabbitMq/Publish` step, the consumer | `AddRabbitMqSteps`, `AddRabbitMqWorkflowConsumer` |
| `GoldBull.Workflow.Triggers` | the rules from a message to a workflow, installed with the package above | nothing to call |
| `GoldBull.Connections` | [connections](connections.md), which both need | `AddConnections` |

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
