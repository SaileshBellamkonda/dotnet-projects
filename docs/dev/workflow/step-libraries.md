# Workflow step libraries — contributor notes

## 8. OpsRotaPlus steps

**`OpsRotaPlus.Workflow.Abstractions`** (`GoldBull.OpsRotaPlus.Workflow`, under `src/opsrotaplus/Workflow/Abstractions/`)
declares the step interfaces: `IOpsRotaPlusCoreSteps`, one notification interface for each of email, SMS, phone call,
push, Slack, Teams and webhook, `IOpsRotaPlusSmsStatusSteps` (its own interface because not every SMS vendor can report a
status) and `IOpsRotaPlusEscalationSteps`. Every method is a `V1` `[Step]` named `OpsRotaPlus/` and the method name
without `Async`, and takes a `CancellationToken` as its last parameter, which an implementation must observe. The project
references `Workflow` and `OpsRotaPlus.Abstractions`, an edge the architecture rules allow
([the sanctioned cross-product exceptions](../architecture.md#the-sanctioned-cross-product-exceptions)).

**`OpsRotaPlus.Workflow`** (under `src/opsrotaplus/Workflow/`) implements them, and holds the escalation workflow and the
alert service. `AddOpsRotaPlusSteps` registers the send and lookup steps, `AddOpsRotaPlusEscalationWorkflow` the
escalation, `AddOpsRotaPlusAlertService` the service. Two conventions differ from the other libraries, both so that no
contact detail reaches history:

- a step takes ids and names, never an address, and host text is `MaskedText` or `MaskedJson`;
- an exception of a provider, connection or contact resolver is replaced by a `NotificationFailedException`, not wrapped
  in a `StepFailureException`.

The `OpsRotaPlus.Abstractions` services (`IOpsRotaPlusEmailNotificationService` and the others) are the domain layer
that the steps call, and have no step shape.

## 9. Adding a new step library

Data, Http, Mail and SSH are the default pattern to follow; ServiceNow's two-project split (and NetTiller's
three-project one, [§7](../../guide/workflow/step-libraries.md#7-nettiller)) is the exception, taken only when a library needs a sanctioned cross-product
edge back to the workflow engine.

1. **Default, one merged project**: `Workflow.Steps.{X}` under `src/workflow/Steps/{X}/`, referencing `Workflow`
   directly (which itself carries `Workflow.Abstractions` transitively, for `WorkflowInfrastructureMeter`,
   and the foundation `Logging.Abstractions` project, for the `LogException` logging extension) plus whatever external client the library wraps (a new foundation
   project, or an existing one like `Http`). Everything (the interface, its DTOs, the `Internal/` implementation
   class, and the DI extension) lives in this one project, one namespace `GoldBull.Workflow.Steps.{X}`. This is what Data, Http, Mail and SSH all do today, and is the pattern to follow unless step 2 applies.
   Define `I{X}Steps` with one method per operation, each decorated `[Step(Name = "{X}/{Operation}", Version =
   "V1")]`. Existing libraries are inconsistent on DTO base types and either convention is precedented:
   `JsonHttpRequestV1`/`JsonHttpResponseV1` and `EmailNotificationDataV1` derive from `BaseInput`/`BaseResult`,
   while the ServiceNow DTOs (`ServiceNowImportSetResponse`, `ServiceNowParms`, …) are plain classes with no base
   type. Pick `BaseInput`/`BaseResult` for a new library unless there is a specific reason not to. Prefer
   `StepResponse<T>` as the return wrapper unless the operation has no meaningful failure payload to carry
   (`IJsonHttpSteps`, `IEmailSteps`). Put the implementation class under `Internal/`, `internal sealed`, suppress
   `CA1812` with a justification (it is instantiated via reflection through `MethodStep`), wrap every external-call
   exception in `StepFailureException`, and instrument with a `Meter` (reuse `WorkflowInfrastructureMeter.Instance`
   when no `IMeterFactory` is supplied).
2. **ServiceNow-style split, only for a sanctioned cross-product exception.** When the step contracts and
   implementation are knowledge that belongs to a different product (not the workflow engine itself) and that
   product needs to reference the workflow engine for `[Step]`/`StepResponse<T>`/`IWorkflowWorkerBuilder`, put the
   library under that product's own directory instead of `src/workflow/Steps/`, split into
   `{Product}.Workflow.Abstractions` (contracts) and `{Product}.Workflow` (implementation), mirroring
   `ServiceNow.Workflow.Abstractions`/`ServiceNow.Workflow` under `src/servicenow/Workflow/`. Reference `Workflow`
   from whichever of the two projects actually names an engine type, as `OpsRotaPlus.Workflow.Abstractions`
   ([§8](#8-opsrotaplus-steps)) does for `[Step]`. When the product's workflow layer also has its own
   pre-built *workflows* built on top of the steps (not just the steps themselves), a third project can split
   further, as NetTiller's does (`NetTiller.Workflow` for the workflows, `NetTiller.Workflow.Steps` for the step
   library, both against `NetTiller.Workflow.Abstractions`, see [§7](../../guide/workflow/step-libraries.md#7-nettiller)); that split is a product-specific
   choice, not part of the pattern itself. No list is edited for a `nettiller` or `servicenow` project with a `Workflow`
   name segment below a `Workflow` folder: it qualifies by its name and folder. A library of any other product needs the
   predicate `SanctionedEngineTarget` of `test/architecture/ProductArchitectureRuleTests.cs` extended, which both the
   direct-edge and the transitive-closure rules consult; that is a design decision.
3. **DI extension**: `{Family}WorkerBuilderExtensions.Add{X}Steps(this IWorkflowWorkerBuilder builder, string? serviceKey = null, ...)`
   in the implementation project's root namespace (the merged project itself, or the `{Product}.Workflow` project
   when split). Register the implementation (keyed when `serviceKey` is supplied, via
   `TryAddKeyedTransient`/`TryAddTransient`), then call `builder.AddAnnotatedStepsFromInterface<I{X}Steps>(serviceKey)`
   to auto-register every `[Step]`-attributed method; call it once per interface when the project exposes more
   than one, as SSH does for `ISshSteps`/`ISftpSteps`.
4. **Tests**: Data, Http, Mail and SSH each have a test project under `test/workflow/Steps/{X}/`. The Data, Http and
   Mail ones test cancellation only; ServiceNow's (`test/servicenow/Workflow`) cover its ticket-dedup feature and the
   Table API step envelopes. SSH (`test/workflow/Steps/Ssh/`) is the broadest and is the layout to mirror for a new
   merged project
   (`test/workflow/Steps/{X}/`, or `test/servicenow/Workflow/{,Abstractions}/`-style split for a cross-product one),
   written with xUnit, with NSubstitute where a dependency needs replacing, and following the repository's testing
   rules in `docs/dev/code-standards.md` (SSH's own connection-building logic needed no substitutes, being pure/hermetic).
   A library that talks to a server also tests against a real one in a container (`Category=Docker`), as the SFTP tests
   do with OpenSSH and the FTP tests with pure-ftpd and vsftpd. `test/workflow/Steps/Ftp` has a fake server as well, for
   replies that a real server cannot be made to send.
5. **XML docs**: every public interface, method, and DTO needs full XML documentation per the `dotnet:csharp` skill's
   XML documentation profile; the existing libraries are dense with `<remarks>`/`<example>` blocks worth matching for
   consistency.

## 10. Connections and the step catalogue

Rules for a library whose steps reach an external service. What a user of a connection sees is in
[Workflow connections](../../guide/workflow/connections.md).

- Take the name of a connection as input, never an address or a credential. Reference
  `GoldBull.Connections.Abstractions`; the host registers the implementation. `Workflow.Steps.Connections` is the
  example. `Workflow.Steps.Ftp` shows a library whose client opens its own connections, so the address rules and limits
  of a connection do not reach it.
- Call a vendor's REST API without its SDK: a thin client over the `HttpClient` of the connection, with source-generated
  JSON. An SDK sends requests of its own, which pass by the authentication, limits and address rules of the connection.
  The Slack, Teams, GitHub, GitLab, Azure DevOps and Jira libraries are built this way and add no package reference.
- Mark every input member that names a connection with `[ConnectionName("<type>")]` and every secret one with
  `[SecretValue]`, then set `ConnectionsMarked = true` on `[Step]` or `[Workflow]`. The worker publishes it as true only
  when the derived input schema shows each mark. It is kept in the worker registry; the REST API does not return it and
  nothing in this repository reads it yet.
- Set `Label` and `Description` on each step, for the
  [step catalogue](../../guide/workflow/step-libraries.md#11-the-step-catalogue).
- Take a `StepRunContext` parameter and pass its `StepName` to `GetClientAsync` or `GetForStepAsync`, so that
  `AllowedSteps` applies. Build request addresses with `ConnectionRequestUri.Create`, and do not change the headers
  of the shared client.
- A service that needs its own connection type binds it with the settings reader of the contracts, takes secrets
  through `IConnectionSecrets` and registers an `IConnectionTester`, so that `Connections/Test` can test it.
- A library with allow lists of its own registers a `GuardedConnectionType` for its type, with the prefixes of its
  step names, the service key included, so that other steps reach the connection only when it names them.

See `docs/guide/workflow/authoring-guide.md` for how a workflow author consumes any of this once registered
(`WorkflowBase<TInput, TResult>`, `context.CreateClient<T>()`), and `docs/dev/architecture.md` for the full
product/tier dependency rules this pattern is an instance of.

## 11. REST connectors

`Workflow.Steps.Rest` (`src/workflow/Steps/Rest/`) has no `[Step]` interface: its steps come from a connector document.
What a user sees is in [REST connectors defined as data](../../guide/workflow/rest-connectors.md).

- **One step per operation.** `AddRestConnector` registers a `RestOperationStep` for each operation and describes it,
  so each has its own input schema in the step catalogue and its own name for `AllowedSteps`.
- **The input is positional.** It is the array `[connection, arguments, idempotencyKey]`, the last two optional, which
  is what `ScheduleStep(name, version, ...)` sends.
- **Published steps** are one [step prefix](engine-and-storage.md#step-name-prefixes), `RestPublished/`, over the same
  `RestOperationStep`: it reads the connector, the operation and the version from the scheduled name, and loads the
  document through `IWorkflowConnectorStore`, with a bounded cache keyed by name and version and checked by SHA-256.
- **The API does not reference the library.** It reaches the loader and the importer through
  `IWorkflowConnectorValidator` and `IWorkflowConnectorImporter` of `Workflow.Abstractions`, which the host registers.
- **A new paging style** is added to `PagingStyle` and `ConnectionPager` in `foundation/Connections`. The loader reads
  it by its camel case name without further change, so add its required members to `RestOperationRules.CheckPaging`, and
  check `RestOperationStep.CheckApiKeyNames` when the style sets a query parameter.

## 12. Message consumers and the trigger core

A broker library has steps that send and a consumer that starts a workflow, or raises an event, for each message.
What the consumers share is in `GoldBull.Workflow.Triggers` (`src/workflow/Triggers/`): message keys, instance ids,
filtering, the dispatch and its repeats. It references `Workflow` and the foundation `Json` and `Utils` projects, and
no broker SDK. Its options and outcomes are in its `README.md`; what a user of a broker sees is in
[Workflow messaging](../../guide/workflow/messaging.md).

`Workflow.Steps.{RabbitMq,ServiceBus,Kafka,Sqs}` each reference it and register a consumer the same way. Follow them
for another broker:

- `Add{Broker}WorkflowConsumer(this IServiceCollection services, string name, Action<{Broker}ConsumerOptions> configure)`
  in `{Broker}ServiceCollectionExtensions`. It validates the named options with `ValidateOnStart`.
- The trigger subscription is registered under the same name, with
  `AddWorkflowTrigger(name, trigger => configure(new {Broker}ConsumerOptions(trigger)))`. One `configure` delegate
  sets the broker options and the trigger options, so it runs more than once and must only set options.
- `Internal/{Broker}Registration.AddShared` adds what the steps and the consumer share: the connector, the connection
  tester, the start check for the connection services and the `GuardedConnectionType` with the `{Broker}/` prefix.
- The consumer is a `BackgroundService` added with `AddSingleton<IHostedService>`. `AddHostedService` adds one service
  for each type, so a second subscription would get no consumer.
- It asks for its connection with `GetForStepAsync` and the step name `{Broker}/Consume`. A connection that lists
  `AllowedSteps` has to admit that name.
- It waits on `IWorkflowTriggerProcessor.WaitWhileHoldingAsync` before it takes more messages, and passes each one to
  `ProcessAsync`. A `Rejected` result is dead lettered; every other outcome is acknowledged. A message whose dead
  letter is not confirmed is not acknowledged.
- A message can stay with the processor for minutes, so the consumer keeps the broker's lock on it alive where the
  broker has one.
- A failing broker does not stop the host: the consumer logs, waits as `WorkflowTriggerOptions.Backoff` says and
  connects again.
