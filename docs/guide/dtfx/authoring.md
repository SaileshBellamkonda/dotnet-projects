# DTFx Authoring Guide

> **Scope**: how to write activities, orchestrations, worker registrations and their tests on the Durable Task stack of
> this repository (`DTFx.Core`, `src/dtfx/Core/`, over `DurableTask.Core` and the `LLL.DurableTask` worker). Not covered
> here: what the stack is, its pinned versions and its constraints ([`dtfx/index.md`](index.md)), the Workflow engine
> ([`../workflow/authoring-guide.md`](../workflow/authoring-guide.md)), and the contents of the NetTiller and ServiceNow
> orchestrations, which appear only as examples. Naming and formatting rules are in
> [`docs/dev/code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md); the `dotnet:csharp` skill's XML documentation profile covers XML
> documentation.

## Table of Contents
1. [The mental model](#1-the-mental-model)
2. [The serialization boundary](#2-the-serialization-boundary)
3. [Writing an activity](#3-writing-an-activity)
4. [Registering activities and orchestrations](#4-registering-activities-and-orchestrations)
5. [Writing an orchestration](#5-writing-an-orchestration)
6. [Replay rules](#6-replay-rules)
7. [Options and input validation](#7-options-and-input-validation)
8. [Idempotency and lock-timeout redispatch](#8-idempotency-and-lock-timeout-redispatch)
9. [Testing](#9-testing)
10. [Worked example](#10-worked-example)
11. [Related docs](#11-related-docs)

---

## 1. The mental model

Two roles, joined by a typed proxy:

- **An orchestration** (`OrchestrationBase<TInput, TResult>`) is a deterministic body. The framework **replays** it from
  the recorded history whenever it has to rebuild the instance (after a worker restart, for example), so everything it
  decides must follow from its input and from what it awaits on the context.
- **An activity** is a unit of work an orchestration schedules. It is **not** replayed, it runs **at least once**, and
  it is the place for I/O, the clock, logging and metrics.
- **A typed client** joins them. An activity contract is an interface whose methods carry the `[Activity]` attribute
  (a name and a version); the orchestration calls `context.CreateClient<IMyActivities>(serviceKey)` and awaits ordinary
  methods, which a Castle DynamicProxy turns into `ScheduleTask` calls. No call site spells an activity name as a
  string.

The base types of `DTFx.Core` (namespace `GoldBull.DTFx.Core`):

| Type | Role |
|---|---|
| `BaseInput`, `BaseResult` | Abstract records every orchestration input, orchestration result and class-based activity model derives from. Each carries an `AdditionalData` dictionary, written as a nested `additionalData` object (the golden files show it). |
| `EmptyResult` | The stock "no output" result. |
| `ActivityResponse`, `ActivityResponse<T>`, `ActivityCode` | A status envelope (`Success`, `Failure`, `NotFound`, `PartialSuccess`, none of them zero) used by the data and HTTP libraries. |
| `OrchestrationBase<TInput, TResult>` and the four-parameter form with event and status types | The orchestration base. `Execute` and `RunTask` are sealed; a subclass overrides `ExecuteAsync(EOrchestrationContext, TInput)`. |
| `ActivityBase<TInput, TResult>` | The class-based activity base (section 3). |
| `EOrchestrationContext` | The LLL `ExtendedOrchestrationContext`, aliased and exported to every consumer by `src/dtfx/Core/build/Project.props`, together with the `[Activity]` and `[Orchestration]` attribute aliases and the two failure-exception aliases. |

Conventions the products follow: an activity interface is `I<Thing>Activities`; a method is `<Operation>V<N>Async`, with
the same `V<N>` as its attribute's version, and request and result DTOs carry a `V<N>` suffix too; names and versions
live in a constants class (`NetTillerDTFxConstants`, `ServiceNowDTFxConstants`, `DTFxCoreConstants`) as UPPER_SNAKE_CASE
`ORCH_*` and `ACT_*` constants, and an `[Orchestration]` attribute is written with them (a source gate checks that for
NetTiller).

## 2. The serialization boundary

Everything that crosses between an orchestration, the history and an activity is Newtonsoft JSON written by
`TypelessJsonDataConverter`:

- `ActivityBase` and `OrchestrationBase` install it in their constructors, `OrchestrationBase.ConfigureConverters`
  points the context's message and error converters at it, and the activity runner serializes results with it. The
  `TaskHubClient` that starts an orchestration is built with the same converter (the NetTiller worker sample and the test
  hosts do).
- It writes no `$type`. Payloads are matched to types by member name only, a polymorphic member comes back as its
  declared type, and names are camelCase on the wire.
- A DTO is therefore a wire contract. Version it (`FooV1`, `FooV2`) and pin it with a golden file or a round-trip test
  ([section 9](#9-testing)); a changed golden file is a wire-format change and needs a new DTO version.

**What may appear in a DTO.** The NetTiller shape test (`DtoMembers_AreConcreteOrReadOnlyLists`) rejects `object`, an
abstract class, an interface other than `IReadOnlyList<T>`, `DateTime`, and any `JsonNode`, `JsonElement` or `JToken`
member: text payloads are `string`, spans `TimeSpan`, instants `DateTimeOffset`. The generic libraries are looser at the
edge: the HTTP body and the ServiceNow `ComparisonRule` are Newtonsoft `JToken` and `JObject`, because they are
free-form. The rule that holds everywhere is that **no `System.Text.Json` tree and no parsed rule-engine object crosses
the wire**: `TicketComparisonRules.Parse` and `From(JsonNode)` build the `JObject` that travels, and the evaluator works
on a `JsonNode` inside the activity.

**Dates.** The framework's own reader parses date-shaped strings into dates, which rewrites them
(`"2026-01-01T10:00:00+05:30"` comes back as `"01/01/2026 04:30:00"` when bound to a `string`).
`VerbatimDateJsonDataConverter` fixes that for one path only: the argument array of an **interface-method activity**,
which `InternalMethodTaskActivity` reads with date parsing off, so a string stays the exact text and a `DateTime` or
`DateTimeOffset` parameter still parses it. A `DateTime` parameter is normalized to UTC (`Local` is converted,
`Unspecified` is taken as UTC). Orchestration inputs and results, and class-based activity models, still go through the
framework's date-parsing read; `TicketDedupInputV1.ComparisonRule` documents the effect: a date-looking string inside it
is normalized to UTC ISO-8601 and `1.10` reads as `1.1`. Do not put a literal that must survive verbatim in such a
model.

**Usings.** The repository's default usings import `System.Text.Json.Serialization`, whose attributes clash with
Newtonsoft's. `DTFx.Core` removes that using, and its `build/Project.props` removes it for consumers too and imports
only `Newtonsoft.Json.Linq`; in your own project add `using Newtonsoft.Json;` or qualify the attribute, as
`ActivityCode` does for `[Newtonsoft.Json.JsonConverter]`.

## 3. Writing an activity

**The interface path** is the one every library in the repository uses. Declare the contract in a public interface and
implement it in a class registered with the container:

- Every method returns `Task` or `Task<T>`. A `ValueTask` is rejected with a `NotSupportedException` when the interface
  is registered and again when the activity is built, because its result would not be awaited; the proxy rejects any
  non-`Task` return as well.
- Arguments arrive as a JSON array, one element per parameter. A `CancellationToken` parameter takes no array position:
  the proxy drops token arguments on the calling side and the runner fills the parameter. **The token is always
  `CancellationToken.None`**: the framework never cancels an activity. Protect a hung call with an activity timeout of
  your own (NetTiller has `NetTillerActivityOptions.ActivityTimeout`).
- A generic method works: the proxy writes the type names first (`[[names], [arguments]]`), the runner closes the method
  and binds the arguments against the closed type, so a parameter typed with the type argument arrives as its real type.
  The types must be resolvable by `Type.GetType` from their full name and assembly name.
- To fail with a reason, throw `DurableTaskFailureException` (the alias of `TaskFailureException`). The orchestration
  sees a `DurableTaskFailedException` (`TaskFailedException`). NetTiller prefixes the reason with `[NT:<Code>]` so the
  orchestration can classify it without parsing prose.
- An activity awaits with `ConfigureAwait(false)`, unlike an orchestration (section 6). Logging (`[LoggerMessage]`),
  metrics and the clock are all allowed here. Record counters on the shared meter
  `DTFxMeter` (`GoldBull.DTFx`, created from the container's `IMeterFactory` when there is one; a host that exports
  metrics adds that meter).

**The class path** is `ActivityBase<TInput, TResult>` (a subclass of `AsyncTaskActivity`): carry the `[Activity]`
attribute on the class and override `ExecuteAsync(TaskContext, TInput)`. It is the less used path: the only class-based
activity in the repository is the sample `TestClassTask`, which its tests drive through `RunAsync` directly, and
`VerbatimDateJsonDataConverter` does not apply to it.

## 4. Registering activities and orchestrations

`AddAnnotatedActivitiesFromInterface<T>(serviceKey)` registers every `[Activity]` method of an interface and of the
interfaces it extends, so register a base interface or the one that extends it, not both. It first runs
the LLL compatibility check ([`dtfx/index.md`](index.md#known-constraints), constraint 1), rejects a `ValueTask` method,
resolves the implementation from the container (keyed when a key is given), and prefixes the activity name with
`"{serviceKey}/"`. The client must use the same key: `context.CreateClient<T>(serviceKey)` prefixes the same way. The
key is how one worker hosts several credential or tenant domains; the SSH and NetTiller contracts keep credentials in the
worker's options for that key and out of every request.

Each library wraps this in an extension on `IDurableTaskWorkerBuilder`, in a static class whose name ends in
`DurableTaskWorkerBuilderExtensions`:

| Extension | Registers |
|---|---|
| `AddOrchestrationActivities(serviceKey)`, `AddCleanupOrchestration()` | `IOrchestrationActivities` (get state, purge) and the cleanup orchestration. The first needs the storage's `IOrchestrationServiceClient` and purge client. |
| `AddDatabaseActivities`, `AddSmtpEmailActivities`, `AddSshActivities` (all `serviceKey = null`) | `IDatabaseActivities`; `IEmailActivities`; `ISshActivities` and `ISftpActivities`. The options are read by name from the key. SFTP `LocalPath` is confined to `SshOptions.AllowedLocalRoots`, empty by default, which rejects every `LocalPath`. `SmtpSettings` with a `Credential` (a non-empty user name or password) require `UseSSL = true`; the email activities refuse to resolve otherwise, and a relay without a `Credential` may stay without TLS. |
| `AddJsonHttpActivities(serviceKey, ...)` | `IJsonHttpActivities`; the key is required. |
| `AddITSMServiceNowTableApiActivities`, `AddITSMServiceNowImportApiActivities`, `AddITSMServiceNowTicketDedupActivities`, `AddITSMTicketDedupOrchestration[<T>]` | The ServiceNow activities and the ticket-dedup orchestrations. |
| `AddNetTillerOrchestrations()`, `AddNetTillerActivities(...)` | The nine orchestrations; the activities of one credential domain. |

**SSH and SFTP activities.** A command that outlasts its command timeout fails with
`Command on host '<host>' timed out after <timeout>.` or, in a script,
`Script execution failed on host '<host>': command <number> timed out after <timeout>.` The cause is a
`TimeoutException`, not the exception of SSH.NET, and neither the failure nor the log entry carries the command line.
Each running command uses two extra threads, which read its standard output and standard error. A download to a
`LocalPath` is written to a temporary file in the target's directory and replaces the target only after the transfer
succeeded.

A pack outside NetTiller registers its activities with `AddContributedActivities` and its orchestrations with
`AddContributedOrchestrations`, which check the name policy at registration and name the package on a clash, and runs
device work through `DeviceActivityRunner.RunAsync`. The rules and limits are in the
[satellite guide](../nettiller/18-satellite-authoring.md#18-satellite-authoring-guide); `samples/NetTiller.Sample.DTFx` is the example.

An orchestration class is registered with `AddAnnotatedOrchestrationsFrom(typeof(MyOrchestration))` from the LLL worker.
The data, mail and SSH libraries share one shape: a public interface, an internal implementation, one extension, and an
options class read by name. Nothing injects the options and logging references by project name, so a project opts in
with `UseOptions` and `UseLogging` in its project file as it needs them (the comments in the Data, Mail and SSH
project files say so).

## 5. Writing an orchestration

Derive from `OrchestrationBase<TInput, TResult>`, decorate the class with `[Orchestration(Name, Version)]`, and override
`ExecuteAsync(EOrchestrationContext context, TInput input)`. `Context` is also exposed as a protected property.
`OnGetStatus()` returns the custom status; `OnEvent(context, name, input)` receives external events.

**Calling activities.** `context.CreateClient<T>(serviceKey)` schedules each call once.
`context.CreateRetryableClient<T>(retryOptions, serviceKey)` adds the framework's retry (`RetryOptions` with an
interval, a maximum attempt count, a backoff coefficient and a `Handle` predicate); the retry state is part of the
history and survives replay. **Use it only for read-only activities**; NetTiller builds its read-only clients retryable
and its change client plain (`NetTillerOrchestrationSupport.CreateChangeActivities`), and uses a plain client for the
probe of the wait loop, whose own loop is the retry. A failure thrown while a client schedules a call reaches the
orchestration as its own exception type, not wrapped in `TargetInvocationException`.

**What else is on the context.** `CurrentUtcDateTime`; `CreateTimer(fireAt, state)` for a durable timer;
`CreateSubOrchestrationInstance<T>(name, version, instanceId, input)` with a fixed, derived instance id;
`ContinueAsNew(input)` to restart with a fresh history (the cleanup orchestration does this); `NewGuid()` for
identifiers; `IsReplaying`; `BaseContext` for the plain `OrchestrationContext`. Catch only `DurableTaskFailedException`
and `SubOrchestrationFailedException`.

**Waiting for an external event.** Do not await `WaitForEventAsync`
([`dtfx/index.md`](index.md#4-waitforeventasync-does-not-resume-an-orchestrationbase-orchestration), constraint 4).
Override `OnEvent`, complete a `TaskCompletionSource` from it, await the source's task, and race it against a durable
timer so the wait ends. The shape of `LinkFaultOrchestration`
([source](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/test/nettiller/Integration/DTFx/ContainerLab/LinkFaultOrchestration.cs)), trimmed:

```csharp
private readonly TaskCompletionSource<string> _restore = new();   // default-constructed, see section 6

public override void OnEvent(OrchestrationContext context, string name, string input)
{
    if (name == RESTORE_EVENT) { _ = _restore.TrySetResult(input); }
}

// in the body: race the event against a durable timer; the timer is cancelled when the event wins
Task<bool> timeout = context.BaseContext.CreateTimer(
    context.CurrentUtcDateTime + input.EventTimeout, true, cancelTimer.Token);
Task finished = await Task.WhenAny(_restore.Task, timeout).ConfigureAwait(true);
```

## 6. Replay rules

An orchestration body is re-executed from the start whenever the framework rebuilds the instance from its history, and
must take the same decisions every time. `TicketDedupOrchestrationBase` states the rules in its remarks; the NetTiller
gate enforces them mechanically:

| Rule | Instead |
|---|---|
| No `DateTime.UtcNow`, `TimeProvider`, `Stopwatch` | `context.CurrentUtcDateTime`; a timer fires at `context.CurrentUtcDateTime + delay` |
| No `Guid.NewGuid()`, `Random` | `context.NewGuid()` (identical on replay; `ReplayHarnessTests` records it) |
| No `Task.Delay`, `Thread.Sleep` | `context.CreateTimer` |
| No file, network or environment access | An activity |
| No logging, metrics or `ActivitySource` | The activity carries the telemetry |
| No mutable static state | Instance fields only |
| No blocking (`.Result`, `.Wait()`), no `Task.Run`, no thread-pool continuations (`RunContinuationsAsynchronously`) | Await durable tasks, and the task of a default-constructed `TaskCompletionSource` |
| Every `await` ends in `ConfigureAwait(true)` | The continuation stays on the durable-task context |
| Regular expressions are `NonBacktracking` with `Regex.InfiniteMatchTimeout`, never source-generated | A finite timeout is a wall-clock decision |
| Never retry a call that changes state | See section 8 |

**Where this is enforced, and where it is not.**

| Gate | Scope | Checks |
|---|---|---|
| `NetTiller.DTFx` `SourceHygieneTests` | `src/nettiller/DTFx` except `Activities` | The forbidden APIs above, mutable static state, names only through the constants, `ConfigureAwait(true)` on every await under `Orchestrations`, timers from `CurrentUtcDateTime`, the regex rules |
| `ServiceNow.DTFx` `SourceHygieneTests` | `src/servicenow/DTFx/Orchestrations` | The forbidden APIs and mutable static state |
| `NetTillerOrchestrationHarness`, `TicketDedupOrchestrationHarness` | Every orchestration run through them | Replays the finished history in a fresh `TaskOrchestrationExecutor` and compares it with the live result; on by default (`ReplayAfterRun`). `ReplayHarnessTests` and `HarnessReplayCheckTests` show it catches a non-deterministic body. |
| Nothing | `src/dtfx/Core` | `CleanupOrchestrationV2` creates its meter instruments inside its body, which a replay repeats, and the NetTiller gate would reject that; it records measurements only when `IsReplaying` is false, and `CleanupOrchestrationV2Tests` replays it to prove that. Do not copy the instrument creation into an orchestration. |

A new orchestration project should add a hygiene test of the same shape and run its orchestrations through a replay
harness.

## 7. Options and input validation

**Options.** An activity library binds its options class per service key: `IOptions<T>` for the default registration and
`IOptionsMonitor<T>.Get(serviceKey)` for a keyed one (`DatabaseOptions`, `SmtpSettings`, `SshOptions`, and for NetTiller
`NetTillerOptions` and `NetTillerActivityOptions`). `DatabaseOptions.ParseDateParameters` is `true` by default: a text
argument that reads as a date reaches the database provider as a UTC `DateTime`; set it to `false` when text parameters
can hold such values. Data annotations are decorative here: `DatabaseOptions` and
`SmtpSettings` carry `[Required]`, but nothing in the DTFx projects, samples or tests calls `ValidateDataAnnotations()`
(the remarks of `SshOptions` say so). To fail early, do what NetTiller does: implement `IValidateOptions<T>` (it
validates every named instance and prefixes a keyed failure with its name), register it with `TryAddEnumerable`, and
call `ValidateOnStart()` behind an opt-in flag. `AddNetTillerActivities` does both when called with
`configurationSectionName:` and `validateOptionsOnStart: true`, and a Generic Host then refuses to start with an
`OptionsValidationException`. Independently of that flag, `AddNetTillerActivities` registers two checks that always run
when a host starts: a host that registered no output parser, or no driver beyond the generic ones, does not start (add
drivers with `AddDefaultDrivers` or an `Add...Driver` verb of a vendor package). Name the argument:
`AddNetTillerActivities("NetTiller")` binds the single string as the **service key**.

**Orchestration input.** Validate the whole input first and fail once, listing every problem. NetTiller collects problems
in `OrchestrationInputValidation.Validate<Orchestration>(input)` and
`NetTillerOrchestrationSupport.Require(problems, nameof(input))` throws one `ArgumentException`; the validators are pure,
so they are unit-tested without an engine.

**Activity request.** Validate before contacting anything. The request validators are public in the contract project
(`DeviceRequestValidation`), so a caller can pre-check; the worker calls them through `NetTillerRequestValidation`, which
raises one failure with all problems (bounded by `MAX_VALIDATION_MESSAGES` and `MAX_VALIDATION_TEXT_LENGTH`).

## 8. Idempotency and lock-timeout redispatch

An activity can run more than once: a retry re-runs a failed call, a crashed worker's message is redelivered, and a work
item that outlives the storage's lock timeout is handed to a second dispatcher
([`dtfx/index.md`](index.md#3-the-work-item-lock-timeout-must-be-set-for-long-activities), constraint 3). Set the timeouts
above your longest activity, and still design for the second run:

- **Retry only what is read-only.** The contracts say it. `ISshActivities`: "Execution over SSH is not idempotent: a
  DTFx retry of a failed activity re-runs the command". The ticket-resolve activity: "the orchestration never retries
  this activity; resolving the same ticket twice must therefore be harmless".
- **Put the guard inside the activity.** A NetTiller configuration push runs its guard in the activity's session before
  the first line. A redelivered activity sends no line twice when the change has a guard whose skip pattern matches the
  state after the change; a change without such a guard sends its lines again, and the contract says so
  (`ConfigPushPolicy`).
- **Make the effect repeatable.** Use idempotent forms (`no`, `unset`, `delete`) for rollback lines, and read back
  before deciding after an uncertain result, as NetTiller does for an unconfirmed commit.
- **Carry a key.** An identifier made with `context.NewGuid()` is the same on every replay (`ReplayHarnessTests` shows
  it), so it can be passed into an activity as an idempotency key.
- **Do not retry blindly.** The orchestration cannot tell whether the first attempt applied.
- **Bound it yourself.** The worker passes no cancellation token to an activity, so the activity's own deadline
  (`DeviceActivityRunner.RunAsync` for a contributed NetTiller activity) is the only bound; one that outlives the
  work-item lock runs again, so it must be safe to repeat.

## 9. Testing

Contributor material, moved to [docs/dev/dtfx/internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/dtfx/internals.md#9-testing).

## 10. Worked example

The sample agent `test/samples/DTFx/Agents/Test` pairs an activity contract with an orchestration that calls it through
two keyed clients, one of them retrying. The contract
([`ITestActivities.cs`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/test/samples/DTFx/Agents/Test/Activities/ITestActivities.cs)), registration
([`SampleHosts.cs`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/test/samples/DTFx/Agents/Test/SampleHosts.cs)) and orchestration
([`TestOrchestration.cs`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/test/samples/DTFx/Agents/Test/Orchestrators/TestOrchestration.cs)), trimmed:

```csharp
internal interface ITestActivities
{
    [Activity(Name = "TestActivities", Version = "V1")]
    Task<TestModel01> ActivityV1Async(TestModel01 input);          // Task<T>, one DTO in, one DTO out
}

// one implementation, registered under two keys; the worker gets one registration per key
services.AddKeyedTransient<ITestActivities, TestActivities>("service1");
services.AddKeyedTransient<ITestActivities, TestActivities>("service2");
worker.AddAnnotatedActivitiesFromInterface<ITestActivities>("service1");
worker.AddAnnotatedActivitiesFromInterface<ITestActivities>("service2");

[Orchestration(Name = nameof(TestOrchestration), Version = "V1")]
internal sealed class TestOrchestration : OrchestrationBase<TestOrchInput, EmptyResult>
{
    protected override async Task<EmptyResult> ExecuteAsync(EOrchestrationContext context, TestOrchInput input)
    {
        ITestActivities client1 =
            context.CreateRetryableClient<ITestActivities>(new(TimeSpan.FromSeconds(10), 3), "service1");
        ITestActivities client2 = context.CreateClient<ITestActivities>("service2");
        _ = await client1.ActivityV1Async(new("service1", context.CurrentUtcDateTime, TestFlags.None))
            .ConfigureAwait(true);
        await client2.ActivityV1Async(new("service2", context.CurrentUtcDateTime, TestFlags.None))
            .ConfigureAwait(true);
        return new();
    }
}
```

What to notice, in order:

1. The interface is `internal`, so the sample projects declare `InternalsVisibleTo DynamicProxyGenAssembly2`
   (`test/samples/DTFx/Directory.Build.props`); a public interface would not need it.
2. The activity name and version are the only link between the two sides. `CreateClient<T>("service1")` schedules
   `service1/TestActivities` at `V1`, which the matching registration put in the worker.
3. The body reads the clock only from `context.CurrentUtcDateTime` and awaits with `ConfigureAwait(true)`.
4. The retrying client is acceptable here because the sample activity is repeatable; for a call that changes state, use
   the plain client ([section 8](#8-idempotency-and-lock-timeout-redispatch)).
5. The real sample wraps each call in a catch-all, on purpose, to record a custom status for the test. A production body
   catches only `DurableTaskFailedException` and `SubOrchestrationFailedException`.

`AgentDTFxTestIntegrationTests` runs it on an in-process server and worker
(`TestOrchestration_WithBothKeyedActivityClients_CompletesAndRecordsNoFailedCall`), and
`TestOrchestration_WhenTheSecondActivityClientFails_CompletesAndRecordsTheFailedCalls` swaps the implementation behind
the second key to show the keys are independent.

## 11. Related docs

- [`dtfx/index.md`](index.md): the stack, the project map, the isolation rule and the known constraints.
- [`../workflow/authoring-guide.md`](../workflow/authoring-guide.md): the Workflow engine's counterpart of this guide.
- [`docs/dev/architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#dependency--layering-conventions): the dependency rules these projects
  follow.
- [`docs/dev/code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md): conventions for every file you add (the `dotnet:csharp` skill's XML
  documentation profile covers XML docs).
- [`samples/Web/NetTillerDTFxWorker/README.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/samples/Web/NetTillerDTFxWorker/README.md): a worker that
  wires the NetTiller orchestrations and activities, with options validation at start-up.
