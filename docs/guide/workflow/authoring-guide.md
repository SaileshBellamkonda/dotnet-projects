# Workflow Authoring Guide

> **Scope**: how to write a workflow, a step, and a durable entity against this repo's first-party Workflow
> engine (`Workflow`, `src/workflow/Workflow/` — the storage SPI and wire model live in `Workflow.Abstractions`) —
> a from-scratch engine, independently named from `Microsoft.DurableTask.Core` and deliberately under 10%
> API-shape overlap with it. Not covered here: the REST API and the Refit client
> ([`docs/guide/workflow/rest-api-and-clients.md`](rest-api-and-clients.md)), engine/dispatcher/storage internals
> ([`docs/dev/workflow/engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md)), the Blazor screens
> ([`docs/guide/ui/workflow-screens.md`](../ui/workflow-screens.md)), and the `Workflow.Steps.*` step libraries
> ([`docs/guide/workflow/step-libraries.md`](step-libraries.md)), whose steps are the annotated interface methods of §2.

## Table of Contents
1. [The mental model](#1-the-mental-model)
2. [Writing a step](#2-writing-a-step)
3. [Writing a workflow](#3-writing-a-workflow)
4. [Retries](#4-retries)
5. [Writing an entity](#5-writing-an-entity)
6. [Registration](#6-registration)
7. [Worked example: `EntityRoundTripWorkflow`](#7-worked-example-entityroundtripworkflow)
8. [Related docs](#8-related-docs)

---

## 1. The mental model

Three authoring roles, each a typed façade over one of the engine's own untyped `*Definition` types — the
boundary that lets the engine deal only in the serialized strings it persists and replays, while an author deals
in their own types (the remarks of `WorkflowBase<TInput, TResult>`, mirrored by those of `StepBase` and `EntityBase`):

- **A workflow** (`WorkflowBase<TInput, TResult> : WorkflowDefinition`) orchestrates. Its `ExecuteAsync` body is
  **replayed** — the engine reconstructs an in-flight instance's state by re-running the same method against its
  recorded history, not by loading a snapshot.
- **A step** (`StepBase<TInput, TResult> : StepDefinition`) is a scheduled unit of work a workflow calls out to.
  It is **not** replayed and runs **at least once**.
- **An entity** (`EntityBase<TState> : EntityDefinition`) is an addressable, stateful, single-writer actor.
  Structurally it is not a separate concept from a workflow: entities are ordinary workflow instances addressed
  as `@{name}@{key}` — see `EntityInstanceId.cs` (§5 below).

The conversion between an author's types and the engine's serialized strings is done by one `IPayloadSerializer` —
by default `JsonPayloadSerializer`, replaceable by registering your own (see
[Custom payload serializer](#custom-payload-serializer)).

### The determinism rule

`WorkflowBase<TInput, TResult>.ExecuteAsync` states its own constraint directly: "This method is replayed. Every
decision it makes must depend only on its input and on what it awaits from `context` — never on the clock, a
random number, a static field or an I/O call." (remarks of `WorkflowBase.ExecuteAsync`). Concretely, a workflow body must not:

- **Read wall-clock time.** Use `context.CurrentUtcDateTime` instead of `DateTime.UtcNow`. It is "sourced only
  from the batch's `TurnStartedRecord`'s `Timestamp` — never `DateTime.UtcNow` — so replaying the same history
  always yields the same value" (remarks of `WorkflowRunContext.CurrentUtcDateTime`).
- **Generate random values.** Use `context.NewGuid()` instead of `Guid.NewGuid()`. "Workflow code must never
  call `Guid.NewGuid()`. A fresh random GUID differs on every replay, so any decision made from one … silently
  diverges from the history that recorded it" (remarks of `WorkflowRunContext.NewGuid`). It is "derived from the
  execution id and a per-execution call counter", so the Nth call within an execution is stable across replays. A
  rewind and a run again keep the values; continue-as-new starts new ones.
- **Do direct I/O or call external services.** Schedule a step instead — see §2. "A workflow is replayed and must
  be deterministic; a step is not replayed, runs at-least-once, and may freely call the outside world. That is
  why I/O belongs here and never in a workflow body." (remarks of `StepBase`).

Because a step runs at least once, "a step can run twice: after a lease lapses mid-run, its message is
redelivered. A step whose effect is not idempotent needs its own guard — `WorkflowRunContext.NewGuid()` gives a
workflow a replay-stable key to pass in for exactly this." (remarks of `StepBase`).

An entity's own determinism story is stricter still, because it can't be replayed piecemeal: "`State` is
mutated, not returned. An operation reads it, changes it, and the engine commits whatever it holds afterwards.
Setting it to `null` deletes the entity" — and "a throwing operation commits nothing": state is captured in its
serialized form before the operation runs and restored verbatim if it throws (remarks of `EntityBase`).

## 2. Writing a step

There are two authoring paths, and they compile down to the same `StepDefinition.Run(StepRunContext, string?)`
the engine dispatches (`StepBase.Run`; `MethodStep.Run`).

### `StepBase<TInput, TResult>` — subclass directly

Override `protected abstract Task<TResult> RunAsync(StepRunContext context, TInput input)` (`StepBase`).
`StepRunContext` is deliberately minimal — `Instance` (the calling workflow's `WorkflowInstanceId`), a cancellation
token and the worker's `IPayloadSerializer` — because
"a step is not replayed, so it needs none of the determinism machinery `WorkflowRunContext` carries"
(remarks of `StepRunContext`). The engine's own authoring-base test suite is written entirely against a
minimal subclass, which is the shape any real one follows:

```csharp
// test/workflow/TypedAuthoringBaseTests.cs — EchoStep, trimmed
private sealed class EchoStep : StepBase<EchoInput, EchoResult>
{
    protected override Task<EchoResult> RunAsync(StepRunContext context, EchoInput input)
        => Task.FromResult(new EchoResult { Answer = input.Message.ToUpperInvariant() });
}
```

`TInput`/`TResult` must derive `BaseInput`/`BaseResult` (the type constraints of `WorkflowBase`). Both carry a free-form `AdditionalData`
bag (`BaseInput.cs`, `BaseResult.cs`). It is written as a nested `"additionalData": {…}` object (`{}` when empty) and
restored on read, so entries a step puts in its result reach the workflow; it is never `null`. It is not extension data:
unmapped top-level JSON members are ignored, not captured. Values read back are `JsonElement`s (the default
`JsonPayloadSerializer`'s representation of an `object`), not the .NET types that were put in.

### `MethodStep` — annotate an interface method

Every production step in this repo (`IWorkflowMaintenanceSteps`, the `Workflow.Steps.*` libraries and the ServiceNow
and NetTiller steps) uses this path instead of a `StepBase` subclass: no class under `src/` derives from `StepBase`. The
reason: a family of related operations reads better as one
service interface than as one class per operation. Annotate a method with `[Step(Name, Version)]`
(`Attributes/StepAttribute.cs`):

```csharp
// src/workflow/Workflow/IWorkflowMaintenanceSteps.cs, trimmed
public interface IWorkflowMaintenanceSteps
{
    [Step(Name = "Workflow/GetState", Version = "V1")]
    Task<WorkflowSnapshot?> GetWorkflowStateV1Async(
        string instanceId, string? executionId = null,
        bool clearInput = true, bool clearOutput = true);

    [Step(Name = "Workflow/Purge", Version = "V1")]
    Task<int> PurgeWorkflowsV1Async(DateTime threshold, int limit);
}
```

`MethodStep` (`Engine/MethodStep.cs`) invokes the annotated method reflectively: arguments arrive as a flat JSON
array, parsed with `JsonNode`, whose elements are deserialized positionally into the method's parameters through the
registered `IPayloadSerializer` (which also serializes the return value), so a custom serializer must keep the
payload JSON (see [Custom payload serializer](#custom-payload-serializer)). Parameters typed `StepRunContext` or
`CancellationToken` are supplied by `MethodStep` itself and consume no array position — "the caller has neither
to send … They therefore consume no array position, and a method may declare them anywhere in its signature."
(remarks of `MethodStep`).

### When to use which

Reach for `StepBase` when a step doesn't naturally belong to a shared interface, or you want direct control over
`StepRunContext`. Reach for the interface/`[Step]` path — the dominant pattern in this repo — when you have
several related operations that read naturally as one service surface; it also gets you a compile-time-checked
call site (§3) instead of a string step name at every call.

### Failing a step

Throw normally to fail — the dispatcher captures the exception into a structured `FailureDetails` the workflow
observes. Throw `Engine.Exceptions.StepFailureException` instead when the step needs to control exactly what the
workflow sees, including marking the failure `IsNonRetriable` so a retrying caller (§4) stops immediately rather
than spending its whole budget on a guaranteed failure (`StepBase.Run`; `StepFailureException`).

## 3. Writing a workflow

Override `protected abstract Task<TResult> ExecuteAsync(WorkflowRunContext context, TInput input)`
(`WorkflowBase.ExecuteAsync`). The `Context` protected property mirrors what was passed in, refreshed every turn
rather than held across them — "a continue-as-new runs a genuinely new generation with its own context. Reading
a stale one would schedule work against a generation that has ended." (remarks of `WorkflowBase.Context`).

### Scheduling steps

The engine's raw primitive is `context.ScheduleStep<TResult>(name, version, parameters)`
(`WorkflowRunContext.ScheduleStep`), but the idiomatic call site is a typed proxy: `context.CreateClient<T>()`
turns an interface annotated with `[Step]` into a proxy whose method calls become `ScheduleStep` invocations —
"that removes the need for string-based step names and hand-written parameter serialization at every call site."
(remarks of `WorkflowRunContextExtensions`). The repo's own cleanup workflow shows the real shape:

```csharp
// src/workflow/Workflow/CleanupWorkflowV2.cs, trimmed
IWorkflowMaintenanceSteps steps = context.CreateClient<IWorkflowMaintenanceSteps>();
...
purgeCount = await steps.PurgeWorkflowsV1Async(cursor, input.Limit).ConfigureAwait(true);
```

### Step timeouts

`StepCallOptions` tunes a `CreateClient<T>` proxy: `context.CreateClient<T>(new StepCallOptions { ... })` is a
separate overload from the plain `CreateClient<T>()`, not optional parameters on it, so an existing call with no
options keeps resolving unambiguously (`WorkflowRunContextExtensions.cs`).

| Option | Meaning |
|---|---|
| `AttemptTimeout` | How long a single attempt may run before the **worker** fails it as timed out. Carried onto the schedule as `StepScheduleOptions.AttemptTimeout`; a step that exceeds it fails with `StepTimeoutException` (`Engine/Exceptions/StepTimeoutException.cs`), retriable like any transient failure. |
| `TotalTimeout` | How long the call may take **across every attempt and retry combined**. Enforced by racing a durable timer against the whole call — including whatever `Retry` does underneath — and throwing `StepDeadlineExceededException` if the timer wins (`Engine/Exceptions/StepDeadlineExceededException.cs`). The step itself is not canceled: it already carries real dispatched work, so only the workflow's *wait* is abandoned, and the step's eventual result is discarded. |
| `Retry` | A `StepRetryPolicy` to wrap every call with — see §4. |

```csharp
IWorkflowMaintenanceSteps steps = context.CreateClient<IWorkflowMaintenanceSteps>(new StepCallOptions
{
    AttemptTimeout = TimeSpan.FromSeconds(30),
    TotalTimeout = TimeSpan.FromMinutes(5),
});
```

Both timeouts are cooperative on the worker side: a step that ignores its own `CancellationToken` keeps running
past `AttemptTimeout`, and a step still in flight when `TotalTimeout` fires keeps running after the workflow has
given up on it.

### Sub-workflows

`context.CreateSubWorkflow<TResult>(name, version, instanceId, input)` creates a child instance and awaits its
result; pass `instanceId: null` to auto-generate one (`WorkflowRunContext.CreateSubWorkflow`).

**Ids sent to follow the instance id rule.** An instance id is made of Unicode letters, combining marks and decimal
digits of any script, plus `-`, `_`, `:` and `@`, and is at most 255 characters
(the [REST guide](rest-api-and-clients.md#instance-ids-and-entity-keys-in-addresses) has the whole rule). A child's id, the
target of `SendEvent`, the target of `CallEntity` and each id passed to `LockEntities` are checked inside the workflow,
before any action is recorded, and one that breaks the rule throws `ArgumentException` (`ParamName` `instanceId`, or
`instanceIds` for a lock) from the call. The check runs the same way on every replay, so the workflow fails at the same
call each time. A generated child id and a GUID always pass.

**A sub-workflow is hidden by default**: lists, counts, trends and recent runs leave it out unless they ask for hidden
instances. It is still returned by its id and among the children of its parent, and the worker's instance-count metric
counts it. To create a visible one, pass options:

```csharp
OrderResult result = await context.CreateSubWorkflow<OrderResult>(
    "ShipOrder", "V1", instanceId: null, order, new SubWorkflowOptions { IsHidden = false });
```

The flag belongs to the instance from its creation: replay does not compare it with the history, so changing the options
of a call does not change a child that was already created. A rewind and continue-as-new keep it. A sub-workflow cannot
itself be restarted or run again from a task: that is done on the workflow that created it. A top-level instance started
hidden (`StartWorkflowOptions.IsHidden`) keeps the flag through a restart over the REST API and a run again from a task
too. A context of your own that derives from `WorkflowRunContext` has to override the overload with options to honor
them.

### Timers

`context.CreateTimer<T>(fireAt, state, cancellationToken)` is a **durable** timer — the wait survives a worker
restart, unlike `Task.Delay`. Always compute `fireAt` from `context.CurrentUtcDateTime`, never the wall clock.
Real example, also showing the pattern of skipping a timer that has already elapsed:

```csharp
// src/workflow/Workflow/CleanupWorkflowV2.cs, trimmed
DateTime waitUntil = cursor.Add(maxAge);
if (waitUntil > context.CurrentUtcDateTime)
{
    await context.CreateTimer(waitUntil, true).ConfigureAwait(true);
}
```

### Execution deadline

`context.SetDeadline(deadline)` fails the execution with `ExecutionDeadlineExceededException` the instant
`deadline` (a UTC `DateTime`) passes, regardless of what the body is doing or blocked on at the time — unlike a
step timeout or a `ReceiveEvent` timeout, which race one specific call, a deadline races the whole execution.
Under the hood it is an ordinary durable timer, so it survives a worker restart the same way `CreateTimer` does.
It returns synchronously and is fire-and-forget, like `SendEvent` — there is nothing to await. Calling it again
before the deadline fires simply replaces it; the superseded timer becomes inert. A deadline does not carry
across a `ContinueAsNew` — the next generation has none until it calls `SetDeadline` again.

`StartWorkflowOptions.Deadline` sets an initial deadline for an instance's first execution generation before its
body ever runs — equivalent to the body calling `context.SetDeadline(deadline)` as its very first statement:

```csharp
await client.StartWorkflowAsync(
    instanceId,
    "PaymentFlow",
    version: null,
    input,
    new StartWorkflowOptions { Deadline = DateTime.UtcNow.AddHours(1) }).ConfigureAwait(false);
```

### Continue-as-new

`context.ContinueAsNew(input, newVersion = null, carryUnreceivedEvents = false, carryVersions = false)` requests
that, once the current execution finishes, the instance continues as a fresh execution generation — the mechanism
a long-running loop uses to avoid unbounded history growth. `CleanupWorkflowV2` uses it to keep its purge cursor
going indefinitely (`CleanupWorkflowV2.ExecuteAsync`; `WorkflowRunContext.ContinueAsNew`). See "Awaitable
events" below for `carryUnreceivedEvents`, and "Versioning a running workflow" below for `carryVersions`.

### Versioning a running workflow

`context.GetVersion(versionKey, currentVersion)` returns a version value that is pinned the first time this
execution ever evaluates `versionKey`, then replayed unchanged for the rest of that execution's life — even
across a deployment that changes what the call site passes as `currentVersion`. Unlike every other primitive
here, it returns synchronously: a workflow branches on it immediately, so the value has to already be known
before the body runs rather than something the body can await.

The intended use is safely changing a running workflow's code:

```csharp
string version = context.GetVersion("payment-flow", "v2");
if (version == "v1")
{
    await context.ScheduleStep<PaymentResult>("ChargeLegacy", null, input).ConfigureAwait(true);
}
else
{
    await context.ScheduleStep<PaymentResult>("ChargeV2", null, input).ConfigureAwait(true);
}
```

An instance already in flight when this code ships keeps taking the `v1` branch for the rest of its life — its
first-ever `GetVersion("payment-flow", ...)` call, back when `currentVersion` was still `"v1"`, already pinned
it. A newly started instance evaluates the call fresh and pins `"v2"` instead. Independent version keys are
tracked independently, so unrelated decision points in the same workflow do not interfere with each other.

Pinned values do not carry across a `ContinueAsNew` by default — the next execution generation re-evaluates
every key fresh, exactly as a brand-new instance would. Pass `carryVersions: true` to keep every currently-pinned
`(versionKey, value)` pair for the next generation instead, so a long-lived, frequently-continuing instance can
keep making the same version decision for its whole life once it has made it once.

### Global steps: `HashAsync`

A global step is a step the engine answers itself, inside the workflow turn: nothing is queued, no worker runs it and no
step record is written. `HashAsync`, an extension method of `WorkflowRunContext`, is the one there is. It returns 64
lower-case hexadecimal characters:

```csharp
string batchTag = await context.HashAsync("batch-tag").ConfigureAwait(true);
string fingerprint = await context.HashAsync("order-fingerprint", order).ConfigureAwait(true);
```

Both overloads also take a `CancellationToken`, which is checked before the call.

- **The name** tells calls apart. It is not blank, has at most 128 characters and no unpaired surrogate, and case counts.
  Give each call site its own constant; the calls of a loop share it. It appears in failure messages, so put no data and
  no secret in it.
- **What is hashed** (SHA-256): a fixed label, the instance id, the execution id, the task id of the call,
  `context.CurrentUtcDateTime`, the name and the input; the layout is in the method's XML remarks. It is not a hash of
  the input alone: the same input gives another value in another instance or at another call.
- **The input** is written as canonical JSON (RFC 8785) with fixed settings of the engine, not with your payload
  serializer; `null` is the same as no input. It is not stored.
  - Public fields count like public properties, so the elements of a tuple and the fields of a class that has no
    properties are part of the input.
  - A nested value is written by the declared type of its position (a property, a field, a collection element or a
    dictionary value). Where that type is `object`, or has `[JsonDerivedType]` configured, the value's own type is used.
    A value whose own type has members that the declared type does not write, a derived class or an implementation of
    a declared interface, is refused instead of being written without them: declare the position as `object` or hold
    the declared type. A derived value with no such member is accepted. A derived type that `[JsonDerivedType]` does not
    list, which a fallback setting would write as its base, is refused in the same way.
  - Every getter and sequence of the input is read once, so a sequence that can be read only once works.
  - `ArgumentException` also refuses a number that a JSON double cannot hold exactly (pass such a number as a string), a
    property name given twice, an unpaired surrogate (in a string, a char or a property name, also inside a
    `JsonNode`), an object cycle, nesting deeper than the serializer allows, a type the serializer cannot write, a
    member that throws when it is read and a `PreSerializedPayload` that is not valid JSON.
  - A refusal says what kind of problem the input has and quotes nothing from it: no value, no property name and no
    message of the serializer or of the member; it has no inner exception.
- **When it is computed:** by the turn that first makes the call, and recorded with that turn's checkpoint. Every later
  replay returns the recorded value, whatever the input is by then, as long as the input is accepted. The input is
  checked before the history is looked up, and a refused call takes no task id, so a changed input that is refused
  still throws on replay. A turn that is not checkpointed runs again and computes again, possibly another value:
  computing happens at least once, recording once.
- One turn computes at most 10,000 results; asking for more fails the workflow. The limit is per turn, but a rewind
  drops the values of the calls that come after the last recorded task, and the first turn of the rewound run computes
  them all again. A long run of calls and events after the last task can therefore fail the rewound run, and fails it
  again at every further rewind.

**Breaking.** An input that was accepted before may now be refused, also when a stored run replays, because the input is
checked before the recorded value is looked up. A value that is computed again for an input with tuples, public fields
or nested derived members differs from the one computed before; a value already recorded does not change.

**What it is not for.** The value holds no secret, so it is not for passwords, tokens, signatures or authentication, and
it does not hide an input that can be guessed. Nor is it an idempotency key, or anything else that must stay the same
when the call has to be made again: use `context.NewGuid()`.

**Hidden from clients, which is not a security boundary.** The REST history answers carry no global step result, so
neither do the REST client and the screens, and no option shows one; the event ids of a history skip a number for each
call. The value is stored all the same: a caller with the store permission, anyone with access to the database and the
worker's code can read it, and a workflow that logs it, returns it or passes it to a step shows it like any other value.
A host that reads stored history itself, to show or export it, passes each record through
`WorkflowGlobalSteps.RemoveResults`.

**Rewind, run again and continue-as-new.**

- A rewind that removes a failure (a timed-out approval it asks again included) or revives a failed instance drops the
  values of the calls that come after the last task the old history records, and they are computed again. It keeps the
  others. So a value that no task followed can change at a rewind.
- A [run again from a task](#4-retries) keeps the values recorded by the turns it keeps, the picked task's turn
  included, and computes the later ones again.
- Continue-as-new computes them anew.

**Changed workflow code.** A call takes a task id, as scheduling a step does:

- A call without a recorded value is computed unless a recorded task holds its place, also while a rewound history
  replays. Changed code can therefore add a call wherever it could add a step.
- The workflow fails as non-deterministic, where it cannot catch the failure, when a call is added before a recorded
  task or before a recorded value of another name, and when a call is removed and a call of another kind or name takes
  its place.
- A call added before one of the same name takes that one's value. The old call then computes a new one where no
  recorded task holds the next place, and fails the workflow where one does. Calls in a loop share a name.

Step names that start with `$global/`, in any casing, are reserved for the engine: registering a step under one throws.
A `WorkflowRunContext` of your own, such as a test double, sees `HashAsync` as a `ScheduleStep` call named
`$global/Hash` (`WorkflowGlobalSteps.HASH`) and has to answer it.

### External events

`WorkflowBase<TInput, TResult>.OnEvent(name, input)` (override this, not `HandleExternalEvent`, unless you need
the raw undeserialized payload — `WorkflowBase.HandleExternalEvent` and `OnEvent`) fires for **every** event a workflow instance
receives, whether or not anything is waiting for it. `HandleExternalEvent` is delivered synchronously, in history
order, on the same single-threaded replay timeline that drives the rest of the workflow body — the
`ReplaySynchronizationContext` that makes every `await` continuation resume "inline, on the thread driving
`Execute`… never on the .NET thread pool" (`ReplaySynchronizationContext` in `WorkflowReplayExecutor`).

### Awaitable events

`context.ReceiveEvent<T>(name, timeout = null, cancellationToken = default)` is the awaitable counterpart to
`OnEvent`: it completes with the next event of that name, or throws `EventReceiveTimeoutException` if
`timeout` elapses first (`Engine/WorkflowRunContext.cs`, `Engine/Exceptions/EventReceiveTimeoutException.cs`).
The two are not alternatives — both always run:

1. `OnEvent` fires for every event, unconditionally.
2. The **oldest** still-waiting `ReceiveEvent` call for that name (compared `OrdinalIgnoreCase`) then consumes it;
   with no waiter, the event is buffered per-name, FIFO, and the next `ReceiveEvent` for that name returns it
   immediately instead of waiting.

The names of the `ReceiveEvent` calls still waiting after a turn are what the REST API reports as the instance's
awaited events (`engine-and-storage.md`). A wait built on `OnEvent` is not among them, and a receive you stop awaiting
without canceling its token stays listed.

```csharp
try
{
    ApprovalEvent approval = await context.ReceiveEvent<ApprovalEvent>("Approved", TimeSpan.FromDays(3)).ConfigureAwait(true);
}
catch (EventReceiveTimeoutException)
{
    // no approval arrived within 3 days
}
```

Racing a `ReceiveEvent` against a `CreateTimer` with `Task.WhenAny` — the common "wait for an event or give up"
shape — is a supported author-level pattern: the losing side is abandoned once the workflow body completes, so it
never blocks the turn from checkpointing. `context.ContinueAsNew(input, newVersion = null, carryUnreceivedEvents = false, carryVersions = false)`
drops any buffered-but-unreceived events by default; pass `carryUnreceivedEvents: true` to carry them into the
next execution generation instead (`Engine/WorkflowRunContext.cs`). `carryUnreceivedEvents` only drains what was
already buffered *before* `ContinueAsNew` was called — an event that arrives *later in the same batch* always
carries over into the next generation regardless of the flag; a `ReceiveEvent` call still waiting on a name is
unaffected either way, since it holds no buffered event to drain.

### Approvals

`context.RequestApproval(groupName, description, timeout, cancellationToken)` asks a group to approve something and
waits for the answer. It returns an `ApprovalResult`: `Decision` is `Approve`, `Deny` or `TimeOut`, and `Reason` says
why — a `Deny` always has one. A timeout is an answer, not an exception.

```csharp
ApprovalResult result = await context
    .RequestApproval("purchasing", $"Order {input.OrderId} from {input.Supplier}", TimeSpan.FromDays(2))
    .ConfigureAwait(true);

if (result.Decision != ApprovalDecision.Approve)
{
    // Denied, with result.Reason, or nobody decided in time.
}
```

`samples/Web/WorkflowWorker/PurchaseApprovalWorkflow.cs` is a complete one. What a group is, and who belongs to it, is
up to whatever serves approvals; `description` should hold everything an approver needs to decide.

**An open approval behaves like a timer.** It holds this execution's completion — returning, failing from the body, or
continuing as new — until it is decided or `cancellationToken` is canceled. So cancel the token of an approval the
workflow stops caring about, such as the loser of a `Task.WhenAny`, and cancel it with `Cancel()`: `CancelAsync` runs
the callback off the workflow thread. The canceled call throws `TaskCanceledException`. A termination, an execution
deadline, any other failure the engine imposes and a purge close an open approval; a suspended instance keeps it.
A rewind keeps a granted or denied approval, while running again from a task asks again for the approvals it runs
again; the rules are in [`engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md) §2.

**The engine alone ends it at the timeout.** At the expiry it answers the workflow with `TimeOut` and refuses a decision
made after it, so an approval service never ends one itself: its gate (`IWorkflowApprovalGate`) is closed with the
approval as `TimedOut`, and cancels its own pending request there.

**Deciding** is done from outside the workflow, through `IWorkflowApprovalClient`, which `AddWorkflowClient` registers,
or through the opt-in [REST routes](rest-api-and-clients.md) and [Blazor inbox](../ui/workflow-screens.md). The client checks
nothing about who is asking, so a screen or API of your own has to. A gate (`IWorkflowApprovalGate`) is told when an
approval opens and closes ([`engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md) §5).

Before the first workflow asks for an approval:

- **Rollout order.** Apply the database schema script, then deploy the API, then every worker: a worker built before
  approvals cannot read the history a request leaves.
- **Store.** The workflow's store must keep approvals (the PostgreSQL and HTTP stores do). On any other, the turn that
  would ask fails the workflow, which no `catch` in the body sees.
- **No secrets.** The description, the reason and who decided are stored as given, in the approval and in history, and
  are readable by anyone allowed to read the workflow.
- **Store keys are fully trusted.** Whoever holds a store API key can write any history, approval results included, so
  an approval is only as trustworthy as every holder of one.
- **An accepted decision is not yet an applied one.** A concurrent cancel of the approval, or a terminate of the
  instance, can still discard it. Act on what `RequestApproval` returns, not on the answer the decider got.

### Custom status

Override `protected virtual object? OnGetStatus()` to report free-form progress. It runs after every turn,
**including replay**, so it must have no side effects (remarks of `WorkflowBase.OnGetStatus`). The returned object is
serialized with the run's `IPayloadSerializer`.

## 4. Retries

`StepRetryPolicy` (`StepRetryPolicy.cs`) configures a retryable call:

| Member | Default | Meaning |
|---|---|---|
| `FirstRetryInterval` (ctor) | — | Wait before the second attempt. |
| `MaxAttempts` (ctor) | — | Total attempts, first one included — `1` means run once, no retry; there is no "never run" value. |
| `BackoffCoefficient` | `1` | Multiplier per successive wait — `1` is a fixed interval, not backoff. |
| `MaxRetryInterval` | `TimeSpan.MaxValue` | Cap on any single wait. |
| `RetryTimeout` | `TimeSpan.MaxValue` | How long the whole chain may run, measured from the first attempt. |
| `ShouldRetry` | retry everything | Predicate over the failure; **must be deterministic** — it re-runs on replay. |

Apply it with `context.CreateRetryableClient<T>(retryPolicy)` — two layers of proxy: an inner one that schedules
the step via `CreateClient<T>` and an outer one that re-attempts per policy, waiting between attempts on
**durable workflow timers**, "so retry state is persisted and survives replay and worker restarts"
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

The loop itself (`Internal/StepRetry.cs`) is `internal` — never called directly by authoring code, only reached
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
policy to a sub-workflow instead of a step. A retried sub-workflow needs a fresh instance id per attempt — reusing
an explicit id would collide with the first attempt's own (terminal) instance and hang the parent waiting on it —
so the first attempt uses `instanceId` as given and attempt *k* ≥ 2 uses `"{instanceId}:attempt-{k}"` instead. A
`null` `instanceId` needs no such mangling, since `CreateSubWorkflow` already auto-generates a fresh one per attempt.
A further overload takes `SubWorkflowOptions` after the retry policy and applies them to every attempt; without it each
attempt is hidden.

The id each attempt uses is checked against the instance id rule, and the `:attempt-{k}` suffix (at least 10
characters) counts toward the 255-character limit. An `instanceId` of 250 characters passes the first attempt and makes
the second throw `ArgumentException`; leave room for the suffix, or pass `null`.

For anything the two convenience wrappers don't cover — most usefully a `CreateSubWorkflow` call with a
caller-generated instance id of its own — `context.RetryAsync(retryPolicy, call)` retries any re-runnable,
deterministic call directly.

Inside a `ShouldRetry` predicate (or anywhere else a caught exception's structured detail is needed),
`exception.GetFailureDetails()` returns the right `FailureDetails` regardless of how the exception arrived:
`StepFailedException`/`SubWorkflowFailedException`'s own attached details when present, or
`FailureDetails.FromException` otherwise — so a predicate can call `exception.GetFailureDetails().IsCausedBy<HttpRequestException>()`
uniformly instead of special-casing which wrapper it might be looking at.

## 5. Writing an entity

Override `protected abstract Task<object?> ExecuteOperationAsync(string operationName, string? input)`
(`EntityBase.ExecuteOperationAsync`) — read and write the protected `State` property directly; whatever it holds when the
method returns is what gets committed, and `null` deletes the entity. An unrecognized `operationName` should
throw, since a silent no-op against a durable value is far harder to diagnose than a failure the caller observes.

Mark the class `[Entity(Name = "...")]` (`Attributes/EntityAttribute.cs`). Unlike `[Workflow]`/`[Step]`, there is
**no version** — "an entity's address is `@name@key` and has nowhere to carry one"
(remarks of `IWorkflowWorkerBuilder.AddEntity`) — and `Name` is required rather than defaulted from the CLR type,
because "an entity's wire name outlives the class that implements it, and a convenience default silently turns a
rename or a namespace move into an addressing change no compiler can catch." (remarks of `EntityAttribute`).

**Names and ids follow the [instance id rule](rest-api-and-clients.md#instance-ids-and-entity-keys-in-addresses).**
`AddEntity` throws `ArgumentException` for a name outside it: one with `@`, or longer than 252 characters, included. Inside an operation, the id given to the
context's `SignalEntity`, or to its `StartWorkflow` when one is given, is checked at the call: a bad one throws
`ArgumentException`, so that operation fails alone. Its state change and what it asked to send are discarded, and the
rest of the batch runs. **Breaking:** both were accepted before.

The repo's one real worked entity — see §7 for its calling workflow:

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

- **`SignalEntity(entityName, entityKey, operationName, input?)`** — fire-and-forget; creates the entity if it
  doesn't exist yet; replay-safe (recorded in history, so replay doesn't resend it)
  (`WorkflowEntityExtensions.SignalEntity`).
- **`SignalEntityAt(entityName, entityKey, operationName, deliverAt, input?)`** — a durable delayed signal;
  compute `deliverAt` from `context.CurrentUtcDateTime`, never the wall clock (`WorkflowEntityExtensions.SignalEntityAt`).
  Code outside a workflow signals with `IWorkflowClient.SignalEntityAsync(instanceId, operationName, input,
  deliverAt?)`, where `instanceId` is `EntityInstanceId.Format(entityName, entityKey)`; it too creates the entity.
  `EntityInstanceId.Format` refuses an entity name or key outside the instance id rule (the name has no `@` and at most
  252 characters, the key may hold one, and the whole `@name@key` is at most 255, so with the name `counter` a key is at
  most 246),
  and so does `SignalEntityAsync` for the id it is given: both throw `ArgumentException`, with `ParamName` `instanceId`
  from the client call even when the fault is in the name or key inside the id.
- **`CallEntityAsync<TResult>(entityName, entityKey, operationName, input?)`** — blocking; parks the workflow
  until the entity replies. "Reach for the signal unless the reply actually changes what this workflow does
  next — a workflow that waits is a workflow that can be kept waiting." (remarks of `WorkflowEntityExtensions.CallEntityAsync`).
  **An entity operation must never call back into the workflow calling it** — one claim covers an entity's whole
  batch, so a callback would hold the lease until it lapsed, "a deadlock that resolves itself into a livelock."
  (remarks of `WorkflowEntityExtensions.CallEntityAsync`).
- **`LockEntitiesAsync(params (string Name, string Key)[] entities)`** — exclusive access to several entities at
  once, atomically; returns `IAsyncDisposable`. **Inside the section, call entities — never signal them**: "a
  signal carries no sender, so a locked entity cannot tell the holder's signal from anyone else's and defers them
  all — including the holder's own." (remarks of `WorkflowEntityExtensions.LockEntitiesAsync`). Locks are acquired in a
  canonical order the engine sorts once, so "two workflows locking overlapping sets cannot deadlock against each
  other" (remarks of `WorkflowEntityExtensions.LockEntitiesAsync`). If one entity cannot take the lock, the call throws
  `EntityCallFailedException` and the locks it had already taken are released.

### `await using` is load-bearing, not a style preference

Always release a lock scope with `await using`. The workflow UI's run graph
([`docs/guide/ui/workflow-screens.md` §6](../ui/workflow-screens.md#6-run-graph)) depends on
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
- **`AddStep(factory, name, version, owner)`** — a default member (a builder of your own that does not override it
  forwards to the three-argument form). The worker's builder records the owner and refuses, at the call and naming both,
  a name and version that is registered twice when at least one of the two registrations names an owner; two
  registrations without an owner are refused when the worker is built.
- **`AddEntity(factory, name)`** — no `version` parameter, and a name outside the instance id rule is refused; see §5.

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
- Entities have **no** assembly-scan sugar — call `AddEntity(factory, name)` explicitly, once per entity type,
  because the wire name must never be silently defaulted from the CLR type name (§5).

An approval gate is not a worker registration: `AddWorkflowApprovalGate` is its own opt-in call, in this host or
another ([`engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md) §5).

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
number of instances one purge removes. The age counts from the creation of the instance, and only `Completed`, `Failed`,
`Canceled`, `Terminated` and `ContinuedAsNew` executions are removed. A purge cannot be undone. The workflow continues
as new and keeps running until you terminate it.

Without a workflow, `AddWorkflowStoreMaintenance(configure, serviceKey)` with `TerminalRetention` purges from a hosted
service, and takes a service key ([store and observability](store-and-observability.md#5-the-iworkflowstore-spi)). Its
other `WorkflowStoreMaintenanceOptions` are `Interval` (1 hour), `InitialDelay` (1 minute), `RunStoreMaintenance`
(`true`), `PurgeBatchSize` (500), `MaxPurgeBatchesPerRound` (20) and `PurgeStatuses` (every terminal status).

Tuning — concurrency, dispatcher counts, timeouts, renewal band, `MaxDeliveryAttempts`, retry backoff,
instance-count metrics — is configured through `WorkflowWorkerOptions` rather than `IWorkflowWorkerBuilder`:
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
control-plane side — it wires `AddWorkflowApi`/`AddPostgreSqlWorkflowStore`/`AddWorkflowClient` (per configured
task hub) but never calls `AddWorkflowWorker`. `Apps.Workflow.Server/Program.cs` is neither host: it wires the UI
shell and the workflow screens (`AddUiShell`, `AddUiShellServer`, `AddWorkflowUi`,
[`workflow-screens.md`](../ui/workflow-screens.md)) and talks to a REST API deployment as an HTTP client, never touching a storage
provider directly. The registration sequence of `samples/Web/WorkflowApi/Program.cs` is shown in [hosting the REST API](rest-api-and-clients.md#5-hosting-it).

`samples/Web/WorkflowWorker/Program.cs` is the real worker host, closing the loop `Web.WorkflowApi` starts. It
reaches its store over HTTP rather than a direct database connection — `AddHttpWorkflowStore` against an
admin-issued API key — but the registration shape (`AddWorkflowClient` then `AddWorkflowWorker`) is identical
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

- **`Tags`** — up to 64 entries, queryable later via the REST list/count endpoints' `tag=key:value` filter
  ([`docs/guide/workflow/rest-api-and-clients.md` §2](rest-api-and-clients.md#2-endpoint-surface)). Each key is 1-128 characters and may not contain `:` (that
  character is reserved by the filter's own `key:value` syntax); each value is at most 1,024 characters. A
  violation throws `ArgumentException` from the starting call itself, before anything reaches the store.
- **`StartAt`** — a UTC instant to defer the instance's first dispatch until. The instance exists immediately
  (readable, `Pending`) but is not claimable by any worker until that instant; a control message sent before
  then (terminate, suspend, resume, a raised event) is held and applied once the instance's first turn actually
  runs, at or after the scheduled instant — it is not dropped and does not apply early.
- **`ReuseIfStatus`** — replaces an existing same-id instance if, and only if, it is currently in this status.
  Must be a terminal status (`WorkflowStatusExtensions.IsTerminal`: `Completed`/`Failed`/`Canceled`/`Terminated`)
  or the call throws `ArgumentException` — replacing a `Running`, `Pending`, or `Suspended` instance would
  destroy history a live claim may still be replaying from. Structurally requires an explicit `instanceId`, since
  only the id-taking overload accepts `StartWorkflowOptions` at all.
- **`Deadline`** — see "Execution deadline" above. Equivalent to the body calling `context.SetDeadline(deadline)`
  as its first statement; applies only to this instance's first execution generation, not carried across a
  `ContinueAsNew`.
- **`IsHidden`** — starts the instance hidden (`false` by default), which unlike the deadline it keeps for good. A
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
remarks, "the only workflow anywhere in this repo that touches a durable entity at all" — written so a real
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
which `CounterEntity` instance to exercise — `SignalEntity`/`CallEntityAsync`'s `entityKey` argument becomes the
`key` half of `EntityInstanceId.Format("counter", entityKey)`'s `@counter@{key}` address (`EntityInstanceId.Format`).
The first `SignalEntity` creates the entity (it didn't exist yet — a signal to an unaddressed entity creates it,
per `WorkflowEntityExtensions.SignalEntity`); the awaited `CallEntityAsync` afterward both adds `10` and, by
returning `15`, proves the fire-and-forget signal already landed first. The `await using` lock then serializes a
third `add` against any other caller, releasing automatically — LIFO, as §5 explains, even though this workflow
only ever holds one lock at a time — before the closing `SignalEntity("delete")` sets `CounterEntity.State` to
`null`, deleting the entity. `EmptyResult` (`EmptyResult`) is this repo's stock "no output" result type for
a workflow whose caller only cares that it completed.

## 8. Related docs

- [`docs/guide/workflow/rest-api-and-clients.md`](rest-api-and-clients.md) — the REST API a client uses to start/observe/
  control a workflow instance and read (never signal or call) an entity, and the Refit client that consumes it.
- [`docs/dev/workflow/engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md) — dispatcher/executor internals, the storage
  provider, and the SQL schema this authoring surface ultimately persists to.
- [`docs/guide/ui/workflow-screens.md`](../ui/workflow-screens.md) — the Blazor screens, including the run graph whose lock nodes
  depend on `await using` (§6).
- [`docs/dev/architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md) — the product/tier dependency rules `Workflow` and its consumers
  follow.
