# Step limits, priority and fairness

> [!WARNING]
> 🧪 Step limits, priority and fairness on the **PostgreSQL store** are experimental: their behaviour, database routines
> and performance may change in a minor release. The store now claims steps more slowly than it did before this feature,
> even when no limit or fairness is used, and fairness lowers throughput a good deal more, most where many writers share
> one tenant. Measure with your own load before you rely on it.

The store can hold a step back until it may run. That works for every worker that shares the store, and for steps only:

- **Named limits** cap how many steps run at once, how often they start, or both, optionally for each value of a key.
- **Priority** lets `High` steps go before `Normal` and `Low` ones.
- **Fairness** shares step starts between tenants by weight, and a **running cap** per tenant limits how many steps one
  tenant has running.

> [!IMPORTANT]
> Fairness shares step starts, not running time. A tenant whose steps take long still holds more worker slots than a
> tenant whose steps are short. The per tenant running cap (`MaxRunning`) is what limits slot use.

The PostgreSQL store, the [in-memory store](store-and-observability.md#9-the-in-memory-store) and the
[HTTP store](store-and-observability.md#7-the-http-store-provider) enforce all of this. The PostgreSQL store needs the
workflow schema at version 13 ([database setup](../database-setup.md#workflow-script-00011-step-limits)). A store that
cannot enforce a limit refuses the step with `WorkflowStoreConfigurationException`; it does not queue it unlimited.

Not included: limits on workflow starts or running instances, more than one named limit per step, weights per priority
level, fairness by worker time and fairness between workflow turns.

## Name a limit on a step

A step call names at most one limit. `Key` splits the limit: every value is counted on its own with the same numbers.

```csharp
IPaymentSteps payments = context.CreateClient<IPaymentSteps>(new StepCallOptions
{
	Limit = new WorkflowStepLimit("payments", accountId),
	Priority = WorkflowStepPriority.High,
});
```

`StepScheduleOptions` has the same `Limit`, `Priority` and `FairnessKey` for `context.ScheduleStep`. A limit name has at
most 128 characters and a limit key at most 200.

## Define limits

A `WorkflowLimitDefinition` has these properties:

| Property | Meaning |
|---|---|
| `Name` | The name that steps use. |
| `MaxConcurrent` | The most steps admitted at once. Empty means no such cap; `0` lets none through. |
| `RatePermits`, `RatePeriod` | The rate, for example 100 per minute. Set both or neither. |
| `Burst` | How many starts may come together under a rate. At least 1, which is the default. |

Declare a limit in the worker:

```csharp
builder.Services.AddWorkflowWorker(worker => worker
	.AddWorkflowLimit(new WorkflowLimitDefinition { Name = "payments", MaxConcurrent = 2 }));
```

The worker stores the declaration when it starts, only if the task hub has no limit of that name yet. A value that an
operator changed therefore stays, and changing the code does not change a stored limit. To change it, use the
[REST routes](#rest-routes), the **Limits** screen or `IWorkflowLimitStore`.

**A worker over the HTTP store cannot declare limits or fairness: it fails to start.** Declare them in a host that reaches
the database, or set them through the API.

**A step that names an undefined limit waits** until the limit is defined. This also holds after a limit is deleted.
The worker logs event `1702` with the name.

## Fairness keys

A fairness key says which tenant a piece of work counts against. It has at most 200 characters. No key is the empty
string.

> [!WARNING]
> Fairness keys and limit keys are stored and shown in clear text, also when payload encryption is on. Use a neutral
> tenant id, never a customer name or other personal data. Limit names and fairness keys are also part of API URLs, so
> server and proxy logs may record them.

The host sets the key. **Do not let untrusted callers choose it**: a caller who invents keys gets a bigger share and
grows the key table.

| Where the work starts | Where the key comes from |
|---|---|
| Your own code | `StartWorkflowOptions.FairnessKey`, or `WorkflowScheduleDefinition.FairnessKey` |
| A step call in workflow code | `FairnessKey` of the step options, which replaces the key of the instance for that step |
| The REST start and schedule routes | Your `IWorkflowFairnessKeyResolver`. The body field counts only with `WorkflowApiOptions.AllowCallerFairnessKey` (off by default), and then wins over the resolver |
| A webhook | `FairnessKey` of the [hook](webhooks.md); never the body, a header or an expression |
| A broker message | `WorkflowTriggerOptions.FairnessKey`; never the message |

An instance keeps its key through sub-workflows, continue as new, rewind, run again and scheduled starts, and workflow
code reads it from `context.FairnessKey`.

Editing a schedule through the API takes the key resolved for the editor. The stored key stays only when the editor may
not choose a key and the resolver names none.

Without a resolver or a configured key, work started over the API, by a webhook or by a message has the empty key. The
default running cap does not apply to it.

## Running caps and weights

Fairness settings belong to a task hub:

| Setting | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Whether queued steps are served by weight. |
| `DefaultWeight` | 1 | The weight of a key without one of its own, 1 to 1000. |
| `DefaultMaxRunning` | none | The running cap of a key without one of its own. |

A single key can have its own `Weight` and `MaxRunning`. Declare both in the worker:

```csharp
builder.Services.AddWorkflowWorker(worker => worker
	.AddWorkflowFairness(
		new WorkflowFairnessSettings { Enabled = true, DefaultMaxRunning = 10 },
		new WorkflowFairnessKey { Key = "tenant-a", Weight = 3 },
		new WorkflowFairnessKey { Key = "tenant-b", MaxRunning = 2 }));
```

As with limits, a declaration is stored only where nothing is stored yet.

While `tenant-a` with weight 3 and `tenant-b` with weight 1 both have steps waiting at one level, `tenant-a` gets three
starts for every start of `tenant-b`. A tenant that was idle joins at the current position and saved up no credit.

A running cap works whether or not `Enabled` is on. A step must have room under its limit **and** under its tenant's cap;
the two are checked together, so a step never holds one while it waits for the other. The default cap does not apply to
the empty key; a cap configured for the empty key itself does.

A changed limit, weight or cap applies to every step that is not claimed, including admitted ones. A step whose lease
expired, or that was given back for later, keeps its place.

## Priority

A step is `High`, `Normal` (the default) or `Low`. Only workflow code sets it. Priority comes before fairness: weights
order the tenants within one level.

Free room under a limit or cap always goes to the highest level first, so a steady stream of `High` steps can keep
`Normal` and `Low` ones waiting. Among admitted steps, lower levels are not starved: of every ten claims that one store
instance makes, eight start at `High`, one at `Normal` and one at `Low`, and a claim that finds nothing at its level
takes another one.

## How waiting works

- A slot belongs to the queued step. When a worker dies, the step keeps its slot until another worker finishes it. A
  retry under a `StepRetryPolicy` is a new step.
- Completing, replacing or purging a step admits the next waiting step. As a backstop, every worker
  asks its store to admit waiting steps every 30 seconds.
- Remote workers cannot do that. An API host with `WorkflowApi:EnableStore` runs the backstop for each of its hubs, and a
  deployment with remote workers only relies on it. A host that serves a store in another way can call
  `AddWorkflowLimitBackstop`.
- A rate gives out start times up to 5 seconds ahead. Steps beyond that keep waiting.
- Without weighted order, a newer step does not get a free slot ahead of eligible waiting steps of the same or a higher
  level. With it, the order within a level follows the tenants' weights, not age.

## What you get exactly and what approximately

Exact:

- Admission never exceeds a limit or cap. After one is lowered, steps already claimed finish first, so more can run
  until then.
- A rate spaces admissions as configured.
- With one claimer, a backlog is served in weighted order.

Approximate:

- Several claimers at once can reorder steps among themselves, and move the position a newly arriving tenant starts at.
- A tenant with work under several limits is ordered separately under each.
- Start times under a rate.
- A step whose lease expired while its worker still runs it can run twice at the same time.

## Things to watch

- **`MaxDeliveryAttempts = 0`** turns off the cut-off for a step that keeps failing its worker. Such a step holds its
  slot for ever.
- **The backlog is not capped.** Caps and limits bound running work, not how much a tenant queues. Watch the waiting
  counts.
- **A terminated workflow keeps its queued steps.** They hold slots until they have run.
- **Unused keys.** [Store maintenance](store-and-observability.md#5-the-iworkflowstore-spi) on PostgreSQL removes a
  fairness key that has no configuration and has had no step for a day.

## REST routes

The routes are opt-in: call `MapWorkflowLimitApi` after `MapWorkflowApi`. `samples/Web/WorkflowApi` maps them when
`WorkflowApi:EnableLimits` is on. Reading takes `workflow.limits.read`, changing takes `workflow.limits.manage`. The data
covers a whole hub and names tenants, so a caller
[restricted to workflow names](rest-api-and-clients.md#8-restricting-callers-to-workflow-names) gets `403`. The typed
client is `IWorkflowLimitApiClient`.

| Route | Policy | Body and answer |
|---|---|---|
| `GET /{taskHub}/limits` | read | the definitions, ordered by name |
| `GET /{taskHub}/limits/{name}` | read | `{definition, usage}`, also for an undefined name that has steps |
| `PUT /{taskHub}/limits/{name}` | manage | a definition with the same name; `204` |
| `DELETE /{taskHub}/limits/{name}` | manage | `204`; its steps wait until it is defined again |
| `GET /{taskHub}/fairness` | read | the settings |
| `PUT /{taskHub}/fairness` | manage | the settings; `204` |
| `PUT /{taskHub}/fairness/keys/{key}` | manage | `{key, weight?, maxRunning?}`; `204` |
| `DELETE /{taskHub}/fairness/keys/{key}` | manage | `204`; the key takes the defaults again |
| `GET /{taskHub}/fairness/usage` | read | running, waiting and oldest wait of the 100 keys with most waiting steps |

A value that breaks a rule is `400`, an unknown hub, or deleting a limit or key that does not exist, `404`, and a hub
whose store enforces no limits `501`.

## Screens

The [workflow screens](../ui/workflow-screens.md) have a **Limits** page at `hubs/{hub}/limits` with a **Fairness** tab.
It is there when the API maps the routes and the user has `workflow.limits.read`, and read only without
`workflow.limits.manage`. It lists defined limits only. The step panel shows a step's limit and key, and a step that is
held back shows as waiting. The start form and the schedule dialog have a key field only when the API lets callers choose.

## Metrics

A worker reports `workflow.engine.limit.step.waiting` and `workflow.engine.limit.step.admitted`, tagged
`workflow.hub.name`, `workflow.limit.name` and `workflow.limit.defined`. No metric carries a limit key or a fairness key.

## Upgrading

1. Apply the [workflow scripts 00011 to 00013](../database-setup.md#workflow-script-00011-step-limits). 00011 and
   00012 lock the step queue while their indexes build, so apply them at a quiet time when the queue is large.
2. Upgrade the API server.
3. Upgrade the workers and clients, then start to use limits.

- **Older workers keep working.** The steps they queue have no limit, are `Normal` and have no key.
- **Upgrade the server first.** An older server drops the instance's fairness key when it creates an instance over the
  HTTP store or the API, without an error. A turn or a message that uses a limit, a priority or a key goes to a route of
  its own, which an older server does not have, so nothing is queued and the worker gets
  `WorkflowStoreConfigurationException`.
