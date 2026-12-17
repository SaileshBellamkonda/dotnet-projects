# Workflow Authoring Guide: retries, entities, registration and a worked example

## 4. Retries

`StepRetryPolicy` (`StepRetryPolicy.cs`) configures a retryable call:

| Member | Default | Meaning |
|---|---|---|
| `FirstRetryInterval` (ctor) | none | Wait before the second attempt. |
| `MaxAttempts` (ctor) | none | Total attempts, first one included; `1` means run once, no retry; there is no "never run" value. |
| `BackoffCoefficient` | `1` | Multiplier per successive wait; `1` is a fixed interval, not backoff. |
| `MaxRetryInterval` | `TimeSpan.MaxValue` | Cap on any single wait. |
| `RetryTimeout` | `TimeSpan.MaxValue` | How long the whole chain may run, measured from the first attempt. |
| `ShouldRetry` | retry everything | Predicate over the failure; **must be deterministic**; it re-runs on replay. |

Apply it with `context.CreateRetryableClient<T>(retryPolicy)`, which builds two layers of proxy: an inner
one that schedules the step via `CreateClient<T>` and an outer one that re-attempts per policy, waiting
between attempts on **durable workflow timers**, "so retry state is persisted and survives replay and worker restarts"
(remarks of `WorkflowRunContextExtensions.CreateRetryableClient`):

```csharp
// shape drawn from the doc example of WorkflowRunContextExtensions.CreateRetryableClient
StepRetryPolicy retryPolicy = new(TimeSpan.FromSeconds(5), maxAttempts: 3)
{
    BackoffCoefficient = 2,
    MaxRetryInterval = TimeSpan.FromMinutes(1),
};

IMySteps client = context.CreateRetryableClient<IMySteps>(retryPolicy);
string result = await client.MyStepAsync(input).ConfigureAwait(true);
```

The loop itself (`Internal/StepRetry.cs`) is `internal`, so authoring code never calls it directly; only reached
through `CreateRetryableClient`, `context.RetryAsync`, and `context.CreateRetryableSubWorkflowAsync`. Two things
worth knowing about its behavior: a failure whose `FailureDetails.IsNonRetriable` is `true` (§2's
`StepFailureException`) stops the chain immediately rather than spending the remaining attempts and timers on a
guaranteed failure (`StepRetry`); and the delay compounds as `FirstRetryInterval × BackoffCoefficient^attempt`,
capped at `MaxRetryInterval` and **saturating** rather than overflowing into an out-of-range `DateTime`
(`StepRetry`).

Rewinding a failed instance runs again only what stopped it: a failure the workflow caught and carried on from stays
in history, and the catch branch replays as it did (the rule is in `engine-and-storage.md`). Rewinding an instance whose
retried call failed does not run the attempts already followed up again either: they stay in
history as failures. The call does start over: the attempt run again counts as the first, with the policy's full number
of attempts, its first interval, and `RetryTimeout` measured from the rewind. This needs delays recorded with the attempt
they follow (`TimerCreatedRecord.RetryAttempt`). A run whose delays were recorded without it runs only the last attempt
again, and if that fails the policy is spent. A call that failed on its first attempt has no delay yet: it gets every
attempt, but `RetryTimeout` is still measured from the original start. Of nested retries, each loop that had already
waited starts over. `NewGuid` returns the same values as before the rewind, so a service that de-duplicates on one
treats the step run again as the request it already saw.

A finished run can also be run again from one of its steps (`IWorkflowClient.RerunFromAsync`; the rules are in
`engine-and-storage.md`). Everything from there runs again, side effects included, retry loops get their budget back,
and `NewGuid` keeps its values, as after a rewind.

### Retrying a sub-workflow

`context.CreateRetryableSubWorkflowAsync<TResult>(name, version, instanceId, input, retryPolicy)` applies the same
policy to a sub-workflow instead of a step. A retried sub-workflow needs a fresh instance id per attempt: reusing
an explicit id would collide with the first attempt's own (terminal) instance and hang the parent waiting on it,
so the first attempt uses `instanceId` as given and attempt *k* ≥ 2 uses `"{instanceId}:attempt-{k}"` instead. A
`null` `instanceId` needs no such mangling, since `CreateSubWorkflow` already auto-generates a fresh one per attempt.
A further overload takes `SubWorkflowOptions` after the retry policy and applies them to every attempt; without it each
attempt is hidden.

The id each attempt uses is checked against the instance id rule, and the `:attempt-{k}` suffix (at least 10
characters) counts toward the 255-character limit. An `instanceId` of 250 characters passes the first attempt and makes
the second throw `ArgumentException`; leave room for the suffix, or pass `null`.

For anything the two convenience wrappers don't cover (most usefully a `CreateSubWorkflow` call with a
caller-generated instance id of its own), `context.RetryAsync(retryPolicy, call)` retries any re-runnable,
deterministic call directly.

Inside a `ShouldRetry` predicate (or anywhere else a caught exception's structured detail is needed),
`exception.GetFailureDetails()` returns the right `FailureDetails` regardless of how the exception arrived:
`StepFailedException`/`SubWorkflowFailedException`'s own attached details when present, or
`FailureDetails.FromException` otherwise, so a predicate can call `exception.GetFailureDetails().IsCausedBy<HttpRequestException>()`
uniformly instead of special-casing which wrapper it might be looking at.

## 5. Writing an entity

Override `protected abstract Task<object?> ExecuteOperationAsync(string operationName, string? input)`
(`EntityBase.ExecuteOperationAsync`): read and write the protected `State` property directly; whatever it holds when the
method returns is what gets committed, and `null` deletes the entity. An unrecognized `operationName` should
throw, since a silent no-op against a durable value is far harder to diagnose than a failure the caller observes.

Mark the class `[Entity(Name = "...")]` (`Attributes/EntityAttribute.cs`). Unlike `[Workflow]`/`[Step]`, there is
**no version**: "an entity's address is `@name@key` and has nowhere to carry one"
(remarks of `IWorkflowWorkerBuilder.AddEntity`), and `Name` is required rather than defaulted from the CLR type,
because "an entity's wire name outlives the class that implements it, and a convenience default silently turns a
rename or a namespace move into an addressing change no compiler can catch." (remarks of `EntityAttribute`).

**Names and ids follow the [instance id rule](rest-api-and-clients.md#instance-ids-and-entity-keys-in-addresses).**
`AddEntity` throws `ArgumentException` for a name outside it: one with `@`, or longer than 252 characters, included. Inside an operation, the id given to the
context's `SignalEntity`, or to its `StartWorkflow` when one is given, is checked at the call: a bad one throws
`ArgumentException`, so that operation fails alone. Its state change and what it asked to send are discarded, and the
rest of the batch runs. **Breaking:** both were accepted before.

The repo's one real worked entity; see §7 for its calling workflow:

```csharp
// test/workflow/Api/Integration/EntityRoundTripWorkflow.cs (CounterEntity), trimmed
[Entity(Name = "counter")]
internal sealed class CounterEntity : EntityBase<CounterState>
{
    protected override Task<object?> ExecuteOperationAsync(string operationName, string? input) => operationName switch
    {
        "add" => Add(input),
        "delete" => Delete(),
        _ => throw new InvalidOperationException($"Unknown operation '{operationName}'."),
    };

    private Task<object?> Add(string? input)
    {
        State ??= new CounterState();
        State.Value += int.Parse(input!, CultureInfo.InvariantCulture);
        return Task.FromResult<object?>(State.Value);
    }

    private Task<object?> Delete()
    {
        State = null; // deletes the entity — "has no state" and "does not exist" are the same condition
        return Task.FromResult<object?>(null);
    }
}
```

### Calling an entity from a workflow

Three primitives, all on `WorkflowRunContext` (raw form) or `WorkflowEntityExtensions` (the addressed,
name+key form a workflow actually calls):

- **`SignalEntity(entityName, entityKey, operationName, input?)`**: fire-and-forget; creates the entity if it
  doesn't exist yet; replay-safe (recorded in history, so replay doesn't resend it)
  (`WorkflowEntityExtensions.SignalEntity`).
- **`SignalEntityAt(entityName, entityKey, operationName, deliverAt, input?)`**: a durable delayed signal;
  compute `deliverAt` from `context.CurrentUtcDateTime`, never the wall clock (`WorkflowEntityExtensions.SignalEntityAt`).
  Code outside a workflow signals with `IWorkflowClient.SignalEntityAsync(instanceId, operationName, input,
  deliverAt?)`, where `instanceId` is `EntityInstanceId.Format(entityName, entityKey)`; it too creates the entity.
  `EntityInstanceId.Format` refuses an entity name or key outside the instance id rule (the name has no `@` and at most
  252 characters, the key may hold one, and the whole `@name@key` is at most 255, so with the name `counter` a key is at
  most 246),
  and so does `SignalEntityAsync` for the id it is given: both throw `ArgumentException`, with `ParamName` `instanceId`
  from the client call even when the fault is in the name or key inside the id.
- **`CallEntityAsync<TResult>(entityName, entityKey, operationName, input?)`**: blocking; parks the workflow
  until the entity replies. "Reach for the signal unless the reply actually changes what this workflow does
  next — a workflow that waits is a workflow that can be kept waiting." (remarks of `WorkflowEntityExtensions.CallEntityAsync`).
  **An entity operation must never call back into the workflow calling it**: one claim covers an entity's whole
  batch, so a callback would hold the lease until it lapsed, "a deadlock that resolves itself into a livelock."
  (remarks of `WorkflowEntityExtensions.CallEntityAsync`).
- **`LockEntitiesAsync(params (string Name, string Key)[] entities)`**: exclusive access to several entities at
  once, atomically; returns `IAsyncDisposable`. **Inside the section, call entities, never signal them**: "a
  signal carries no sender, so a locked entity cannot tell the holder's signal from anyone else's and defers them
  all — including the holder's own." (remarks of `WorkflowEntityExtensions.LockEntitiesAsync`). Locks are acquired in a
  canonical order the engine sorts once, so "two workflows locking overlapping sets cannot deadlock against each
  other" (remarks of `WorkflowEntityExtensions.LockEntitiesAsync`). If one entity cannot take the lock, the call throws
  `EntityCallFailedException` and the locks it had already taken are released.

### `await using` is load-bearing, not a style preference

Always release a lock scope with `await using`. The workflow UI's run graph
([`docs/guide/ui/workflow-screens.md` §6](../ui/workflow-screens-detail-page-and-run-graph.md#6-run-graph)) depends on
every real call site doing so: `EntityLockReleased` carries no id correlating it to the specific lock it closes
(`LockedBy` is just the calling instance's own id, constant across its whole history), so the graph takes a release
to close the most recently granted lock. That is correct for the idiomatic `await using (await
context.LockEntitiesAsync(...))` pattern, which C# disposes in strict LIFO order; a workflow releasing locks it
holds in bare local variables out of order is drawn wrongly. A real call site, from §7's worked example:

```csharp
await using (ConfiguredAsyncDisposable @lock = (await context.LockEntitiesAsync(("counter", input.EntityKey)).ConfigureAwait(true)).ConfigureAwait(true))
{
    // a call, not a signal — a locked entity defers every signal, including the holder's own
    await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 1).ConfigureAwait(true);
}
```

## 6. Registration

`AddWorkflowWorker(this IServiceCollection, Action<IWorkflowWorkerBuilder>? configure = null, string? serviceKey = null, Action<WorkflowWorkerOptions>? configureOptions = null)`
(`WorkflowServiceCollectionExtensions.cs`) registers the hosted service that runs dispatch and builds a
`WorkflowWorker` singleton from whatever the callback registers on `IWorkflowWorkerBuilder`
(`Builder/IWorkflowWorkerBuilder.cs`). Besides `Services` and the three dispatcher-middleware registrations it exposes:

- **`AddWorkflow(factory, name, version)`**
- **`AddStep(factory, name, version)`**
- **`AddStep(factory, name, version, owner)`**: a default member (a builder of your own that does not override it
  forwards to the three-argument form). The worker's builder records the owner and refuses, at the call and naming both,
  a name and version that is registered twice when at least one of the two registrations names an owner; two
  registrations without an owner are refused when the worker is built.
- **`AddEntity(factory, name)`**: no `version` parameter, and a name outside the instance id rule is refused; see §5.

Reflection-based sugar sits on top of these, used whenever the class or interface is already annotated:

- `AddAnnotatedWorkflowsFrom(Type)` reads `[Workflow(Name, Version)]` off a concrete `WorkflowDefinition` type
  (`WorkflowWorkerBuilderExtensions.AddAnnotatedWorkflowsFrom`).
- `AddAnnotatedStepsFromInterface<TService>()` / `(Type)` reads `[Step]` off an interface's methods, those of the
  interfaces it extends included, and registers each with a `MethodStep` that takes its `IPayloadSerializer` from the
  container (`WorkflowWorkerRegistrationExtensions.AddAnnotatedStepsFromInterface`). An inherited step runs on the
  service registered for the interface you name. Register an interface or the one that extends it, not both: a name and
  version registered twice is refused when the worker is built.
- `AddAnnotatedFrom(Assembly)` scans a whole assembly for both shapes at once
  (`WorkflowWorkerRegistrationExtensions.AddAnnotatedFrom`). A step that an interface of the assembly declares is
  registered once, through that interface, however many others extend it; an open generic interface is skipped, and the
  one that closes it registers its steps.
- Entities have **no** assembly-scan sugar; call `AddEntity(factory, name)` explicitly, once per entity type,
  because the wire name must never be silently defaulted from the CLR type name (§5).

An approval gate is not a worker registration: `AddWorkflowApprovalGate` is its own opt-in call, in this host or
another (`docs/dev/workflow/engine-and-storage.md` §5).

**Retention cleanup.** The engine ships a workflow that removes finished instances older than a maximum age.
`AddWorkflowMaintenanceSteps()` registers its purge step (`Workflow/Purge` `V1`) and `AddCleanupWorkflow()` registers
the workflow itself. Register both. This is for a worker without a service key: the workflow schedules the step without
one, and the unkeyed step purges the unkeyed store. A host with keyed workers uses `AddWorkflowStoreMaintenance`, below.
Nothing starts the workflow for you; start one instance, with a fixed id:

```csharp
builder.Services.AddWorkflowWorker(worker => worker
    .AddWorkflowMaintenanceSteps()
    .AddCleanupWorkflow());

// Once, through IWorkflowClient:
try
{
    await client.StartWorkflowAsync(
        "workflow-cleanup",
        WorkflowConstants.WORKFLOW_CLEANUP_NAME,
        WorkflowConstants.WORKFLOW_CLEANUP_VERSION_2,
        new CleanupWorkflowV2Input { MaxAge = "P30D" },
        cancellationToken);
}
catch (WorkflowInstanceAlreadyExistsException)
{
    // Already started (namespace GoldBull.Workflow.Store.Exceptions).
}
```

`MaxAge` (default `P7D`) and `Frequency` (default `PT30M`) are ISO 8601 durations, and `Limit` (default 50) is the
number of instances one purge removes. The age counts from when the instance finished, and only `Completed`, `Failed`,
`Canceled`, `Terminated` and `ContinuedAsNew` executions are removed. A purge cannot be undone. The workflow continues
as new and keeps running until you terminate it.

Without a workflow, `AddWorkflowStoreMaintenance(configure, serviceKey)` with `TerminalRetention` purges from a hosted
service, and takes a service key ([store and observability](store-and-observability.md#5-the-iworkflowstore-spi)). Its
other `WorkflowStoreMaintenanceOptions` are `Interval` (1 hour), `InitialDelay` (1 minute), `RunStoreMaintenance`
(`true`), `PurgeBatchSize` (500), `MaxPurgeBatchesPerRound` (20) and `PurgeStatuses` (every terminal status).

Tuning (concurrency, dispatcher counts, timeouts, renewal band, `MaxDeliveryAttempts`, retry backoff,
instance-count metrics) is configured through `WorkflowWorkerOptions` rather than `IWorkflowWorkerBuilder`:
`AddWorkflowWorker`'s `configureOptions` parameter, or the ordinary `services.Configure<WorkflowWorkerOptions>(name,
...)` pipeline (bindable from a configuration section), registered as *named* options under the same
`serviceKey` a multi-hub host uses for the worker itself. Every value defaults to what a directly-constructed
`WorkflowWorker`'s own properties already default to, and misconfiguration (a zero concurrency limit, an inverted
renewal band, ...) fails host startup outright via `ValidateOnStart` rather than surfacing later as a dispatch-time
symptom.

| `WorkflowWorkerOptions` | Default | What it sets |
|---|---|---|
| `MaxConcurrentWorkflows`, `MaxConcurrentSteps`, `MaxConcurrentEntities` | 20 each | The work items of each kind run at once. |
| `WorkflowDispatcherCount`, `StepDispatcherCount`, `EntityDispatcherCount` | 1 each | The independent fetch loops of each kind. |
| `GracefulStopTimeout` | 30 seconds | How long a stop waits for work in flight. |
| `MinRenewalInterval`, `MaxRenewalInterval`, `RenewalSafetyMargin` | 5, 30 and 30 seconds | When claims are renewed. |
| `MaxDeliveryAttempts` | 10 | Claims of one work item before it is failed; 0 removes the cutoff. |
| `MaxBackoff` | 1 minute | The longest backoff of a dispatch loop. |
| `RetryDelayBase`, `RetryDelayMax` | 1 second, 5 minutes | The retry delay of a failing work item. |
| `CollectInstanceCountMetrics`, `InstanceCountRefreshInterval` | `false`, 30 seconds | The gauge of instances by status. |
| `CaptureLogs` | `true` | Keep what workflows and steps log in the store. |
| `MaxLogEntryBytes`, `MaxLogEntriesPerExecution` | 32 KiB, 10,000 | The limits of the kept logs. |
| `PublishRegistry`, `HeartbeatInterval`, `WorkerId` | `true`, 30 seconds, host name and process id | The worker registry. |

The REST API and the dispatching worker are separate composition roots in this architecture: typically two
processes pointed at the same store and task hub, not one. `samples/Web/WorkflowApi/Program.cs` is the
control-plane side: it wires `AddWorkflowApi`/`AddPostgreSqlWorkflowStore`/`AddWorkflowClient` (per configured
task hub) but never calls `AddWorkflowWorker`. `Apps.Workflow.Server/Program.cs` is neither host: it wires the UI
shell and the workflow screens (`AddUiShell`, `AddUiShellServer`, `AddWorkflowUi`,
[`workflow-screens.md`](../ui/workflow-screens.md)) and talks to a REST API deployment as an HTTP client, never touching a storage
provider directly. The registration sequence of `samples/Web/WorkflowApi/Program.cs` is shown in [hosting the REST API](rest-api-and-clients-hosting-and-the-refit-client.md#5-hosting-it).

`samples/Web/WorkflowWorker/Program.cs` is the real worker host, closing the loop `Web.WorkflowApi` starts. It
reaches its store over HTTP rather than a direct database connection (`AddHttpWorkflowStore` against an
admin-issued API key), but the registration shape (`AddWorkflowClient` then `AddWorkflowWorker`) is identical
against `AddPostgreSqlWorkflowStore`:

```csharp
// samples/Web/WorkflowWorker/Program.cs, BuildHost, trimmed; Main runs the host it returns
HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.AddHttpWorkflowStore(store =>
{
    store.BaseAddress = options.BaseAddress;
    store.HubName = options.HubName;
    store.ApiKey = options.ApiKey;
});
builder.Services.AddWorkflowClient();
builder.Services.AddWorkflowWorker(worker => worker
    .AddAnnotatedWorkflowsFrom(typeof(EchoWorkflow))
    .AddAnnotatedWorkflowsFrom(typeof(PurchaseApprovalWorkflow)));

return builder.Build();
```

For a worker that also hosts a durable entity, `test/workflow/Api/Integration/EntityRoundTripTests.cs`'s own
worker-host fixture shows the shape against `AddPostgreSqlWorkflowStore` directly:

```csharp
// test/workflow/Api/Integration/EntityRoundTripTests.cs (BuildWorkerHost), trimmed
private IHost BuildWorkerHost(string hubName)
{
    HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
    builder.Services.AddSingleton(fixture.DataSource);
    builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = hubName);
    builder.Services.AddWorkflowClient();
    builder.Services.AddWorkflowWorker(workerBuilder =>
    {
        workerBuilder.AddAnnotatedWorkflowsFrom(typeof(EntityRoundTripWorkflow));
        workerBuilder.AddEntity(_ => new CounterEntity(), "counter");
    });

    return builder.Build();
}
```

### Starting an instance with options

`IWorkflowClient.StartWorkflowAsync` has a six-parameter overload that takes a `StartWorkflowOptions`
(`Engine/StartWorkflowOptions.cs`) alongside the usual `instanceId`/`name`/`version`/`input`; the plain
five-parameter overload delegates to it with `options: null`, so every existing call site keeps working
unchanged.

```csharp
await client.StartWorkflowAsync(
    instanceId: "order-42",
    name: nameof(OrderWorkflow),
    version: "V1",
    input: order,
    options: new StartWorkflowOptions
    {
        Tags = new Dictionary<string, string> { ["customer"] = "acme", ["region"] = "eu" },
        StartAt = DateTime.UtcNow.AddMinutes(5),
        ReuseIfStatus = WorkflowStatus.Failed,
        Deadline = DateTime.UtcNow.AddHours(1),
        IsHidden = true,
    },
    cancellationToken);
```

- **`Tags`**: up to 64 entries, queryable later via the REST list/count endpoints' `tag=key:value` filter
  ([`docs/guide/workflow/rest-api-and-clients.md` §2](rest-api-and-clients.md#2-endpoint-surface)). Each key is 1-128 characters and may not contain `:` (that
  character is reserved by the filter's own `key:value` syntax); each value is at most 1,024 characters. A
  violation throws `ArgumentException` from the starting call itself, before anything reaches the store.
- **`StartAt`**: a UTC instant to defer the instance's first dispatch until. The instance exists immediately
  (readable, `Pending`) but is not claimable by any worker until that instant; a control message sent before
  then (terminate, suspend, resume, a raised event) is held and applied once the instance's first turn actually
  runs, at or after the scheduled instant; it is not dropped and does not apply early.
- **`ReuseIfStatus`**: replaces an existing same-id instance if, and only if, it is currently in this status.
  Must be a terminal status (`WorkflowStatusExtensions.IsTerminal`: `Completed`/`Failed`/`Canceled`/`Terminated`)
  or the call throws `ArgumentException`: replacing a `Running`, `Pending`, or `Suspended` instance would
  destroy history a live claim may still be replaying from. Structurally requires an explicit `instanceId`, since
  only the id-taking overload accepts `StartWorkflowOptions` at all.
- **`Deadline`**: see "Execution deadline" above. Equivalent to the body calling `context.SetDeadline(deadline)`
  as its first statement; applies only to this instance's first execution generation, not carried across a
  `ContinueAsNew`.
- **`IsHidden`**: starts the instance hidden (`false` by default), which unlike the deadline it keeps for good. A
  hidden instance is left out of lists unless they ask for it and is still reachable by its id.

### Custom payload serializer

Every **user payload** the engine stores or hands back goes through one `IPayloadSerializer`
(`GoldBull.Workflow.Serializing`, `Abstractions/Serializing/IPayloadSerializer.cs`): workflow input, output and custom
status; step arguments and results (`MethodStep`, `StepBase`); entity state and replies (`EntityBase`); signals and
events; sub-workflow inputs; and the inputs `IWorkflowClient` starts a workflow or raises an event with, including the
client behind `AddWorkflowMaintenanceSteps`. `AddWorkflowWorker` and `AddWorkflowClient` register
`JsonPayloadSerializer` with `TryAddSingleton`, so registering your own singleton replaces it, before or after them:

```csharp
// Decorates the default JSON serializer: the payload text is unchanged, only the size limit is new.
public sealed class SizeLimitedPayloadSerializer(int maxLength) : IPayloadSerializer
{
    public string? Serialize(object? value) => Serialize(value, formatted: false);

    public string? Serialize(object? value, bool formatted)
    {
        string? text = JsonPayloadSerializer.Default.Serialize(value, formatted);
        return text is null || text.Length <= maxLength
            ? text
            : throw new InvalidOperationException($"Payload is {text.Length} characters; the limit is {maxLength}.");
    }

    public object? Deserialize(string? data, Type type) => JsonPayloadSerializer.Default.Deserialize(data, type);
}

builder.Services.AddSingleton<IPayloadSerializer>(new SizeLimitedPayloadSerializer(1_000_000));
```

The contract an implementation must honour:

- **Singleton, thread-safe, stateless.** One instance is resolved from the root provider and shared by every worker and
  client; scoped and transient lifetimes are unsupported. Keyed workers and clients (`serviceKey`) share the non-keyed
  instance.
- **Null handling.** `null` in gives `null` out; `null` or empty text deserializes to `null`; a `null` `type` throws
  `ArgumentNullException`. A top-level `PreSerializedPayload` is returned as its `Text`, unchanged. `WorkflowClient`
  already unwraps one before calling the serializer, so an instance started through the REST API stores the caller's
  exact bytes.
- **The text must stay JSON.** `MethodStep` parses its argument array with `JsonNode` and hands each element to the
  serializer as JSON text, the REST API stores the caller's raw JSON, and the Data and Http step libraries read
  payloads as JSON. A serializer that emits another format is unsupported.
- **Precedence in authored classes.** `WorkflowBase`, `StepBase` and `EntityBase` take the serializer from their run
  context (the worker's); a serializer passed to their protected constructor wins; with neither (a unit test that builds
  one directly), `JsonPayloadSerializer.Default` applies.

What it does **not** touch: history events, message envelopes, failure details, tags, entity status tokens and the HTTP
store's transport always use the fixed wire format (`JsonPayloadSerializer.Default`), so history stays readable whatever serializer is plugged in (see
[`workflow/store-and-observability.md` section 5](store-and-observability.md#5-the-iworkflowstore-spi)). The `TerminateAsync` reason is
stored as a raw string, as before. Payload text carries no format marker, so after changing the serializer on a store
that already holds instances, their old input, output and state strings are readable only with the old serializer.

## 7. Worked example: `EntityRoundTripWorkflow`

`EntityRoundTripWorkflow` (`test/workflow/Api/Integration/EntityRoundTripWorkflow.cs`) is, per its own
remarks, "the only workflow anywhere in this repo that touches a durable entity at all", written so a real
integration test (`EntityRoundTripTests`, §6) has something to drive through the REST API's read-only entity
surface. It is the most complete real illustration of input → entity interaction → output this codebase has; the
step-calling idiom (`context.CreateClient<T>()`) is shown separately in §3 via `CleanupWorkflowV2`, since no
single real workflow in this repo currently combines step scheduling and entity operations in one body.

```csharp
// test/workflow/Api/Integration/EntityRoundTripWorkflow.cs, trimmed
[Workflow(Name = nameof(EntityRoundTripWorkflow), Version = "V1")]
internal sealed class EntityRoundTripWorkflow : WorkflowBase<EntityRoundTripInput, EmptyResult>
{
    protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EntityRoundTripInput input)
    {
        // Signal then call: the reply from the call proves the signal already landed (5 + 10 = 15), since a
        // batch claimed together is applied in send order.
        context.SignalEntity("counter", input.EntityKey, "add", 5);
        await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 10).ConfigureAwait(true);

        await using (ConfiguredAsyncDisposable @lock = (await context.LockEntitiesAsync(("counter", input.EntityKey)).ConfigureAwait(true)).ConfigureAwait(true))
        {
            // A call, not a signal — a locked entity defers every signal, including the holder's own.
            await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 1).ConfigureAwait(true);
            await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(8), true).ConfigureAwait(true);
        }

        context.SignalEntity("counter", input.EntityKey, "delete");
        return new EmptyResult();
    }
}
```

Reading it end to end: `EntityRoundTripInput.EntityKey` (a plain `BaseInput` with one required property) selects
which `CounterEntity` instance to exercise: `SignalEntity`/`CallEntityAsync`'s `entityKey` argument becomes the
`key` half of `EntityInstanceId.Format("counter", entityKey)`'s `@counter@{key}` address (`EntityInstanceId.Format`).
The first `SignalEntity` creates the entity (it didn't exist yet; a signal to an unaddressed entity creates it,
per `WorkflowEntityExtensions.SignalEntity`); the awaited `CallEntityAsync` afterward both adds `10` and, by
returning `15`, proves the fire-and-forget signal already landed first. The `await using` lock then serializes a
third `add` against any other caller, releasing automatically (LIFO, as §5 explains, even though this workflow
only ever holds one lock at a time) before the closing `SignalEntity("delete")` sets `CounterEntity.State` to
`null`, deleting the entity. `EmptyResult` (`EmptyResult`) is this repo's stock "no output" result type for
a workflow whose caller only cares that it completed.

## 8. Related docs

- [`docs/guide/workflow/rest-api-and-clients.md`](rest-api-and-clients.md): the REST API a client uses to start/observe/
  control a workflow instance and read (never signal or call) an entity, and the Refit client that consumes it.
- `docs/dev/workflow/engine-and-storage.md`: dispatcher/executor internals, the storage
  provider, and the SQL schema this authoring surface ultimately persists to.
- [`docs/guide/ui/workflow-screens.md`](../ui/workflow-screens.md): the Blazor screens, including the run graph whose lock nodes
  depend on `await using` (§6).
- `docs/dev/architecture.md`: the product/tier dependency rules `Workflow` and its consumers
  follow.
