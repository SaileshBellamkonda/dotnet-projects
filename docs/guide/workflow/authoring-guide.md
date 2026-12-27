# Workflow Authoring Guide

> **Scope**: how to write a workflow, a step, and a durable entity against this repo's first-party Workflow
> engine (`Workflow`, `src/workflow/Workflow/`; the storage SPI and wire model live in `Workflow.Abstractions`),
> a from-scratch engine, independently named from `Microsoft.DurableTask.Core` and deliberately under 10%
> API-shape overlap with it. Not covered here: the REST API and the Refit client
> ([Workflow REST API and clients](rest-api-and-clients.md)), engine/dispatcher/storage internals
> (`docs/dev/workflow/engine-and-storage.md`), the Blazor screens
> ([Workflow UI guide](../ui/workflow-screens.md)), and the `Workflow.Steps.*` step libraries
> ([Workflow step libraries](step-libraries.md)), whose steps are the annotated interface methods of §2.

## Table of Contents
1. [The mental model](#1-the-mental-model)
2. [Writing a step](#2-writing-a-step)
3. [Writing a workflow](#3-writing-a-workflow)
4. [Retries](authoring-guide-retries-entities-and-registration.md#4-retries)
5. [Writing an entity](authoring-guide-retries-entities-and-registration.md#5-writing-an-entity)
6. [Registration](authoring-guide-retries-entities-and-registration.md#6-registration)
7. [Worked example: `EntityRoundTripWorkflow`](authoring-guide-retries-entities-and-registration.md#7-worked-example-entityroundtripworkflow)
8. [Related docs](authoring-guide-retries-entities-and-registration.md#8-related-docs)

---

## 1. The mental model

Three authoring roles, each a typed façade over one of the engine's own untyped `*Definition` types: the
boundary that lets the engine deal only in the serialized strings it persists and replays, while an author deals
in their own types (the remarks of `WorkflowBase<TInput, TResult>`, mirrored by those of `StepBase` and `EntityBase`):

- **A workflow** (`WorkflowBase<TInput, TResult> : WorkflowDefinition`) orchestrates. Its `ExecuteAsync` body is
  **replayed**: the engine reconstructs an in-flight instance's state by re-running the same method against its
  recorded history, not by loading a snapshot.
- **A step** (`StepBase<TInput, TResult> : StepDefinition`) is a scheduled unit of work a workflow calls out to.
  It is **not** replayed and runs **at least once**.
- **An entity** (`EntityBase<TState> : EntityDefinition`) is an addressable, stateful, single-writer actor.
  Structurally it is not a separate concept from a workflow: entities are ordinary workflow instances addressed
  as `@{name}@{key}`; see `EntityInstanceId.cs` (§5 below).

The conversion between an author's types and the engine's serialized strings is done by one `IPayloadSerializer`,
by default `JsonPayloadSerializer`, replaceable by registering your own (see
[Custom payload serializer](authoring-guide-retries-entities-and-registration.md#custom-payload-serializer)).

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
- **Do direct I/O or call external services.** Schedule a step instead (see §2). "A workflow is replayed and must
  be deterministic; a step is not replayed, runs at-least-once, and may freely call the outside world. That is
  why I/O belongs here and never in a workflow body." (remarks of `StepBase`).

[The workflow analyzer](analyzers.md) is an opt-in package that reports breaches of this rule while you write the code.

Because a step runs at least once, "a step can run twice: after a lease lapses mid-run, its message is
redelivered. A step whose effect is not idempotent needs its own guard — `WorkflowRunContext.NewGuid()` gives a
workflow a replay-stable key to pass in for exactly this." (remarks of `StepBase`).

An entity's own determinism story is stricter still, because it can't be replayed piecemeal: "`State` is
mutated, not returned. An operation reads it, changes it, and the engine commits whatever it holds afterwards.
Setting it to `null` deletes the entity", and "a throwing operation commits nothing": state is captured in its
serialized form before the operation runs and restored verbatim if it throws (remarks of `EntityBase`).

## 2. Writing a step

There are two authoring paths, and they compile down to the same `StepDefinition.Run(StepRunContext, string?)`
the engine dispatches (`StepBase.Run`; `MethodStep.Run`).

### `StepBase<TInput, TResult>` — subclass directly

Override `protected abstract Task<TResult> RunAsync(StepRunContext context, TInput input)` (`StepBase`). A workflow passes it exactly one
argument, its input: `context.ScheduleStep<TResult>(name, version, input)`.
`StepRunContext` is deliberately minimal: `Instance` (the calling workflow's `WorkflowInstanceId`), a cancellation
token and the worker's `IPayloadSerializer`, because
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
payload JSON (see [Custom payload serializer](authoring-guide-retries-entities-and-registration.md#custom-payload-serializer)). Parameters typed `StepRunContext` or
`CancellationToken` are supplied by `MethodStep` itself and consume no array position: "the caller has neither
to send … They therefore consume no array position, and a method may declare them anywhere in its signature."
(remarks of `MethodStep`).

### When to use which

Reach for `StepBase` when a step doesn't naturally belong to a shared interface, or you want direct control over
`StepRunContext`. Reach for the interface/`[Step]` path (the dominant pattern in this repo) when you have
several related operations that read naturally as one service surface; it also gets you a compile-time-checked
call site (§3) instead of a string step name at every call.

### Failing a step

Throw normally to fail; the dispatcher captures the exception into a structured `FailureDetails` the workflow
observes. Throw `Engine.Exceptions.StepFailureException` instead when the step needs to control exactly what the
workflow sees, including marking the failure `IsNonRetriable` so a retrying caller (§4) stops immediately rather
than spending its whole budget on a guaranteed failure (`StepBase.Run`; `StepFailureException`).

## 3. Writing a workflow

Override `protected abstract Task<TResult> ExecuteAsync(WorkflowRunContext context, TInput input)`
(`WorkflowBase.ExecuteAsync`). The `Context` protected property mirrors what was passed in, refreshed every turn
rather than held across them: "a continue-as-new runs a genuinely new generation with its own context. Reading
a stale one would schedule work against a generation that has ended." (remarks of `WorkflowBase.Context`).

### Scheduling steps

The engine's raw primitive is `context.ScheduleStep<TResult>(name, version, parameters)`
(`WorkflowRunContext.ScheduleStep`), but the idiomatic call site is a typed proxy: `context.CreateClient<T>()`
turns an interface annotated with `[Step]` into a proxy whose method calls become `ScheduleStep` invocations:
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
| `TotalTimeout` | How long the call may take **across every attempt and retry combined**. Enforced by racing a durable timer against the whole call (including whatever `Retry` does underneath) and throwing `StepDeadlineExceededException` if the timer wins (`Engine/Exceptions/StepDeadlineExceededException.cs`). The step itself is not canceled: it already carries real dispatched work, so only the workflow's *wait* is abandoned, and the step's eventual result is discarded. |
| `Retry` | A `StepRetryPolicy` to wrap every call with (see §4). |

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

`context.CreateTimer<T>(fireAt, state, cancellationToken)` is a **durable** timer: the wait survives a worker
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
`deadline` (a UTC `DateTime`) passes, regardless of what the body is doing or blocked on at the time. Unlike a
step timeout or a `ReceiveEvent` timeout, which race one specific call, a deadline races the whole execution.
Internally it is an ordinary durable timer, so it survives a worker restart the same way `CreateTimer` does.
It returns synchronously and is fire-and-forget, like `SendEvent`: there is nothing to await. Calling it again
before the deadline fires replaces it; the superseded timer becomes inert. A deadline does not carry
across a `ContinueAsNew`; the next generation has none until it calls `SetDeadline` again.

`StartWorkflowOptions.Deadline` sets an initial deadline for an instance's first execution generation before its
body ever runs, equivalent to the body calling `context.SetDeadline(deadline)` as its very first statement:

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
that, once the current execution finishes, the instance continues as a fresh execution generation, the mechanism
a long-running loop uses to avoid unbounded history growth. `CleanupWorkflowV2` uses it to keep its purge cursor
going indefinitely (`CleanupWorkflowV2.ExecuteAsync`; `WorkflowRunContext.ContinueAsNew`). See "Awaitable
events" below for `carryUnreceivedEvents`, and "Versioning a running workflow" below for `carryVersions`.

### Versioning a running workflow

`context.GetVersion(versionKey, currentVersion)` returns a version value that is pinned the first time this
execution ever evaluates `versionKey`, then replayed unchanged for the rest of that execution's life, even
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

An instance already in flight when this code ships keeps taking the `v1` branch for the rest of its life: its
first-ever `GetVersion("payment-flow", ...)` call, back when `currentVersion` was still `"v1"`, already pinned
it. A newly started instance evaluates the call fresh and pins `"v2"` instead. Independent version keys are
tracked independently, so unrelated decision points in the same workflow do not interfere with each other.

Pinned values do not carry across a `ContinueAsNew` by default; the next execution generation re-evaluates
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
- A [run again from a task](authoring-guide-retries-entities-and-registration.md#4-retries) keeps the values recorded by the turns it keeps, the picked task's turn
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
the raw undeserialized payload; see `WorkflowBase.HandleExternalEvent` and `OnEvent`) fires for **every** event a workflow instance
receives, whether or not anything is waiting for it. `HandleExternalEvent` is delivered synchronously, in history
order, on the same single-threaded replay timeline that drives the rest of the workflow body: the
`ReplaySynchronizationContext` that makes every `await` continuation resume "inline, on the thread driving
`Execute`… never on the .NET thread pool" (`ReplaySynchronizationContext` in `WorkflowReplayExecutor`).

### Awaitable events

`context.ReceiveEvent<T>(name, timeout = null, cancellationToken = default)` is the awaitable counterpart to
`OnEvent`: it completes with the next event of that name, or throws `EventReceiveTimeoutException` if
`timeout` elapses first (`Engine/WorkflowRunContext.cs`, `Engine/Exceptions/EventReceiveTimeoutException.cs`).
The two are not alternatives; both always run:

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

Racing a `ReceiveEvent` against a `CreateTimer` with `Task.WhenAny` (the common "wait for an event or give up"
shape) is a supported author-level pattern: the losing side is abandoned once the workflow body completes, so it
never blocks the turn from checkpointing. `context.ContinueAsNew(input, newVersion = null, carryUnreceivedEvents = false, carryVersions = false)`
drops any buffered-but-unreceived events by default; pass `carryUnreceivedEvents: true` to carry them into the
next execution generation instead (`Engine/WorkflowRunContext.cs`). `carryUnreceivedEvents` only drains what was
already buffered *before* `ContinueAsNew` was called; an event that arrives *later in the same batch* always
carries over into the next generation regardless of the flag; a `ReceiveEvent` call still waiting on a name is
unaffected either way, since it holds no buffered event to drain.

### Approvals

`context.RequestApproval(groupName, description, timeout, cancellationToken)` asks a group to approve something and
waits for the answer. It returns an `ApprovalResult`: `Decision` is `Approve`, `Deny` or `TimeOut`, and `Reason` says
why. A `Deny` always has one. A timeout is an answer, not an exception.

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

**An open approval behaves like a timer.** It holds this execution's completion (returning, failing from the body, or
continuing as new) until it is decided or `cancellationToken` is canceled. So cancel the token of an approval the
workflow stops caring about, such as the loser of a `Task.WhenAny`, and cancel it with `Cancel()`: `CancelAsync` runs
the callback off the workflow thread. The canceled call throws `TaskCanceledException`. A termination, an execution
deadline, any other failure the engine imposes and a purge close an open approval; a suspended instance keeps it.
A rewind keeps a granted or denied approval, while running again from a task asks again for the approvals it runs
again; the rules are in `docs/dev/workflow/engine-and-storage.md` §2.

**The engine alone ends it at the timeout.** At the expiry it answers the workflow with `TimeOut` and refuses a decision
made after it, so an approval service never ends one itself: its gate (`IWorkflowApprovalGate`) is closed with the
approval as `TimedOut`, and cancels its own pending request there.

**Deciding** is done from outside the workflow, through `IWorkflowApprovalClient`, which `AddWorkflowClient` registers,
or through the opt-in [REST routes](rest-api-and-clients.md) and [Blazor inbox](../ui/workflow-screens.md). The client checks
nothing about who is asking, so a screen or API of your own has to. A gate (`IWorkflowApprovalGate`) is told when an
approval opens and closes (`docs/dev/workflow/engine-and-storage.md` §5).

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

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#4-retries).

### Retrying a sub-workflow

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#retrying-a-sub-workflow).

## 5. Writing an entity

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#5-writing-an-entity).

### Calling an entity from a workflow

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#calling-an-entity-from-a-workflow).

### `await using` is load-bearing, not a style preference

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#await-using-is-load-bearing-not-a-style-preference).

## 6. Registration

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#6-registration).

### Starting an instance with options

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#starting-an-instance-with-options).

### Custom payload serializer

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#custom-payload-serializer).

## 7. Worked example: `EntityRoundTripWorkflow`

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#7-worked-example-entityroundtripworkflow).

## 8. Related docs

Moved to [Workflow Authoring Guide: retries, entities, registration and a worked example](authoring-guide-retries-entities-and-registration.md#8-related-docs).
