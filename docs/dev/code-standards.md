# C# Code Standards and Implementation Patterns

> **Scope**: This repository's additions to, and differences from, the `dotnet:csharp` skill: naming, code quality and
> implementation patterns for this .NET solution.

General C#, Razor and MSBuild conventions come from the `dotnet:csharp`, `dotnet:razor` and `dotnet:msbuild` skills of
the `dotnet` plugin ([`SaileshBellamkonda/claude-skills`](https://github.com/SaileshBellamkonda/claude-skills)). This
document holds only what this repository adds to or changes in them; where the two differ, this document and
[`.editorconfig`](../../.editorconfig) win.

## Table of Contents
1. [Naming Conventions](#naming-conventions)
2. [Formatting and Language Style](#formatting-and-language-style)
3. [Namespace Configuration Rules](#namespace-configuration-rules)
4. [Code Quality Standards](#code-quality-standards)
5. [Implementation Patterns](#implementation-patterns)
6. [Specific Domain Guidelines](#specific-domain-guidelines)
7. [Testing Guidelines](#testing-guidelines)
8. [Security Considerations](#security-considerations)

---

## Naming Conventions

Symbol naming, constant fields included, follows [`.editorconfig`](../../.editorconfig); see the `dotnet:csharp` skill.
This repository adds:

| Element | Convention | Example |
|---------|-----------|---------|
| Namespaces | `GoldBull.<Product>[.<Component>]` | `GoldBull.Http`, `GoldBull.OpsRotaPlus.Store` |

### Extension Method Naming

- Service collection extensions: `{Layer}{Feature}ServiceCollectionExtensions` (e.g., `CoreHttpServiceCollectionExtensions`)
- Workflow worker extensions: `{Layer}{Feature}WorkerBuilderExtensions`
- Durable Task worker extensions: `{Layer}{Feature}DurableTaskWorkerBuilderExtensions` (e.g.,
  `DTFxActivitiesHttpDurableTaskWorkerBuilderExtensions`)

---

## Formatting and Language Style

The authority for formatting and language style is [`.editorconfig`](../../.editorconfig) at the repository root
(`root = true`, so nothing above it applies).

### Enforcement — what actually fails a build

`Directory.Build.props` sets `EnforceCodeStyleInBuild=true` and `AnalysisMode=All`, and sets `TreatWarningsAsErrors`
**only** when `ContinuousIntegrationBuild=true`. `.editorconfig` gives its style and naming rules `suggestion` severity
or none, so breaking one of them fails no build, CI included:

| Where | What fails it |
|-------|---------------|
| Local `dotnet build` | Errors only; compiler, analyzer and XML-documentation warnings are reported and the build succeeds |
| CI build (`ContinuousIntegrationBuild=true`) | Every warning too, such as a code-analysis rule (`CA....`) or a missing XML comment (`CS1591`). **Not** a style rule of `.editorconfig`: `var`, missing braces, its naming rules, brace placement or spacing |
| CI `validate-format` job (`scripts/pwsh/Validate-FileFormat.ps1`) | File encoding, line endings (CRLF) and the final newline. Space indentation is rejected, tabs are required: a line that starts with two or more spaces, a whitespace-only line containing spaces, or tabs followed by spaces |
| `dotnet format` | No CI job runs it. A plain `dotnet format` does not fix rules set to `suggestion`; run `dotnet format style --severity info` locally to rewrite the file to conform |

### File header

The `file_header_template` license header:

```csharp
// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------
```

A file copied from third-party code under another licence keeps that licence and its copyright lines in its header,
says that it was changed, and unsets `file_header_template` for itself in `.editorconfig`. Its package ships the
notice: a section of `THIRD-PARTY-NOTICES.md` and a target in `build/PackageThirdPartyNotices.targets`.

---

## Namespace Configuration Rules

The solution configures namespaces centrally through MSBuild properties; the mechanism is in
[the namespace conventions](architecture.md#namespace-conventions). Check these rules before creating files.

1. **Abstractions trimming**: `.Abstractions` is trimmed from the root namespace by
   [`AfterMicrosoftCommonProps.props`](../../build/AfterMicrosoftCommonProps.props) (`OpsRotaPlus.Abstractions` →
   `GoldBull.OpsRotaPlus`).
2. **Namespace override**: override `MSBuildProjectNameForNamespace` in a `Directory.Build.props`, **never**
   `RootNamespace` and **never** in the `.csproj` body, where it has no effect (`OpsRotaPlus.PostgreSQL` →
   `GoldBull.OpsRotaPlus.Store`: the technology name stays in the package ID, not the namespace).
3. **Global usings**: add a `<Using>` to the project's `build/Project.props` for every folder containing public types.

---

## Code Quality Standards

General code quality follows the `dotnet:csharp` skill. This repository adds the rules below.

### Async Patterns

- Every asynchronous method takes a `CancellationToken`, not only those that can obviously be cancelled. Workflow and
  step bodies are the exception: they take none.
- Call `.ConfigureAwait(false)` on every await, in applications too. Test methods omit `ConfigureAwait`: xUnit flags
  `false` there (`xUnit1030`) and its analyzers suppress CA2007 in them; a test that already writes
  `.ConfigureAwait(true)` is not a defect. Fakes, fixtures and other test helpers follow the `false` rule, and may omit
  the call only in a test project that suppresses CA2007 in its `GlobalSuppressions.cs`.
- **Replayed bodies are the exception to that.** Every await in a workflow body or a DTFx orchestration body is
  `.ConfigureAwait(true)`, written out rather than omitted.

### Visibility and Registration

- Infrastructure implementations are `internal`.
- A public class is `sealed`, unless it is designed for inheritance and listed with its reason in `SealedClassRules`
  (`test/architecture`): unsealing a class later breaks no caller, sealing one does. Abstract and static classes, records
  and exceptions are not listed.
- Do not put an `[Experimental]` member on a type that hosts bind from configuration. The configuration binding
  generator reads and writes every bindable member, so a host that binds the type fails to compile with the
  experimental diagnostic, even when it never sets the member. Give the experimental settings their own type.
- NetTiller features register as verbs on its feature builders, not as `Add{Feature}` service extensions:
  [the NetTiller feature model](../guide/nettiller/02a-layering-and-feature-model.md#the-feature-model).
- Where log methods live: [the logging notes](logging.md#16-where-log-methods-live).

---

## Implementation Patterns

### Workflow Patterns

#### Step Pattern

A step is a method of an interface annotated with `[Step(Name, Version)]`; a class registered for the interface
implements it. Every step library in `src/` is written this way. Subclassing `StepBase<TInput, TResult>` is the other
path the engine offers, for a single step that belongs to no interface or needs the `StepRunContext` directly: see
[When to use which](../guide/workflow/authoring-guide.md#when-to-use-which).

```csharp
public interface IMySteps
{
	[Step(Name = "MyFeature/Send", Version = "V1")]
	Task SendV1Async(MyData request, CancellationToken cancellationToken = default);
}

internal sealed class MySteps(IMyClient client) : IMySteps
{
	public Task SendV1Async(MyData request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return client.SendAsync(request, cancellationToken);
	}
}
```

**Key rules**:
- Arguments and results cross the serializer: they have to survive a round trip through the payload JSON.
- A `CancellationToken` or `StepRunContext` parameter is supplied by the engine and is not part of the step's input.
- A step runs **at least once**: after a lease lapses mid-run its message is redelivered, so a non-idempotent
  effect needs its own guard. `WorkflowRunContext.NewGuid` gives the calling workflow a replay-stable key for it.
- Register steps using `IWorkflowWorkerBuilder.AddAnnotatedStepsFromInterface<T>()`, behind the library's own
  `Add…Steps` extension method.

#### WorkflowBase Pattern

All workflows **MUST** inherit from `WorkflowBase<TInput, TResult>`.

- Derived classes implement `protected override Task<TResult> ExecuteAsync(WorkflowRunContext context, TInput input)`.
- **The body is replayed.** Every decision it makes must depend only on its input and on what it awaits from
  `context`, never on the clock, a random number, a static field or ambient I/O. Use `context` for time and
  identifiers.
- Override `OnEvent(string name, string? input)` to handle external events, and `OnGetStatus()` to project a
  custom status. Both are `protected virtual`.
- Serialization of inputs, results, events and status is handled by the base class through the engine's
  `IPayloadSerializer` (default `JsonPayloadSerializer`; a consumer's own singleton registration replaces it
  everywhere user payloads are serialized, see
  [Custom payload serializer](../guide/workflow/authoring-guide-retries-entities-and-registration.md#custom-payload-serializer)). Do not serialize by hand.

---

### HTTP Client Patterns (Refit)

Every HTTP client is an interface written by hand with Refit attributes. Refit generates the implementation; no
interface is generated from an OpenAPI document. Clients are registered as keyed transient services (one key per
configured instance).
The reference registrations are
[`HttpServiceCollectionExtensions.cs`](../../src/foundation/Http/HttpServiceCollectionExtensions.cs) and
[`ServiceNowServiceCollectionExtensions.cs`](../../src/servicenow/Api/Client/ServiceNowServiceCollectionExtensions.cs).
Always provide both a strongly-typed and a `JsonNode` overload of an operation.
`Refit` builds no JSON type metadata by itself. A library that claims AOT compatibility passes a source-generated
`JsonSerializerContext` and does not reference `Refit.Reflection`; one that makes no such claim may add the reflection
fallback for the types of its host.

---

### Infrastructure Implementation Patterns

#### Repository with Primary Constructor

Repositories are `internal sealed` classes that take the `NpgsqlDataSource` through a primary constructor, and carry a
`CA1812` suppression because dependency injection instantiates them
([`OpsRotaPlusDataOperations.cs`](../../src/opsrotaplus/PostgreSQL/OpsRotaPlusDataOperations.cs)).

---

### Core Utilities Patterns

Extension method classes are always declared `static partial class`.

---

### Telemetry Integration

- **Never tag a metric with an instance id or an execution id, anywhere, including step bodies.** Put these ids on the
  **span**. `TelemetryCardinalityRuleTests` enforces it.
- In the `ssh` product every metric tag key is one of a list whose values are bounded, held in
  `TelemetryCardinalityRules`; a user, host, address, path, command or session id has no key there. Add a key only when
  its values are a closed set.
- A caller-controlled string (application id, table name, URL, recipient, message id) is never a tag. This applies to the
  meters `GoldBull.OpsRotaPlus`, `GoldBull.LogMgmt`, `GoldBull.Http` and `GoldBull.ServiceNow` as to `GoldBull.DTFx` and
  `GoldBull.NetTiller`. Where a tag takes a name, map it to a closed set first.
- A workflow or step name becomes a tag only once the registration catalog has resolved it.
- The reasons and the engine's own instruments:
  [observability](../guide/workflow/store-and-observability.md#8-observability).

---

## Specific Domain Guidelines

### DTFx Projects

- Activities, orchestrations, the serialization boundary (Newtonsoft at the edge) and the replay rules for orchestration
  bodies follow [the DTFx authoring guide](../guide/dtfx/authoring.md); the DTFx projects set `IsAotCompatible=false`, and an
  orchestration body stays deterministic and awaits as [Async Patterns](#async-patterns) says for replayed bodies.

### Workflow Projects

- The durable-workflow stack is **first-party** and spans two projects, both namespaced under `GoldBull.Workflow`:
  - `Workflow.Abstractions`: the wire model, its `System.Text.Json` serialization (the `IPayloadSerializer`
    contract and its default `JsonPayloadSerializer`), and the storage SPI (`IWorkflowStore`). Declares zero
    `PackageReference`: a storage provider references this project alone.
  - `Workflow`: the execution engine (replay, dispatch, the work-item pump, `WorkflowClient`) plus the authoring
    and hosting layer: base classes, the `StepResponse` envelope, and the worker-builder extensions. Its
    `ActivitySource` is named `GoldBull.Workflow.Engine` (see `EngineTracing.SOURCE_NAME`).

  Any product may reference the workflow product's projects across the product boundary only via `foundation/` or
  one of the sanctioned cross-product exceptions below. Within `workflow/` itself, Contract and Library tiers
  freely reference each other. Step libraries live as single merged projects in `workflow/`:
  `Workflow.Steps.Data`, `Workflow.Steps.Http`, `Workflow.Steps.Mail`, `Workflow.Steps.Ssh`. The ServiceNow-specific steps moved out of
  `workflow/` entirely into `servicenow/`, split into `ServiceNow.Workflow` + `ServiceNow.Workflow.Abstractions`,
  one of the sanctioned cross-product exceptions, since both reference `Workflow` for `[Step]`/`StepResponse<T>`/
  worker-builder types (a workflow layer with workflow code also
  [runs the workflow analyzer](architecture.md#the-sanctioned-cross-product-exceptions)). NetTiller's workflow layer (`nettiller/Workflow/`, `nettiller/Workflow/Abstractions/`,
  `nettiller/Workflow/Steps/`) is the other: `NetTiller.Workflow`, `NetTiller.Workflow.Abstractions`, and
  `NetTiller.Workflow.Steps` each reference `Workflow` for the same reason, while `NetTiller.Core`, the
  `NetTiller.Protocol.*` packages and `NetTiller.Templates.TextExtract` (the standalone product) stay clear of it entirely; see
  [the NetTiller projects and packages guide](../guide/nettiller/02a-layering-and-feature-model.md#2-projects-packages-and-layering). Storage
  providers live under `workflow/Store/` (e.g. `Workflow.Store.PostgreSQL`).
- Payload serialization goes through the engine's `IPayloadSerializer`: take it from DI or from the run context;
  `JsonPayloadSerializer.Default` is the fallback where neither exists. A custom serializer must keep payloads JSON: see
  [the workflow authoring guide](../guide/workflow/authoring-guide-retries-entities-and-registration.md#custom-payload-serializer).
- Document workflow names and versions in a constants class.

### OpsRotaPlus Domain

- Follow the database schema design patterns for assignment groups, escalations, and automation rules.
- Use proper enum types for actions, notifications, and tools.
- Include full JSONB metadata support via `JsonNode`.

---

## Testing Guidelines

General test conventions follow the `dotnet:csharp` skill. This repository adds:

- **Pinned public surface**: the driver service-provider interface (SPI) surface of `NetTiller.Core` is pinned by a test
  that lists its members by access, its method signatures and its enum values as literals
  (`test/nettiller/Core/Drivers/DriverSpiSurfaceTests.cs`), so a change to the surface is a deliberate edit of that list
- **Package view**: `NetTiller.Acme.Tests` holds an example package with a driver and features, and `NetTiller.Core` grants
  it no `InternalsVisibleTo` (a test asserts that), so every scenario reaches the core through public members only; its
  driver facade tests check that each wrapper hands on its arguments and the cancellation token, and which wrappers ask
  the write gate
- **Internals of `NetTiller.Core`**: a test that needs them (`DeviceSession.BasePrompt` or `EnableAsync`, for example)
  stays in `NetTiller.Core.Tests` and reaches a vendor driver through `AllDrivers.Registry`. A vendor driver package
  grants `InternalsVisibleTo` to its own test project only, so that project sees the public surface of the core and the
  internals of its own package (the option-based commit entry points of the Junos and PAN-OS drivers, for example)

---

## Security Considerations

This repository has no KeyVault or cloud secret-manager wiring, so do not reference one without adding it first.

---

## Key Reference Files

| File | Purpose |
|------|---------|
| [`OAuth2ClientOptions.cs`](../../src/foundation/Http/Options/OAuth2ClientOptions.cs) | Options pattern, XML docs example |
| [`OAuth2TokenHandler.cs`](../../src/foundation/Http/Handlers/OAuth2TokenHandler.cs) | Handler pattern, semaphore, dispose |
| [`CoreHttpServiceCollectionExtensions.cs`](../../src/foundation/Http/CoreHttpServiceCollectionExtensions.cs) | Service registration pattern |
| [`WorkflowConstants.cs`](../../src/workflow/Workflow/WorkflowConstants.cs) | Workflow naming constants |
| [`OpsRotaPlusDataOperations.cs`](../../src/opsrotaplus/PostgreSQL/OpsRotaPlusDataOperations.cs) | Repository implementation reference |

---

*For architectural layer rules and dependency conventions, see [the architecture page](architecture.md)*  
*XML documentation follows the `dotnet:csharp` skill's XML documentation profile.*
