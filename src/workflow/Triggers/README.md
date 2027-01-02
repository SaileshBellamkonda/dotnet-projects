# GoldBull.Workflow.Triggers

Turns a broker message into a workflow start or an event for a running workflow, once per message key. The package holds
the logic that the broker consumers share and references no broker SDK.

## Install

```bash
dotnet add package GoldBull.Workflow.Triggers
```

## Registration

A subscription is a name and its options. The host also registers a workflow store and the workflow client.

```csharp
using GoldBull.Workflow.Triggers;

builder.Services.AddWorkflowClient();
builder.Services.AddWorkflowTrigger("orders", static trigger =>
{
	trigger.WorkflowName = "Orders/Process";
	trigger.MessageKeyExpression = "body.orderId";
	trigger.Filter = "body.type == 'created'";
	trigger.HeaderAllowList.Add("x-tenant");
});
```

The options are checked when the host starts. The name is 1 to 100 characters of letters, digits, `-`, `_` and `@`. It
is part of every instance id the subscription derives, so renaming it makes old messages new again.

A consumer waits until nothing is held, hands each message to `IWorkflowTriggerProcessor` and settles it by the result:

```csharp
await processor.WaitWhileHoldingAsync("orders", stoppingToken);
// Receive one message.
WorkflowTriggerResult result = await processor.ProcessAsync(
	"orders",
	new WorkflowTriggerMessage(messageId, subject, contentType, body, headers, sentAt),
	stoppingToken);
// Rejected: dead-letter it with result.Reason. Any other outcome: acknowledge it.
```

## Options

Every expression is JMESPath and sees the message as a `WorkflowMessageEvent` with camel case member names, for example
`body.orderId` or `headers."x-tenant"`. Workflow and event names come only from the options, never from a message.

| Option | Default | Meaning |
|--------|---------|---------|
| `Action` | `Start` | `Start` starts a workflow, `RaiseEvent` sends an event to a running one |
| `WorkflowName`, `WorkflowVersion` | required, none | The workflow that is started or receives the event |
| `EventName` | none | The event to raise; required for `RaiseEvent` |
| `FairnessKey` | none | The fairness key of the instances started; never read from a message |
| `MessageKeyExpression` | message id | The key by which a repeated message is known |
| `InstanceIdExpression` | none | `Start`: replaces the hash in the instance id. `RaiseEvent`: the target; required |
| `Filter` | none | Only a message for which it is `true` is handled |
| `Input` | whole event | The workflow input or the event data |
| `HeaderAllowList` | empty | The headers that are passed on |
| `MaxBodyBytes` | 262,144 | The largest body |
| `MaxConcurrency` | 8 | How many messages a consumer holds unacknowledged |
| `MaxDispatchAttempts` | 10 | Tries of a message that keeps failing |
| `MissingTargetRetry` | 5 minutes | How long a missing target is looked for |
| `Backoff` | 1 second to 1 minute | The delays between repeats |
| `ClientServiceKey` | none | The service key of the workflow client and store |

A configured `MessageKeyExpression` decides alone: a message for which it gives no key is rejected, even if it has an id.
The body is JSON or empty.

## What a message does

- **Start**: the instance id is `msg:{subscription}:{SHA-256 of the key}`. A value of `InstanceIdExpression` takes the
  place of the hash, never of the prefix.
- **RaiseEvent**: a hidden relay workflow sends the event, so a worker of the task hub has to register it with
  `AddEventRelayWorkflow()`. While none does, the message is held. A relay that failed is tried again, three times in all.
  A started relay is not yet a delivered event: a target that finishes after it was checked drops the event.

## Outcomes

`IWorkflowTriggerProcessor.ProcessAsync` returns only a settled outcome.

| Outcome | Meaning | The consumer |
|---------|---------|--------------|
| `Accepted` | The start or the event is committed | acknowledges |
| `Duplicate` | The message was handled before | acknowledges |
| `Filtered` | `Filter` dropped it | acknowledges |
| `Rejected` | It can never be handled; `Reason` says why | dead-letters |

`IWorkflowTriggerDispatcher` tries once and can also return `Unavailable`, the store or the relay being away, and
`Failed`, this message failing while the store answers. The processor repeats both with growing delays. An unavailable
store rejects nothing, however long it lasts. A message that failed `MaxDispatchAttempts` times is rejected. The tries
are counted in the process, so a redelivery after a stopped consumer counts from the start.

The reasons are `invalid-body`, `too-large`, `no-key`, `expression-failed`, `invalid-instance-id`, `other-workflow`,
`target-not-found`, `target-finished`, `start-refused` and `dispatch-failed`.

A message can stay with the processor for a long time: while the store is away, and up to `MissingTargetRetry` for a
target that is not there yet. A consumer has to keep the broker's lock on it alive.

## Acknowledged and failed

A message is acknowledged once its start is committed, not when the workflow completes. An instance that fails later is
not started again by a redelivery: rewind it or run it again.

## How long a repeated message is known

A repeated message is recognised for as long as the instance, or for `RaiseEvent` its relay, is retained. After a purge
the same key is handled as new. Keep the retention longer than the time in which a broker or a sender can repeat a
message.

## Metrics and logs

Both counters are on the `GoldBull.Workflow.Infrastructure` meter.

| Counter | Tags |
|---------|------|
| `goldbull.workflow.triggers` | `subscription`, `outcome` |
| `goldbull.workflow.triggers.retries` | `subscription`, `cause` (`unavailable` or `failed`) |

A rising retry count means a subscription is held. Log entries carry the subscription, the message id, a reason code or
an outcome, and the type of an error. They carry no body, header or error text.
