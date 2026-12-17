# ITSM Ticket Dedup: Finding and Closing Duplicate Tickets

> **Scope**: This guide documents the ticket-dedup feature: a Workflow engine workflow that finds duplicate ITSM tickets
> inside one assignment group or across an ordered list of groups, decides "duplicate" with a caller-supplied
> [JsonLogic](https://jsonlogic.com/) rule, and (by default) resolves the duplicates. It also covers the text operators
> of the JSON Logic engine in `GoldBull.Json` and the `DerivedFields` input that make description comparisons possible. Coding standards are
> not restated here; see `docs/dev/code-standards.md` and the `dotnet:csharp` skill's XML documentation
> profile.
> Layering rules are in `docs/dev/architecture.md`. The engine itself is described in
> [`workflow/`](../workflow/index.md). Sections 1 to 15 describe the feature on the Workflow engine;
> [16](09-resolving-servicenow-and-the-durable-task-adapter.md#16-the-durable-task-adapter) covers the Durable Task Framework adapter.

A run reads the tickets of each assignment group from the ITSM product, compares them pair by pair with the rule, and
reports, for every ticket that has duplicates, which tickets duplicate it. Unless `DryRun` is set, it then closes the
duplicates with a field update. The workflow and the step contract are product-agnostic in design; ServiceNow is the
first product with an implementation, and they live in the `servicenow` product ([2](#2-projects-packages-and-layering),
[11](09-resolving-servicenow-and-the-durable-task-adapter.md#11-adding-another-itsm-product)).

The feature has two adapters over the same design: one on the Workflow engine (sections 1 to 15) and one on the Durable Task
Framework ([16](09-resolving-servicenow-and-the-durable-task-adapter.md#16-the-durable-task-adapter)). Sections 4 to 9, 12 and 13 apply to both; [16.3](09-resolving-servicenow-and-the-durable-task-adapter.md#163-differences-from-the-workflow-adapter)
lists where they differ.

## Table of Contents

- [1. How a run works](#1-how-a-run-works)
- [2. Projects, packages and layering](#2-projects-packages-and-layering)
- [3. Registration and starting a run](#3-registration-and-starting-a-run)
- [4. Inputs and defaults](#4-inputs-and-defaults)
- [5. Matching](#5-matching)
  - [5.1 Scope](#51-scope)
  - [5.2 Order, claim-once and no chains](#52-order-claim-once-and-no-chains)
  - [5.3 Exact-match buckets](#53-exact-match-buckets)
  - [5.4 The comparison budget](#54-the-comparison-budget)
- [6. The comparison rule](06-comparison-rule-and-descriptions.md#6-the-comparison-rule)
  - [6.1 Building the rule](06-comparison-rule-and-descriptions.md#61-building-the-rule)
  - [6.2 Custom operators](06-comparison-rule-and-descriptions.md#62-custom-operators)
- [7. Comparing descriptions](06-comparison-rule-and-descriptions.md#7-comparing-descriptions)
  - [7.1 Three recipes](06-comparison-rule-and-descriptions.md#71-three-recipes)
  - [7.2 Line match modes](06-comparison-rule-and-descriptions.md#72-line-match-modes)
  - [7.3 Operator reference](06-comparison-rule-and-descriptions.md#73-operator-reference)
  - [7.4 Derived fields](06-comparison-rule-and-descriptions.md#74-derived-fields)
  - [7.5 Choosing between operators and derived fields](06-comparison-rule-and-descriptions.md#75-choosing-between-operators-and-derived-fields)
  - [7.6 Regular-expression limits](06-comparison-rule-and-descriptions.md#76-regular-expression-limits)
- [8. The result](06-comparison-rule-and-descriptions.md#8-the-result)
- [9. Resolving duplicates](09-resolving-servicenow-and-the-durable-task-adapter.md#9-resolving-duplicates)
- [10. Overriding resolution](09-resolving-servicenow-and-the-durable-task-adapter.md#10-overriding-resolution)
- [11. Adding another ITSM product](09-resolving-servicenow-and-the-durable-task-adapter.md#11-adding-another-itsm-product)
- [12. ServiceNow specifics](09-resolving-servicenow-and-the-durable-task-adapter.md#12-servicenow-specifics)
- [13. Limits](09-resolving-servicenow-and-the-durable-task-adapter.md#13-limits)
- [14. Known limitations and what is unverified](09-resolving-servicenow-and-the-durable-task-adapter.md#14-known-limitations-and-what-is-unverified)
- [15. Testing](09-resolving-servicenow-and-the-durable-task-adapter.md#15-testing)
- [16. The Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#16-the-durable-task-adapter)
  - [16.1 Projects and layering](09-resolving-servicenow-and-the-durable-task-adapter.md#161-projects-and-layering)
  - [16.2 Registration and starting a run](09-resolving-servicenow-and-the-durable-task-adapter.md#162-registration-and-starting-a-run)
  - [16.3 Differences from the workflow adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#163-differences-from-the-workflow-adapter)
  - [16.4 Wire format](09-resolving-servicenow-and-the-durable-task-adapter.md#164-wire-format)
  - [16.5 Retry, timeouts and idempotency](09-resolving-servicenow-and-the-durable-task-adapter.md#165-retry-timeouts-and-idempotency)
  - [16.6 The ServiceNow REST client](09-resolving-servicenow-and-the-durable-task-adapter.md#166-the-servicenow-rest-client)
  - [16.7 Adding another ITSM product](09-resolving-servicenow-and-the-durable-task-adapter.md#167-adding-another-itsm-product)

---

## 1. How a run works

The workflow is `ITSM/Ticket/Dedup` `V1` (`ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME` and `_VERSION`). It
schedules two steps, `ITSM/Ticket/FindDuplicates` and `ITSM/Ticket/ResolveDuplicates`
(`STEP_TICKET_FIND_DUPLICATES_*` and `STEP_TICKET_RESOLVE_DUPLICATES_*`). In order:

1. **Validate.** `TicketDedupValidation.ValidateInputAll` checks the whole input and collects **every** problem it finds
   ([4](#4-inputs-and-defaults)). An invalid input **faults the workflow instance** with an `ArgumentException`
   (parameter name `input`, the problems in the message) before any step is scheduled; the instance ends `Failed` with
   the problems in its `FailureDetails.ErrorMessage`, and it cannot succeed on a retry. When `DryRun` is `false` and the
   rest of the input is valid, the virtual `ValidateResolution` hook also runs, so a run that would resolve but names no
   resolution faults too (see [9](09-resolving-servicenow-and-the-durable-task-adapter.md#9-resolving-duplicates)). Every failure after this point is reported in the result,
   never thrown.
2. **Resolve the effective scope** once ([5.1](#51-scope)); it is echoed in the result as `EffectiveScope`.
3. **Find.** One `ITSM/Ticket/FindDuplicates` step reads every group, evaluates the rule and returns the duplicate map.
   It is read-only, so the workflow retries it (`Retry`, default 3 attempts, 5 s first interval, backoff 2, 1 min
   maximum, waiting on a durable timer between attempts). A failure that the caller or the configuration caused is
   never retried: the workflow skips the retry when the step's `FailureDetails` is marked non-retriable or has the
   category `FailureCategory.CallerOrConfig` (an `ArgumentException`, `InvalidOperationException`, `FormatException` or
   `KeyNotFoundException`, or a subclass of one), and it looks at every level of the `InnerFailure` chain, not only the
   outermost failure. A failure that remains ends the run with `Succeeded = false` and `ErrorCode = FindFailed`.
4. **Truncated find.** If any group held more than `MaxTicketsPerGroup` tickets or the comparison budget ran out, the
   partial map is returned with `Succeeded = false` and `ErrorCode = FindTruncated`, and **nothing is resolved, also
   in a dry run**. Partial matching could close the wrong tickets.
5. **Stop** if `DryRun` is set or no duplicates were found: `Succeeded = true`, `Resolutions` empty.
6. **Resolve.** The virtual `ResolveDuplicatesAsync` closes the duplicates ([9](09-resolving-servicenow-and-the-durable-task-adapter.md#9-resolving-duplicates),
   [10](09-resolving-servicenow-and-the-durable-task-adapter.md#10-overriding-resolution)). The workflow never retries it.
7. **Report.** Any `Failed` outcome makes the run `Succeeded = false` with `ErrorCode = ResolveFailed`; every outcome
   stays in `Resolutions`.

## 2. Projects, packages and layering

| Project | Path | Package ID / namespace | Tier | Holds |
|---|---|---|---|---|
| `Json` | `src/foundation/Json` | `GoldBull.Json`, namespace `GoldBull.Json.Logic` for the rule engine | Foundation | The JSON Logic engine the comparison rule runs on ([JSON](../json/index.md#2-json-logic)), with the text operators (`excludeLines`, `includeLines`, `extract`, `extractAll`, `replace`) and `JsonLogicTextTransforms` |
| `ServiceNow.Workflow.Abstractions` | `src/servicenow/Workflow/Abstractions` | `GoldBull.ServiceNow.Workflow.Abstractions`, namespace `GoldBull.ServiceNow.Workflow` | Contract | The step contract `ITicketDedupSteps`, `ServiceNowWorkflowConstants`, all DTOs, `TicketDedupValidation`, `TicketDedupScopes`, `TicketResolutionTemplate`, `TicketComparisonRules`, the abstract `TicketDedupStepsBase`, and (internal, in `Planning/`) the matcher, rule analysis and derived-field engine |
| `ServiceNow.Workflow` | `src/servicenow/Workflow` | `GoldBull.ServiceNow.Workflow` (+ `.Workflows`, `.Internal`) | Library | `TicketDedupWorkflowBase<TInput>` and `TicketDedupWorkflowBase` (in `Workflows/`), the default `TicketDedupWorkflow` (internal), `TicketDedupWorkflowSupport` (internal), `ServiceNowTicketDedupSteps` (internal), `ServiceNowTicketQueryBuilder` (internal), `AddITSMTicketDedupWorkflow` and `AddITSMServiceNowTicketDedupSteps` |
| `ServiceNow.DTFx.Abstractions` | `src/servicenow/DTFx/Abstractions` | `GoldBull.ServiceNow.DTFx.Abstractions`, namespace `GoldBull.ServiceNow.DTFx` | Contract | The Durable Task copy of the contract ([16](09-resolving-servicenow-and-the-durable-task-adapter.md#16-the-durable-task-adapter)): `ITicketDedupActivities`, `ServiceNowDTFxConstants`, all DTOs, `TicketDedupValidation`, `TicketDedupScopes`, `TicketResolutionTemplate`, `TicketComparisonRules`, the abstract `TicketDedupActivitiesBase`, the contracts of the Table and Import API activities, and (internal, in `Planning/`) the matcher, rule analysis and derived-field engine |
| `ServiceNow.DTFx` | `src/servicenow/DTFx` | `GoldBull.ServiceNow.DTFx` (+ `.Orchestrations`, `.Internal`) | Library | `TicketDedupOrchestrationBase<TInput>` and `TicketDedupOrchestrationBase` (in `Orchestrations/`), the default `TicketDedupOrchestration` (internal), `ServiceNowTicketDedupActivities` and the Table and Import API activities (internal), `ServiceNowTicketQueryBuilder` (internal), and the `AddITSM...` worker-builder extensions |
| `DTFx.Core` | `src/dtfx/Core` | `GoldBull.DTFx.Core` | Library | The Durable Task base library the two `ServiceNow.DTFx` projects build on: `OrchestrationBase<TInput, TResult>`, `BaseInput`, `BaseResult`, `ActivityResponse<T>`, `AddAnnotatedActivitiesFromInterface` |
| `ServiceNow.Api.Client` | `src/servicenow/Api/Client` | `GoldBull.ServiceNow.Api.Client` | Library | The Table API client the steps and activities call, and its HTTP retry layer ([12](09-resolving-servicenow-and-the-durable-task-adapter.md#12-servicenow-specifics)) |

Both `ServiceNow.Workflow` projects share the namespace `GoldBull.ServiceNow.Workflow`: `.Abstractions` is trimmed from
the contract project's namespace, and `src/servicenow/Workflow/Directory.Build.props` pins the name both derive it from
(see `docs/dev/architecture.md#namespace-conventions`). The workflows are in the sub-namespace `.Workflows`
and the ServiceNow-specific step classes in `.Internal`. The two `ServiceNow.DTFx` projects share `GoldBull.ServiceNow.DTFx` the
same way, with no `Directory.Build.props` override: the `.Abstractions` trim alone produces it. Their orchestrations are in
`.Orchestrations` and the ServiceNow-specific activity classes in `.Internal`.

**Layering.** On the Workflow engine, ticket dedup adds no project and no cross-product edge (the Durable Task adapter's
projects and their edge to `DTFx.Core` are in [16.1](09-resolving-servicenow-and-the-durable-task-adapter.md#161-projects-and-layering)). `ServiceNow.Workflow.Abstractions` and
`ServiceNow.Workflow` already hold the sanctioned edge to `Workflow` that the step contracts need
(`docs/dev/architecture.md#the-sanctioned-cross-product-exceptions`), and `Json` is foundation, which any
project may reference. Within a product any tier may reference any tier, so the template-method base class
(`TicketDedupStepsBase`) could in principle sit beside the workflow. It sits in the Contract project because that
project is what an ITSM adapter implements against: the step contract, the DTOs, the validation, the rule planning and
the product-independent base are in one place, and the Library project holds only what runs the workflow and talks to
ServiceNow. The architecture tests (`test/architecture`) enforce the dependency rules.

## 3. Registration and starting a run

```csharp
// The host attaches authentication to this named client; nothing in the ticket-dedup code does it (see 14).
services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com/"));

services.AddWorkflowWorker(worker =>
{
    worker.AddITSMTicketDedupWorkflow();         // ServiceNow.Workflow: the workflow
    worker.AddITSMServiceNowTicketDedupSteps();  // ServiceNow.Workflow: the ServiceNow steps
});
```

The host also registers a workflow store and, to start runs from code, `AddWorkflowClient()`; see
[`workflow/authoring-guide.md` section 6](../workflow/authoring-guide-retries-entities-and-registration.md#6-registration).

| Method | Parameters | Effect |
|---|---|---|
| `AddITSMTicketDedupWorkflow()` | none | Registers the default workflow `ITSM/Ticket/Dedup` `V1` |
| `AddITSMTicketDedupWorkflow<TWorkflow>()` | `TWorkflow : WorkflowDefinition` | Registers a subclass of the base (see [10](09-resolving-servicenow-and-the-durable-task-adapter.md#10-overriding-resolution)) under its own name and version, instead of or next to the default. Throws `InvalidOperationException` if the type is abstract or lacks its **own** `[Workflow]` attribute: the base classes carry none, and an attribute inherited from a base class is not accepted, so a subclass that forgets its own cannot register under its base's name and version |
| `AddITSMServiceNowTicketDedupSteps(serviceKey = null, tableApiClientServiceKey = null, httpClientName = null, settings = null)` | all optional | Registers the Table API client under `tableApiClientServiceKey` (a blank value means `serviceKey` when one is given, so that two instances never share a client, otherwise `"ServiceNow"`; the named `HttpClient` defaults to the same name) and `ITicketDedupSteps` (transient, or keyed transient when `serviceKey` is set), then the two annotated steps |

All three are extensions on `IWorkflowWorkerBuilder` in `WorkflowStepsServiceNowWorkerBuilderExtensions`.

**One worker, several ITSM instances.** Register the steps once per instance under its own key and name that key in the
input's `ServiceKey`. A keyed registration prefixes the runtime step names with the key
(`prod-snow/ITSM/Ticket/FindDuplicates`), and the workflow reaches it with
`context.CreateClient<ITicketDedupSteps>(input.ServiceKey)`. Each Table API client key needs a named `HttpClient` of the
same name (or pass `httpClientName`):

```csharp
worker.AddITSMServiceNowTicketDedupSteps(serviceKey: "prod-snow", tableApiClientServiceKey: "prod-snow");
worker.AddITSMServiceNowTicketDedupSteps(serviceKey: "test-snow", tableApiClientServiceKey: "test-snow");
// input: new TicketDedupInputV1(...) { ServiceKey = "prod-snow" }
```

`AddITSMServiceNowTicketDedupSteps` can be combined with `AddITSMServiceNowTableApiSteps` on the same client key: the
Table API client, its response handler and the HTTP pipeline (including the retry layer of
[12](09-resolving-servicenow-and-the-durable-task-adapter.md#12-servicenow-specifics)) are registered once (covered by a registration test in both orders).

Start a run like any workflow, by name and version, with a `TicketDedupInputV1` as the input:

```csharp
TicketDedupInputV1 input = new(
    TicketType: "incident",
    AssignmentGroups: ["Network Ops", "Service Desk"],
    ComparisonRule: TicketComparisonRules.Parse(
        """{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}"""))
{
    TicketFilter = "active=true^priority<=2",
    Fields = ["short_description", "opened_at"],
    Resolution = new TicketResolutionV1(new Dictionary<string, string>
    {
        ["state"] = "7",
        ["close_code"] = "Duplicate",
        ["close_notes"] = "Duplicate of {primary.id}",
    }),
};

IWorkflowClient client = provider.GetRequiredService<IWorkflowClient>();   // services.AddWorkflowClient()
IPayloadSerializer serializer = provider.GetRequiredService<IPayloadSerializer>();   // JsonPayloadSerializer unless replaced

WorkflowInstanceId instance = await client.StartWorkflowAsync(
    ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME,
    ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_VERSION,
    input,
    cancellationToken);

WorkflowSnapshot? snapshot = await client.WaitForCompletionAsync(
    instance.InstanceId, instance.ExecutionId, TimeSpan.FromMinutes(10), cancellationToken);

if (snapshot is { Status: WorkflowStatus.Completed, Output: { } output })
{
    TicketDedupResultV1 result =
        (TicketDedupResultV1)serializer.Deserialize(output, typeof(TicketDedupResultV1))!;
}
```

(The resolution values are typical incident values; they depend on the instance's configuration.) The client serializes
the input through the registered `IPayloadSerializer` and the output is read back through the same one. By default that
is `JsonPayloadSerializer`, the engine's System.Text.Json options (camelCase member names, enums as names, null members
left out); a replacement must keep the payload JSON
([`workflow/authoring-guide.md`](../workflow/authoring-guide-retries-entities-and-registration.md#custom-payload-serializer)). The rule travels as a
`System.Text.Json.Nodes.JsonObject`, built here with `TicketComparisonRules.Parse` ([6.1](06-comparison-rule-and-descriptions.md#61-building-the-rule)). A
remote caller can start the same run over the REST API (`POST /v1/api/{taskHub}/workflows`, see
[`workflow/rest-api-and-clients.md`](../workflow/rest-api-and-clients.md)) by posting the input as plain JSON, with the
rule as a nested object:

```json
{
  "name": "ITSM/Ticket/Dedup",
  "version": "V1",
  "input": {
    "ticketType": "incident",
    "assignmentGroups": ["Network Ops", "Service Desk"],
    "comparisonRule": { "==": [ { "var": "primary.short_description" }, { "var": "candidate.short_description" } ] },
    "ticketFilter": "active=true^priority<=2",
    "fields": ["short_description", "opened_at"],
    "resolution": { "fields": { "state": "7", "close_code": "Duplicate", "close_notes": "Duplicate of {primary.id}" } }
  }
}
```

## 4. Inputs and defaults

`TicketDedupInputV1(TicketType, AssignmentGroups, ComparisonRule)` derives `BaseInput`. The optional members are `init`
properties.

| Member | Type | Default | Meaning |
|---|---|---|---|
| `TicketType` | `string` | required | The product's ticket type: the table for ServiceNow (`incident`). At most 128 characters |
| `AssignmentGroups` | `IReadOnlyList<string>` | required | The groups **in priority order**: a lower index is more primary. 1 to 20 distinct (ignoring case), non-blank names, each at most 256 characters |
| `ComparisonRule` | `JsonObject` | required | The JsonLogic rule, as a JSON object ([6](06-comparison-rule-and-descriptions.md#6-the-comparison-rule)). Its compact JSON text is at most 16,384 characters |
| `TicketFilter` | `string?` | `null` | Product-native filter ANDed with each group (an encoded query for ServiceNow). **Trusted input**: it is written in the product's query language, so only the workflow author or an administrator may supply it, never an end user or ticket text. At most 4,096 characters, no control characters |
| `Fields` | `IReadOnlyList<string>` | `[]` | The ticket fields to return. Only these (plus the identifiers) come back. At most 64 |
| `ComparisonFields` | `IReadOnlyList<string>` | `[]` | Fields the rule reads that cannot be found from the rule text; required in the cases of [6](06-comparison-rule-and-descriptions.md#6-the-comparison-rule). At most 64 |
| `ExactMatchFields` | `IReadOnlyList<string>` | `[]` | Fields whose values must be exactly equal for two tickets to be compared at all ([5.3](#53-exact-match-buckets)). At most 64 |
| `DerivedFields` | `IReadOnlyList<TicketDerivedFieldV1>` | `[]` | Named values computed once per ticket by text steps ([7.4](06-comparison-rule-and-descriptions.md#74-derived-fields)). At most 8 |
| `Scope` | `TicketDedupScope?` | `null` | `WithinGroup`, `CrossGroup` or `All`. `null` means one group → `WithinGroup`, two or more → `CrossGroup` ([5.1](#51-scope)) |
| `OrderBy` | `string?` | the product's created field (`sys_created_on`) | The field that orders each group's tickets; the earliest is primary |
| `OrderDescending` | `bool` | `false` | Newest first instead |
| `MaxTicketsPerGroup` | `int` | `500` | Tickets read per group, 1 to 5,000. A group with more is truncated and the run is not resolved |
| `UseDisplayValues` | `bool` | `false` | Return display values (names) instead of raw values (sys_ids) for reference and choice fields |
| `DryRun` | `bool` | `false` | Find and report; resolve nothing |
| `Resolution` | `TicketResolutionV1?` | `null` | The fields to set on each duplicate. **Required unless `DryRun`** |
| `ResolveBatchSize` | `int` | `50` | Duplicates per resolve step call, 1 to 200 ([9](09-resolving-servicenow-and-the-durable-task-adapter.md#9-resolving-duplicates)) |
| `ServiceKey` | `string?` | `null` | Selects the ITSM instance whose steps are called ([3](#3-registration-and-starting-a-run)); at most 128 characters |
| `Retry` | `TicketRetryPolicyV1?` | 3 attempts, 5 s, ×2, 1 min | Retry of the **find** step only; `MaxAttempts` 1 disables it |

`Fields`, `ComparisonFields`, `ExactMatchFields`, `OrderBy` and the derived `Source` are field names: letters, digits and
underscores, with dots only between the parts of a dot-walked name (`cmdb_ci.name`). The first part must not be
`derived`, which is reserved. A name may not be used both as a value and as the start of a dotted name.

**Validation reports every problem.** `TicketDedupValidation.ValidateInputAll` (and `ValidateFindRequestAll` and
`ValidateResolveRequestAll` for the two step requests) return an `IReadOnlyList<string>` with every problem found, at
most 20 (`MAX_VALIDATION_MESSAGES`), in the order the checks run; an empty list means the value is valid. The earlier
`ValidateInput`, `ValidateFindRequest` and `ValidateResolveRequest` remain and return the first entry, or `null`.

- A check that depends on an earlier one is **skipped when that one failed**, so a broken input is never judged by a check
  that cannot make sense of it: the comparison budget needs usable groups, valid limits and a rule that parsed; the
  analysis of what the rule reads needs a rule that parsed; the conflict check between field names needs every name to be
  valid.
- The workflow faults with an `ArgumentException` whose parameter name is `input`, and a step throws one whose parameter
  name is `request`. The message is the problems joined with `"; "` by `TicketDedupValidation.Join`, cut to 512
  characters (`MAX_ERROR_LENGTH`) and ending in `...` when cut, for example
  `Assignment group #1 is blank.; ResolveBatchSize must be between 1 and 200.` A message names a field, an index or a
  limit and never echoes the rule, a filter, a pattern or a resolution value.
- The resolution is checked separately ([9](09-resolving-servicenow-and-the-durable-task-adapter.md#9-resolving-duplicates)), because a dry run needs none. The workflow
  calls its virtual `ValidateResolution` hook only for a run that is not a dry run **and** whose input is otherwise valid,
  so an override never sees input it cannot make sense of. Its error is reported on its own, not joined with the others.

## 5. Matching

### 5.1 Scope

| Scope | A ticket is compared with the primaries of | Typical use |
|---|---|---|
| `WithinGroup` | its **own group** only. With several groups, each group is deduplicated on its own | Clean up each team's queue |
| `CrossGroup` | **lower-order groups** only. Two tickets in the same group are never compared | Find tickets raised in a higher-order group that a lower-order group already holds |
| `All` | lower-order groups first, then its own group | Both of the above |

The default follows the number of groups: **one group → `WithinGroup`, two or more → `CrossGroup`** (`TicketDedupScopes.Resolve`).
Consequence: with several groups and the default, two duplicates that sit in the **same** group are not reported; set
`Scope = All` (or `WithinGroup`) to find them. An explicit `CrossGroup` with one group is rejected, because there is
nothing to compare.

### 5.2 Order, claim-once and no chains

- Groups are walked in input order. Inside a group the tickets are in the order the product returns them for `OrderBy`
  (ascending unless `OrderDescending`, with the record id as tie-break), so by default **the oldest ticket is the
  primary**.
- A ticket is compared with the primaries allowed by the scope, lower-order groups first. The **first** truthy match
  claims it as that primary's duplicate. A claimed ticket never becomes a primary, so there are no chains
  (A duplicates B, B duplicates C), and it is claimed once.
- An unclaimed ticket becomes a primary and is compared with the tickets after it.
- A ticket is never compared with itself. A ticket returned for two groups (it moved while the run was reading) is kept in
  the first group only.
- Which primaries the result lists (`Primaries`, and the count in each group summary) depends on the scope.
  `WithinGroup`: only primaries that have at least one duplicate. `CrossGroup` and `All`: every primary of every group,
  with or without duplicates. `Duplicates` lists only primaries that have duplicates, in every scope.

### 5.3 Exact-match buckets

`ExactMatchFields` splits each group's tickets into buckets by the exact values of those fields (a missing value is its own
value). Only tickets in the **same bucket** are compared, so the work falls from n² to roughly the sum of the squares of
the bucket sizes. Name them for any field the rule requires to be equal anyway (for example `cmdb_ci` when the rule
already says the configuration items must match).

### 5.4 The comparison budget

The work of one find is bounded up front and again while it runs, so a large or expensive input cannot occupy a worker
without limit.

| Limit | Value | Behaviour |
|---|---|---|
| `MAX_TOTAL_TICKETS` | 10,000 | `groups × MaxTicketsPerGroup` above it is rejected |
| `MAX_COMPARISONS` | 2,000,000 | Rule evaluations per run |
| `MAX_COMPARISONS_TEXT_RULES` | 200,000 | The same, **when the rule tree contains `~=`, `regex`, `excludeLines`, `includeLines`, `extract`, `extractAll`, `replace` or a custom operator** (the text operators scan whole descriptions on every pair, and the cost of a custom operator is unknown) |

- **At validation**, the worst case is estimated from the scope: `WithinGroup` `groups × n(n−1)/2`, `CrossGroup`
  `n² × groups(groups−1)/2`, `All` `(groups·n)(groups·n−1)/2`, with `n = MaxTicketsPerGroup`. An estimate above the
  ceiling is rejected **unless `ExactMatchFields` is set** (then the estimate is not made, because buckets make it
  data-dependent).
- **While running**, every evaluation is counted against the ceiling regardless. When it is reached the matcher stops,
  `ComparisonsTruncated` is set, and the run ends with `FindTruncated` and no resolution.
- **Cancellation.** The find step receives the engine's `CancellationToken` and checks it before each group is read and
  before every rule evaluation, so a cancelled find stops within one evaluation instead of running to the end. The engine
  cancels the token when the worker loses the step's lease, when the worker is stopped forcibly or a graceful stop
  outruns its `GracefulStopTimeout`, and when the step was scheduled with an attempt timeout
  (`StepCallOptions.AttemptTimeout`; the workflow sets none of its own, see
  [14](09-resolving-servicenow-and-the-durable-task-adapter.md#14-known-limitations-and-what-is-unverified)). Cancellation is cooperative, and the budgets stay necessary: they
  bound a find that nothing cancels. "Cancelled" means the step's **own** token: an `OperationCanceledException` raised
  while that token is live, which is what an `HttpClient` timeout produces, is a failure and is handled as one
  ([9](09-resolving-servicenow-and-the-durable-task-adapter.md#9-resolving-duplicates), [12](09-resolving-servicenow-and-the-durable-task-adapter.md#12-servicenow-specifics)).
- A rule that only compares `derived.*` values pays the text cost once per ticket, so it keeps the **normal** ceiling.
  That is the recommended style for large groups ([7.5](06-comparison-rule-and-descriptions.md#75-choosing-between-operators-and-derived-fields)).
- Measured in a unit-test probe on a development machine (matcher only, no product I/O): 1,999,000 plain equality
  evaluations took about 4.2 s, and 199,396 regex evaluations about 0.28 s.

## 6. The comparison rule

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#6-the-comparison-rule).

### 6.1 Building the rule

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#61-building-the-rule).

### 6.2 Custom operators

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#62-custom-operators).

## 7. Comparing descriptions

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#7-comparing-descriptions).

### 7.1 Three recipes

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#71-three-recipes).

### 7.2 Line match modes

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#72-line-match-modes).

### 7.3 Operator reference

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#73-operator-reference).

### 7.4 Derived fields

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#74-derived-fields).

### 7.5 Choosing between operators and derived fields

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#75-choosing-between-operators-and-derived-fields).

### 7.6 Regular-expression limits

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#76-regular-expression-limits).

## 8. The result

Moved to [ITSM Ticket Dedup: the comparison rule, descriptions and the result](06-comparison-rule-and-descriptions.md#8-the-result).


## 9. Resolving duplicates

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#9-resolving-duplicates).

## 10. Overriding resolution

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#10-overriding-resolution).

## 11. Adding another ITSM product

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#11-adding-another-itsm-product).

## 12. ServiceNow specifics

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#12-servicenow-specifics).

## 13. Limits

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#13-limits).

## 14. Known limitations and what is unverified

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#14-known-limitations-and-what-is-unverified).

## 15. Testing

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#15-testing).

## 16. The Durable Task adapter

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#16-the-durable-task-adapter).

### 16.1 Projects and layering

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#161-projects-and-layering).

### 16.2 Registration and starting a run

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#162-registration-and-starting-a-run).

### 16.3 Differences from the workflow adapter

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#163-differences-from-the-workflow-adapter).

### 16.4 Wire format

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#164-wire-format).

### 16.5 Retry, timeouts and idempotency

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#165-retry-timeouts-and-idempotency).

### 16.6 The ServiceNow REST client

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#166-the-servicenow-rest-client).

### 16.7 Adding another ITSM product

Moved to [ITSM Ticket Dedup: resolving duplicates, ServiceNow, limits and the Durable Task adapter](09-resolving-servicenow-and-the-durable-task-adapter.md#167-adding-another-itsm-product).
