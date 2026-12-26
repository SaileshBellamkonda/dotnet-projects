# Workflow step libraries — contributor notes

## 8. OpsRotaPlus step contracts — no implementation yet

**`OpsRotaPlus.Workflow.Abstractions`** (`GoldBull.OpsRotaPlus.Workflow`, under `src/opsrotaplus/Workflow/Abstractions/`)
defines eight interfaces for OpsRotaPlus on-call/escalation automation as workflow steps. Every asynchronous method of
them takes a `CancellationToken cancellationToken = default` as its last parameter, which an implementation must observe
(a reflection test in `OpsRotaPlus.Workflow.Abstractions.Tests` fails when a method lacks it):

- `IOpsRotaPlusCoreSteps`: rule/resource/escalation-matrix resolution (`GetApplicableAutomationRuleAsync`,
  `GetNextAvailableResourceAsync`, `GetApplicableEscalationMatrixIdAsync`).
- `IOpsRotaPlusEmailNotificationSteps`, `IOpsRotaPlusPhoneCallNotificationSteps`,
  `IOpsRotaPlusPushNotificationSteps`, `IOpsRotaPlusSlackNotificationSteps`, `IOpsRotaPlusSmsNotificationSteps`,
  `IOpsRotaPlusTeamsNotificationSteps`: one method each to send a notification over that channel (plus the
  `GetPhoneCallStatusAsync` status lookup on the phone steps, and `IOpsRotaPlusSmsStatusSteps` with `GetSmsStatusAsync`,
  its own interface because not every SMS vendor can report a status). There is
  no `IOpsRotaPlusWebhookNotificationSteps`, although there is a webhook notification service
  (`IOpsRotaPlusWebhookNotificationService`, see below).

This project references `OpsRotaPlus.Abstractions` alone (for the `SmsStatus`/`PhoneCallStatus` enums two of the
step signatures return) and not `Workflow`, the engine: none of these eight interfaces' methods carry a
`[Step(Name = ..., Version = ...)]` attribute, use `StepResponse<T>`, or name any other engine type, so the project
needs no reference to the workflow engine yet. The architecture rule allows one: a `nettiller`, `servicenow` or
`opsrotaplus` project with a `Workflow` name segment below a `Workflow` folder may reference `Workflow`
([the sanctioned cross-product exceptions](../architecture.md#the-sanctioned-cross-product-exceptions)).

**`OpsRotaPlus.Workflow`** (`GoldBull.OpsRotaPlus.Workflow`, under `src/opsrotaplus/Workflow/`) is the sibling
implementation project, and it is **deliberately empty**: no `.cs` files beyond the project file itself, which
does nothing but reference the `Abstractions` sibling. It is kept as a real project rather than deferred so the
contract/implementation pair and its package ID are settled ahead of publishing, mirroring the
`Workflow.Abstractions`/`Workflow` pair in the workflow product itself. No other project in the solution implements
any `IOpsRotaPlus*Steps` interface (confirmed by a repo-wide search for the interface names).

Do not confuse either of these with the separate, already-implemented `OpsRotaPlus.Abstractions` family
(`IOpsRotaPlusEmailNotificationService` and friends, under `src/opsrotaplus/Abstractions/`): that is OpsRotaPlus's
own domain-service layer, with real `OpsRotaPlus.Notifications.Twilio`/`OpsRotaPlus.PostgreSQL` implementations; it
is unrelated to these step-shaped contracts and is out of scope for this document.

Even a future implementation could not be picked up by `AddAnnotatedStepsFromInterface<T>`
without a `[Step]` attribute being added to these interfaces first: the contracts are the interface shape only,
not yet the registration contract.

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
   from whichever of the two projects actually names an engine type; `OpsRotaPlus.Workflow.Abstractions` ([§8](#8-opsrotaplus-step-contracts--no-implementation-yet))
   is the counter-example: its interfaces don't carry `[Step]` or return `StepResponse<T>`, so it references only
   its own product's `.Abstractions` project, not `Workflow`. When the product's workflow layer also has its own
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
5. **XML docs**: every public interface, method, and DTO needs full XML documentation per the `dotnet:csharp` skill's
   XML documentation profile; the existing libraries are dense with `<remarks>`/`<example>` blocks worth matching for
   consistency.

## 10. Connections and the step catalogue

Rules for a library whose steps reach an external service. What a user of a connection sees is in
[Workflow connections](../../guide/workflow/connections.md).

- Take the name of a connection as input, never an address or a credential. Reference
  `GoldBull.Connections.Abstractions`; the host registers the implementation. `Workflow.Steps.Connections` is the
  example.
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
