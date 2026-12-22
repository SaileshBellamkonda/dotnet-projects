# ITSM ticket dedup — contributor notes

## 11. Adding another ITSM product

The step contract, the DTOs, the validation and the template-method base class (`TicketDedupStepsBase`) are written so
that they do not depend on ServiceNow, but they are **housed in the `servicenow` product**
(`ServiceNow.Workflow.Abstractions`, [2](../guide/itsm-ticket-dedup/index.md#2-projects-packages-and-layering)). That has a consequence for a second ITSM
product: a project of another product cannot reference `ServiceNow.Workflow.Abstractions` (or `ServiceNow.Workflow`),
because the dependency rules forbid a cross-product edge unless the target is `foundation/` or a sanctioned exception
([the sanctioned cross-product exceptions](architecture.md#the-sanctioned-cross-product-exceptions)). Foundation cannot take the code over
either, because foundation may not reference `Workflow`, and the contract carries `[Step]`, `BaseInput` and
`BaseResult`. Reusing the base from a new product therefore needs a **new sanctioned architecture exception** (or moving
the shared part into a project both products may reference, which needs an exception of its own for its edge to
`Workflow`). The rule keeps no list of edges (it sanctions only the engine edge, by name and folder,
`SanctionedEngineTarget` in `ProductArchitectureRuleTests`), so the exception is a change to the rule and to
`architecture.md`. That is a design decision, not a coding step. A host (an `Apps.*` composition root) may wire several
products together regardless.

Once the dependency is permitted, the adapter is: create an adapter project (a Library-tier project of the new product,
referencing `Workflow`, `ServiceNow.Workflow.Abstractions` and the product's client) and derive from
`TicketDedupStepsBase`. The base class implements `FindDuplicatesV1Async` and `ResolveDuplicatesV1Async`; its constructor
takes the `IJsonLogicEngine` that parses and applies the comparison rule (the adapter forwards the one the container
injects, which the registration extensions make sure exists), and the product supplies:

| Member | Contract |
|---|---|
| `string IdField` | The field holding the ticket number (`number`). Every returned row must have a non-blank value |
| `string RecordIdField` | The field holding the product's internal id (`sys_id`). Every returned row must have a non-blank value; it is the ticket's identity |
| `string DefaultOrderField` | The field used for `OrderBy` when the input names none (`sys_created_on`) |
| `Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> QueryTicketsAsync(TicketQuery query, CancellationToken)` | Return the tickets of **one** group, in the requested order, **at most `query.Limit` rows** (the base asks for `MaxTicketsPerGroup + 1` to detect truncation), each row holding every field in `query.Fields` (a missing value is `null`). Interpret `AssignmentGroup` (name or id), `Filter` (product-native syntax), `OrderBy`, `OrderDescending` and `UseDisplayValues`. Return an empty list for no tickets, never `null`. Throw on failure: it surfaces as `FindFailed` |
| `Task<TicketResolveStatus> ResolveTicketAsync(string ticketType, TicketDuplicateResolveItemV1 item, IReadOnlyDictionary<string, string> fields, CancellationToken)` | Apply the already-expanded `fields` to `item.Duplicate`. Return `Resolved`, `NotFound` or `Skipped`; **throw** for a failure (the base records it as that ticket's `Failed` outcome). Must be idempotent |
| `protected virtual bool IsDuplicate(JsonLogicRule rule, JsonObject data)` | Optional. Defaults to evaluating the parsed JsonLogic rule against the pair; override to add a product-specific pre-check |

`TicketQuery` is `TicketQuery(TicketType, AssignmentGroup, Fields, Limit) { Filter, OrderBy, OrderDescending,
UseDisplayValues, AdditionalData }`. The `CancellationToken` of both methods is the step's: pass it to every call to the
product, so a find that the engine cancels stops promptly. An `OperationCanceledException` is a cancellation only while
that token is cancelled; one thrown while it is live (a timeout of the product's own call) is a failure: the base turns
it into a `TimeoutException` for the find (a transient failure, so the workflow retries it) and records that ticket as
`Failed` for the resolve. Validate every name that reaches a URL or a query before sending anything, and never log
response bodies, filters or group names.

Register it like the ServiceNow method: `TryAdd(Keyed)Transient<ITicketDedupSteps>` for the product, then
`builder.AddAnnotatedStepsFromInterface<ITicketDedupSteps>(serviceKey)`, in an
`AddITSM<Product>TicketDedupSteps(this IWorkflowWorkerBuilder, string? serviceKey = null, ...)` extension. Nothing else
changes: the workflow, the DTOs and the rule are the same. The Durable Task adapter has the same constraint and the same
recipe ([16.7](#167-adding-another-itsm-product)).

## 15. Testing

All four test projects are hermetic (no Docker, no network) and run in the CI jobs of their products.

| Project | Path | Covers |
|---|---|---|
| `Json.Tests` | `test/foundation/Json` | The JSON Logic engine, shared with the rest of the repository ([JSON](../guide/json/index.md)): the case files, the five text operators in every mode, `JsonLogicTextTransforms`, the regex limits, the `~=` timeout, custom operators, the opt-in extension operators and the limits |
| `ServiceNow.Workflow.Tests` | `test/servicenow/Workflow` | Scope defaults, the matcher, derived fields, validation, the step base (with a fake product), DTO serialization with the engine's JSON options and the credential-name ban, the workflow on a replay harness with a virtual clock (modeled on NetTiller's, [the NetTiller replay harness](nettiller/testing.md#134-the-workflow-replay-harness-testnettillerworkflowharness)), the override scenario, registration, and a source scan of `Workflows/` for forbidden APIs (`SourceHygieneTests`); the query builder, the steps against a stubbed HTTP handler through the real Refit client (query string, paging, truncation, PATCH, 404), and step registration (keyed, unkeyed, alongside the Table API steps) |
| `ServiceNow.DTFx.Tests` | `test/servicenow/DTFx` | The Durable Task adapter ([16](../guide/itsm-ticket-dedup/09-resolving-servicenow-and-the-durable-task-adapter.md#16-the-durable-task-adapter)), one project for both `ServiceNow.DTFx` projects: the contract and planning tests again for the DTFx copy (scope defaults, matcher, derived fields, validation, the activity base with a fake product, DTO serialization and the credential-name ban); a wire-format golden file for every DTO and for the ServiceNow REST types the activities share (`WireGolden` of `test/dtfx/Testing`); the orchestrations on a real in-process Durable Task engine against fake activities, each finished history replayed offline to prove the body is deterministic, with the override scenario, registration and a source scan of `Orchestrations/` for forbidden APIs (`SourceHygieneTests`); the query builder, and the ServiceNow ticket-dedup and Table API activities against a stubbed HTTP handler through the real Refit client |
| `ServiceNow.Api.Client.Tests` | `test/servicenow/Api/Client` | The HTTP retry layer of the ServiceNow client, against a scripted handler with the delays set to zero through the named retry options; the response transformer that unwraps the `{"result": ...}` envelope for the generic table and attachment methods and leaves the legacy methods, Import Set calls, errors and non-JSON bodies alone; the default serialization without reflection (URLs, bodies, `object` values, a type of the host refused) and of the Import Set response; the cloning of the request parameters and the table client extensions |

The three description scenarios of [7.1](../guide/itsm-ticket-dedup/06-comparison-rule-and-descriptions.md#71-three-recipes) are each tested written both ways, with the operators and with
`DerivedFields`, and must give the same result. In the workflow project, `TicketDedupDtoSerializationTests` round-trips the DTOs through the
engine's JSON options, including a rule whose literals look like a date and like `1.10`, which must come back as written
([6.1](../guide/itsm-ticket-dedup/06-comparison-rule-and-descriptions.md#61-building-the-rule)); the same-named class of the DTFx project pins the normalization of [16.4](../guide/itsm-ticket-dedup/09-resolving-servicenow-and-the-durable-task-adapter.md#164-wire-format).

### 16.1 Projects and layering

`ServiceNow.DTFx.Abstractions` (Contract) and `ServiceNow.DTFx` (Library) are in the table of
[2](../guide/itsm-ticket-dedup/index.md#2-projects-packages-and-layering); they build on `DTFx.Core`, the Durable Task base library of the `dtfx` product.

- **The edges.** Both reference `DTFx.Core`: engine edges, sanctioned by project name and folder
  (`ProductArchitectureRuleTests.SanctionedEngineTarget`) like the edges to `Workflow`
  ([the sanctioned cross-product exceptions](architecture.md#the-sanctioned-cross-product-exceptions)). Within the
  product they reference `ServiceNow.Api.Client`, whose types the Table and Import API activity contracts name
  ([16.6](../guide/itsm-ticket-dedup/09-resolving-servicenow-and-the-durable-task-adapter.md#166-the-servicenow-rest-client)). The contract project also references the foundation project `Json`, which holds the JSON Logic engine.
- **The contract is duplicated, not shared.** `DTFxAndWorkflow_ShouldNeverReferenceEachOther` (the
  [isolation rule](dtfx/internals.md#the-isolation-rule)) forbids a Durable Task project from reaching a workflow project and the
  other way round, so `ServiceNow.DTFx.Abstractions` carries its own copy of the
  DTOs, validation, placeholder expansion, matcher, rule analysis and derived-field engine. DTO names, members and defaults
  are the same; the code differs only in namespace, constants class, rule type and cancellation (16.3). A change to the
  matching, validation or placeholders has to be made in both copies.

### 16.7 Adding another ITSM product

The constraint of [11](#11-adding-another-itsm-product) holds here too: another product's DTFx project cannot reference
`ServiceNow.DTFx.Abstractions` without a change to the architecture rule that sanctions it
(`ProductArchitectureRuleTests`), and since that project references `ServiceNow.Api.Client`, reusing the base class also brings the ServiceNow REST client into the
closure. Given such an exception, or a shared contract project, a new product provides:

- **A DTFx project** that references `DTFx.Core` (an exception of its own), the contract project and its client, nothing of the
  workflow family, sets `IsAotCompatible` to `false`, and lists its namespaces in `build/Project.props`.
- **An activity class** deriving from `TicketDedupActivitiesBase` with `IdField`, `RecordIdField`, `DefaultOrderField`,
  `QueryTicketsAsync` and `ResolveTicketAsync` as in the table of [11](#11-adding-another-itsm-product), a constructor that forwards the
  injected `IJsonLogicEngine`, and optionally
  `IsDuplicate`. The token is always `CancellationToken.None`. A query failure is thrown and fails the find activity
  (`ServiceNow.DTFx` wraps it in a `DurableTaskFailureException` that keeps the original, see the caveat in
  [16.5](../guide/itsm-ticket-dedup/09-resolving-servicenow-and-the-durable-task-adapter.md#165-retry-timeouts-and-idempotency)); throw `ArgumentException` or `InvalidOperationException` only for failures a
  retry cannot fix, because the orchestration does not retry them.
  `ResolveTicketAsync` returns `Resolved`, `NotFound` or `Skipped`, or throws for that ticket's failure.
- **A registration extension**, `AddITSM<Product>TicketDedupActivities(this IDurableTaskWorkerBuilder, string? serviceKey = null, ...)`,
  that calls `TryAdd(Keyed)Transient<ITicketDedupActivities>` and then `AddAnnotatedActivitiesFromInterface<ITicketDedupActivities>(serviceKey)`.
  The orchestration is unchanged. Two products on one worker need distinct service keys, or their activity names collide.
