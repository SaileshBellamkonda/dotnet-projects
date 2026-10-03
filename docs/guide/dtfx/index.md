# DTFx documentation

> **Scope**: index and overview of the DTFx product: the Durable Task Framework stack of this repository. It is the base
> library for activities and orchestrations (`DTFx.Core`), four generic activity libraries (data, HTTP, mail, SSH), and
> the Durable Task layers of the ServiceNow and NetTiller products, all running on Microsoft's `DurableTask.Core` as
> hosted by the `LLL.DurableTask` package family. It is an alternative to the first-party Workflow engine, not a
> replacement for it. Read the doc matching what you are doing rather than this page cover to cover.

## Which doc do I want?

| I want to... | Read |
|---|---|
| Know what the stack is, which versions it is pinned to, and which constraints it carries | This page |
| Write an activity, an orchestration, a worker registration, or the tests for them | [`authoring.md`](authoring.md) |
| Run a Durable Task server with its REST API and UI, or a worker that hosts NetTiller | [`samples/Web/DTFx/README.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/samples/Web/DTFx/README.md) · [`samples/Web/NetTillerDTFxWorker/README.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/samples/Web/NetTillerDTFxWorker/README.md) |
| Compare with the Workflow engine, or write a workflow instead | [`../workflow/index.md`](../workflow/index.md) · [`../workflow/authoring-guide.md`](../workflow/authoring-guide.md) |
| Drive NetTiller from Durable Task: its activities, orchestrations, governance and telemetry | [`nettiller/durable-task/activities.md`](../nettiller/durable-task/activities.md) |
| Learn the NetTiller library that `NetTiller.DTFx.Activities` wraps (client, drivers, options) | [`nettiller/index.md`](../nettiller/index.md) |
| Learn the ITSM ticket-dedup concepts that `ServiceNow.DTFx` implements on this stack (scope, comparison rule, result shape) | [`../itsm-ticket-dedup.md`](../itsm-ticket-dedup.md) |
| Understand the dependency rules these projects follow | [`docs/dev/architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#dependency--layering-conventions) |
| Follow naming, formatting and XML-documentation conventions | [`docs/dev/code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md) · the `dotnet:csharp` skill's XML documentation profile |

## What the stack is

`DurableTask.Core` is Microsoft's Durable Task Framework: an orchestration is a deterministic function whose body is
replayed from a recorded history, and an activity is a unit of work the orchestration schedules, run at least once. The
`LLL.DurableTask` packages wrap it with a worker builder (`AddDurableTaskWorker`, the `[Activity]` and `[Orchestration]`
attributes, `ExtendedOrchestrationContext`), a gRPC server and client, EF Core storage, a REST API and a UI.
`DTFx.Core` adds what this repository needs on top: the typed base classes, an activity runner that fixes how
arguments are bound, typed activity clients for orchestrations, and the shared meter.

| Piece | Where it comes from |
|---|---|
| Worker, attributes, extended orchestration context | `LLL.DurableTask.Worker`, referenced by `DTFx.Core` only |
| Server, client, storage, REST API, UI | `LLL.DurableTask.Server.Grpc[.Client]`, `.Client`, `.EFCore.InMemory`, `.Api`, `.Ui`, referenced by the samples and the test projects, never by a library |
| PostgreSQL storage | `LLL.DurableTask.EFCore.PostgreSQL`, used only by the PostgreSQL tier of the NetTiller integration tests; no schema script for this stack lives in `database/postgresql` |
| Orchestration and activity base classes, proxies, runner | `DTFx.Core` (`GoldBull.DTFx.Core`) |

**Versions.** `Directory.Packages.props` pins every `LLL.DurableTask.*` package to one property,
`NuGet_LLL_DurableTask_Version`, currently `1.6.1`. The comment beside it records that this version pulls
`DurableTask.Core` `3.7.0` transitively. `Newtonsoft.Json` is pinned centrally too (`13.0.4`). Castle DynamicProxy
comes from the `Castle.Core` package (`5.2.1`), which `DTFx.Core` references.

## Why it co-exists with the Workflow engine

The Workflow engine ([`../workflow/index.md`](../workflow/index.md)) is first-party and independently named. The
Durable Task stack serves work that needs the framework itself. The two families never reference each other: a product
that offers both keeps each layer on its own engine (`NetTiller.Workflow*` next to `NetTiller.DTFx*`,
`ServiceNow.Workflow*` next to `ServiceNow.DTFx*`), and [the isolation rule](#the-isolation-rule) makes that a
build-time guarantee.

| If you need... | Use |
|---|---|
| `DurableTask.Core` itself: `TaskHubClient`, a Durable Task server, the LLL REST API and UI | DTFx |
| This repository's own store (`database/postgresql/workflow.pgsql`, or the HTTP store), REST API and Blazor screens | Workflow |
| Durable entities (single-writer actors addressed by name and key) | Workflow: `EntityBase`; `DTFx.Core` has no entity type |
| A generic data, HTTP, mail or SSH integration | Either: `DTFx.Activities.*` or `Workflow.Steps.*` |
| The NetTiller or ServiceNow automation | Either: `NetTiller.DTFx*` / `ServiceNow.DTFx*`, or `NetTiller.Workflow*` / `ServiceNow.Workflow*` |
| A payload format you choose | Workflow: a pluggable `IPayloadSerializer` (JSON by default). DTFx: the typeless Newtonsoft converter the base classes fix, see [constraint 2](#2-the-wire-format-is-the-typeless-newtonsoft-converter) |
| Both engines in one process | Allowed only in a composition root (`Apps.*`), the one tier the isolation rule exempts |

## The project family, at a glance

Tiers are derived from the path and name ([`docs/dev/architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#tiers)): `.Abstractions` is a
Contract, everything else here is a Library. The root namespace of `DTFx.Core` is `GoldBull.DTFx.Core`; the
`.Abstractions` projects of ServiceNow and NetTiller share their sibling's namespace (`GoldBull.ServiceNow.DTFx`,
`GoldBull.NetTiller.DTFx`).

| Tier | Project (folder) | What it is |
|---|---|---|
| Library | `DTFx.Core` (`src/dtfx/Core`) | `ActivityBase`, `OrchestrationBase`, `BaseInput`/`BaseResult`/`EmptyResult`, `ActivityResponse`, the activity runner, `CreateClient`/`CreateRetryableClient`, `AddAnnotatedActivitiesFromInterface`, the cleanup orchestration and its activities, `DTFxMeter`. |
| Library | `DTFx.Activities.Data` (`src/dtfx/Activities/Data`) | Parameterized query, non-query and scalar SQL activities over ADO.NET, provider-agnostic. Contract and implementation share the project. |
| Library | `DTFx.Activities.Http` | JSON GET, POST, PUT, PATCH and DELETE activities, Refit-backed, with JMESPath response extraction. |
| Library | `DTFx.Activities.Mail` | Email activities over SMTP, with HTML-to-text conversion. |
| Library | `DTFx.Activities.Ssh` | SSH command, script and connectivity-probe activities and SFTP upload and download, over SSH.NET. |
| Contract | `ServiceNow.DTFx.Abstractions` (`src/servicenow/DTFx/Abstractions`) | Contracts for the ServiceNow Import Set and Table API activities and the product-independent ticket-dedup activities, with the dedup planning code. |
| Library | `ServiceNow.DTFx` (`src/servicenow/DTFx`) | The ServiceNow implementations of those activities and the ticket-dedup orchestrations. |
| Contract | `NetTiller.DTFx.Abstractions` (`src/nettiller/DTFx/Abstractions`) | The activity interfaces and every versioned DTO of the NetTiller orchestrations. |
| Library | `NetTiller.DTFx` (`src/nettiller/DTFx`) | The nine NetTiller orchestrations and their pure planners. The nested `Activities` project is excluded from its compilation. |
| Library | `NetTiller.DTFx.Activities` (`src/nettiller/DTFx/Activities`) | The NetTiller activities over `NetTiller.Core`, the template parser and the profiles package (`NetTiller.Profiles`); the host selects the session protocol. Its public facade (`DeviceActivityRunner`, `DeviceActivityContext`, `DeviceActivityRunOptions`, `AddContributedActivities`, `AddContributedOrchestrations`) is what a pack outside NetTiller builds on ([satellite guide](../nettiller/18-satellite-authoring.md#18-satellite-authoring-guide)). |

## Samples and tests

Contributor material, moved to [docs/dev/dtfx/internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/dtfx/internals.md#samples-and-tests).

## The isolation rule

Contributor material, moved to [docs/dev/dtfx/internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/dtfx/internals.md#the-isolation-rule).

## Known constraints

Each item says why it holds and where the repository enforces or demonstrates it.

### 1. `DurableTask.Core` stays at the version the LLL packages require

Contributor material, moved to [docs/dev/dtfx/internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/dtfx/internals.md#1-durabletaskcore-stays-at-the-version-the-lll-packages-require).

### 2. The wire format is the typeless Newtonsoft converter

Every activity argument, result, orchestration input and result is written by `TypelessJsonDataConverter` (Newtonsoft).
It emits no `$type`, so a polymorphic member round-trips as its declared type only, and renaming a property, changing
its type or dropping it corrupts the replay of a running instance. What pins the wire format differs by project, and the
gaps are real:

| Project | What pins the wire format |
|---|---|
| `DTFx.Activities.{Data,Http,Mail,Ssh}`, `ServiceNow.DTFx` | Committed golden JSON files compared by `WireGolden` (`test/dtfx/Testing`) |
| `NetTiller.DTFx` | Round-trip and shape tests only (`DeviceDtoSerializationTests`, `OrchestrationDtoSerializationTests`, `CommitPushDtoTests`); no golden files |
| `DTFx.Core` | `ActivityResponse<T>` is pinned by the Data golden files; `CleanupOrchestrationV2Input` has no golden or round-trip test |

`authoring.md` ([section 2](authoring.md#2-the-serialization-boundary)) lists the member types the shape tests reject.
A changed golden file is a wire-format change and needs a new DTO version.

### 3. The work-item lock timeout must be set for long activities

The EF Core storage of the LLL server locks an orchestration work item and an activity work item for a default of about
a minute. The integration fixtures (whose default storage is the in-memory one) record what happens when work outlives
the lock: it is handed to a second dispatcher, a nine-second activity under a five-second lock ran twice and corrupted
the history of its orchestration, and a port-down run that outlived the minute had the completion of its second child
push delivered twice, the root orchestration replayed on two threads, and ended `Failed` with a
`NonDeterministicOrchestrationException`. A captured history is consistent with how the last form happens: the lock that the worker's
idle session took on an instance is not renewed while the session waits for the next message (as the package's source
reads), so when an activity outlives the lock the result seems to reach the idle session and the dispatcher's own fetch at
the same moment, both run the pass, the history holds every event of that pass twice (two `TimerCreated` with the same
id), and the next replay fails. Set both `EFCoreOrchestrationOptions.OrchestrationLockTimeout` and
`ActivtyLockTimeout` (the misspelling is the package's) well above the longest activity. The integration hosts expose
this as `DtfxHostOptions.WorkItemLockTimeout`; the port-down fixtures and the container-lab worker host use ten minutes.
`samples/Web/DTFx/Backend` keeps the defaults. Activities must also be safe to run twice; see the
[idempotency section of `authoring.md`](authoring.md#8-idempotency-and-lock-timeout-redispatch).

### 4. `WaitForEventAsync` does not resume an `OrchestrationBase` orchestration

The comments of `LinkFaultOrchestration` and `NetTillerWorkerHostTests` record that the `WaitForEventAsync` extension of
the LLL worker library listens on a context event that `OrchestrationBase` never raises, so awaiting it waits forever
(one says it was found by running it). Override `OnEvent`, complete a `TaskCompletionSource` from it, and race the wait
against a durable timer. `LinkFaultOrchestration` (`test/nettiller/Integration/DTFx/ContainerLab`) is the worked example,
and `authoring.md` [section 5](authoring.md#5-writing-an-orchestration) shows the shape.

### 5. The projects are not AOT compatible

Contributor material, moved to [docs/dev/dtfx/internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/dtfx/internals.md#5-the-projects-are-not-aot-compatible).

### 6. Castle proxies need `InternalsVisibleTo` for internal activity interfaces

`CreateClient<T>` returns a Castle DynamicProxy generated into `DynamicProxyGenAssembly2`. A `public` activity interface
needs nothing (every activity interface under `src` is public). An `internal` one, as in the sample agents, only proxies
if its assembly declares `InternalsVisibleTo Include="DynamicProxyGenAssembly2"`;
`test/samples/DTFx/Directory.Build.props` does it for every sample project.

### 7. Distributed-tracing correlation of the engine stays off

Contributor material, moved to [docs/dev/dtfx/internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/dtfx/internals.md#7-distributed-tracing-correlation-of-the-engine-stays-off).

### 8. A duplicate registration of the engine names no package

The engine keys a registration by the name and the version together, compared ordinally (`Sample/Echo` and `sample/Echo`
are two registrations), and refuses a duplicate only when the worker host starts, naming no package.
`AddContributedActivities` and `AddContributedOrchestrations` check at the call, compare the same way, and name the
other package when it is a contributing one (otherwise the message says another package or the host).

### 9. An activity is not cancelled when the worker stops

An activity gets no cancellation token, so stopping a worker does not cancel one that is running: the activity's own
deadline is its only bound. A NetTiller activity, and a contributed one that runs through
`DeviceActivityRunner.RunAsync`, has that deadline. One that is registered with the engine's own methods has no NetTiller
deadline, no `[NT:<Code>]` reason and no scrubbing. Removing a satellite from a host strands the in-flight
orchestration instances that wait on its activities: the engine cannot find the activity when it delivers the
work ([satellite guide](../nettiller/18-satellite-authoring.md#18-satellite-authoring-guide)).
