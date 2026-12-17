# ITSM Ticket Dedup: Finding and Closing Duplicate Tickets

> **Scope**: This guide documents the ticket-dedup feature: a Workflow engine workflow that finds duplicate ITSM tickets
> inside one assignment group or across an ordered list of groups, decides "duplicate" with a caller-supplied
> [JsonLogic](https://jsonlogic.com/) rule, and (by default) resolves the duplicates. It also covers the text operators
> of the JSON Logic engine in `GoldBull.Json` and the `DerivedFields` input that make description comparisons possible. Coding standards are
> not restated here; see [`code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md) and the `dotnet:csharp` skill's XML documentation
> profile.
> Layering rules are in [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md). The engine itself is described in
> [`workflow/`](../workflow/index.md). Sections 1 to 15 describe the feature on the Workflow engine;
> [16](#16-the-durable-task-adapter) covers the Durable Task Framework adapter.

A run reads the tickets of each assignment group from the ITSM product, compares them pair by pair with the rule, and
reports, for every ticket that has duplicates, which tickets duplicate it. Unless `DryRun` is set, it then closes the
duplicates with a field update. The workflow and the step contract are product-agnostic in design; ServiceNow is the
first product with an implementation, and they live in the `servicenow` product ([2](#2-projects-packages-and-layering),
[11](#11-adding-another-itsm-product)).

The feature has two adapters over the same design: one on the Workflow engine (sections 1 to 15) and one on the Durable Task
Framework ([16](#16-the-durable-task-adapter)). Sections 4 to 9, 12 and 13 apply to both; [16.3](#163-differences-from-the-workflow-adapter)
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
- [6. The comparison rule](#6-the-comparison-rule)
  - [6.1 Building the rule](#61-building-the-rule)
  - [6.2 Custom operators](#62-custom-operators)
- [7. Comparing descriptions](#7-comparing-descriptions)
  - [7.1 Three recipes](#71-three-recipes)
  - [7.2 Line match modes](#72-line-match-modes)
  - [7.3 Operator reference](#73-operator-reference)
  - [7.4 Derived fields](#74-derived-fields)
  - [7.5 Choosing between operators and derived fields](#75-choosing-between-operators-and-derived-fields)
  - [7.6 Regular-expression limits](#76-regular-expression-limits)
- [8. The result](#8-the-result)
- [9. Resolving duplicates](#9-resolving-duplicates)
- [10. Overriding resolution](#10-overriding-resolution)
- [11. Adding another ITSM product](#11-adding-another-itsm-product)
- [12. ServiceNow specifics](#12-servicenow-specifics)
- [13. Limits](#13-limits)
- [14. Known limitations and what is unverified](#14-known-limitations-and-what-is-unverified)
- [15. Testing](#15-testing)
- [16. The Durable Task adapter](#16-the-durable-task-adapter)
  - [16.1 Projects and layering](#161-projects-and-layering)
  - [16.2 Registration and starting a run](#162-registration-and-starting-a-run)
  - [16.3 Differences from the workflow adapter](#163-differences-from-the-workflow-adapter)
  - [16.4 Wire format](#164-wire-format)
  - [16.5 Retry, timeouts and idempotency](#165-retry-timeouts-and-idempotency)
  - [16.6 The ServiceNow REST client](#166-the-servicenow-rest-client)
  - [16.7 Adding another ITSM product](#167-adding-another-itsm-product)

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
   resolution faults too (see [9](#9-resolving-duplicates)). Every failure after this point is reported in the result,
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
6. **Resolve.** The virtual `ResolveDuplicatesAsync` closes the duplicates ([9](#9-resolving-duplicates),
   [10](#10-overriding-resolution)). The workflow never retries it.
7. **Report.** Any `Failed` outcome makes the run `Succeeded = false` with `ErrorCode = ResolveFailed`; every outcome
   stays in `Resolutions`.

## 2. Projects, packages and layering

| Project | Path | Package ID / namespace | Tier | Holds |
|---|---|---|---|---|
| `Json` | `src/foundation/Json` | `GoldBull.Json`, namespace `GoldBull.Json.Logic` for the rule engine | Foundation | The JSON Logic engine the comparison rule runs on ([JSON](../json/index.md#2-json-logic)), with the text operators (`excludeLines`, `includeLines`, `extract`, `extractAll`, `replace`) and `JsonLogicTextTransforms` |
| `ServiceNow.Workflow.Abstractions` | `src/servicenow/Workflow/Abstractions` | `GoldBull.ServiceNow.Workflow.Abstractions`, namespace `GoldBull.ServiceNow.Workflow` | Contract | The step contract `ITicketDedupSteps`, `ServiceNowWorkflowConstants`, all DTOs, `TicketDedupValidation`, `TicketDedupScopes`, `TicketResolutionTemplate`, `TicketComparisonRules`, the abstract `TicketDedupStepsBase`, and (internal, in `Planning/`) the matcher, rule analysis and derived-field engine |
| `ServiceNow.Workflow` | `src/servicenow/Workflow` | `GoldBull.ServiceNow.Workflow` (+ `.Workflows`, `.Internal`) | Library | `TicketDedupWorkflowBase<TInput>` and `TicketDedupWorkflowBase` (in `Workflows/`), the default `TicketDedupWorkflow` (internal), `TicketDedupWorkflowSupport` (internal), `ServiceNowTicketDedupSteps` (internal), `ServiceNowTicketQueryBuilder` (internal), `AddITSMTicketDedupWorkflow` and `AddITSMServiceNowTicketDedupSteps` |
| `ServiceNow.DTFx.Abstractions` | `src/servicenow/DTFx/Abstractions` | `GoldBull.ServiceNow.DTFx.Abstractions`, namespace `GoldBull.ServiceNow.DTFx` | Contract | The Durable Task copy of the contract ([16](#16-the-durable-task-adapter)): `ITicketDedupActivities`, `ServiceNowDTFxConstants`, all DTOs, `TicketDedupValidation`, `TicketDedupScopes`, `TicketResolutionTemplate`, `TicketComparisonRules`, the abstract `TicketDedupActivitiesBase`, the contracts of the Table and Import API activities, and (internal, in `Planning/`) the matcher, rule analysis and derived-field engine |
| `ServiceNow.DTFx` | `src/servicenow/DTFx` | `GoldBull.ServiceNow.DTFx` (+ `.Orchestrations`, `.Internal`) | Library | `TicketDedupOrchestrationBase<TInput>` and `TicketDedupOrchestrationBase` (in `Orchestrations/`), the default `TicketDedupOrchestration` (internal), `ServiceNowTicketDedupActivities` and the Table and Import API activities (internal), `ServiceNowTicketQueryBuilder` (internal), and the `AddITSM...` worker-builder extensions |
| `DTFx.Core` | `src/dtfx/Core` | `GoldBull.DTFx.Core` | Library | The Durable Task base library the two `ServiceNow.DTFx` projects build on: `OrchestrationBase<TInput, TResult>`, `BaseInput`, `BaseResult`, `ActivityResponse<T>`, `AddAnnotatedActivitiesFromInterface` |
| `ServiceNow.Api.Client` | `src/servicenow/Api/Client` | `GoldBull.ServiceNow.Api.Client` | Library | The Table API client the steps and activities call, and its HTTP retry layer ([12](#12-servicenow-specifics)) |

Both `ServiceNow.Workflow` projects share the namespace `GoldBull.ServiceNow.Workflow`: `.Abstractions` is trimmed from
the contract project's namespace, and `src/servicenow/Workflow/Directory.Build.props` pins the name both derive it from
(see [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#namespace-conventions)). The workflows are in the sub-namespace `.Workflows`
and the ServiceNow-specific step classes in `.Internal`. The two `ServiceNow.DTFx` projects share `GoldBull.ServiceNow.DTFx` the
same way, with no `Directory.Build.props` override: the `.Abstractions` trim alone produces it. Their orchestrations are in
`.Orchestrations` and the ServiceNow-specific activity classes in `.Internal`.

**Layering.** On the Workflow engine, ticket dedup adds no project and no cross-product edge (the Durable Task adapter's
projects and their edge to `DTFx.Core` are in [16.1](#161-projects-and-layering)). `ServiceNow.Workflow.Abstractions` and
`ServiceNow.Workflow` already hold the sanctioned edge to `Workflow` that the step contracts need
([`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#the-sanctioned-cross-product-exceptions)), and `Json` is foundation, which any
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
[`workflow/authoring-guide.md` section 6](../workflow/authoring-guide.md#6-registration).

| Method | Parameters | Effect |
|---|---|---|
| `AddITSMTicketDedupWorkflow()` | none | Registers the default workflow `ITSM/Ticket/Dedup` `V1` |
| `AddITSMTicketDedupWorkflow<TWorkflow>()` | `TWorkflow : WorkflowDefinition` | Registers a subclass of the base (see [10](#10-overriding-resolution)) under its own name and version, instead of or next to the default. Throws `InvalidOperationException` if the type is abstract or lacks its **own** `[Workflow]` attribute: the base classes carry none, and an attribute inherited from a base class is not accepted, so a subclass that forgets its own cannot register under its base's name and version |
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
[12](#12-servicenow-specifics)) are registered once (covered by a registration test in both orders).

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
([`workflow/authoring-guide.md`](../workflow/authoring-guide.md#custom-payload-serializer)). The rule travels as a
`System.Text.Json.Nodes.JsonObject`, built here with `TicketComparisonRules.Parse` ([6.1](#61-building-the-rule)). A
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
| `ComparisonRule` | `JsonObject` | required | The JsonLogic rule, as a JSON object ([6](#6-the-comparison-rule)). Its compact JSON text is at most 16,384 characters |
| `TicketFilter` | `string?` | `null` | Product-native filter ANDed with each group (an encoded query for ServiceNow). **Trusted input**: it is written in the product's query language, so only the workflow author or an administrator may supply it, never an end user or ticket text. At most 4,096 characters, no control characters |
| `Fields` | `IReadOnlyList<string>` | `[]` | The ticket fields to return. Only these (plus the identifiers) come back. At most 64 |
| `ComparisonFields` | `IReadOnlyList<string>` | `[]` | Fields the rule reads that cannot be found from the rule text; required in the cases of [6](#6-the-comparison-rule). At most 64 |
| `ExactMatchFields` | `IReadOnlyList<string>` | `[]` | Fields whose values must be exactly equal for two tickets to be compared at all ([5.3](#53-exact-match-buckets)). At most 64 |
| `DerivedFields` | `IReadOnlyList<TicketDerivedFieldV1>` | `[]` | Named values computed once per ticket by text steps ([7.4](#74-derived-fields)). At most 8 |
| `Scope` | `TicketDedupScope?` | `null` | `WithinGroup`, `CrossGroup` or `All`. `null` means one group → `WithinGroup`, two or more → `CrossGroup` ([5.1](#51-scope)) |
| `OrderBy` | `string?` | the product's created field (`sys_created_on`) | The field that orders each group's tickets; the earliest is primary |
| `OrderDescending` | `bool` | `false` | Newest first instead |
| `MaxTicketsPerGroup` | `int` | `500` | Tickets read per group, 1 to 5,000. A group with more is truncated and the run is not resolved |
| `UseDisplayValues` | `bool` | `false` | Return display values (names) instead of raw values (sys_ids) for reference and choice fields |
| `DryRun` | `bool` | `false` | Find and report; resolve nothing |
| `Resolution` | `TicketResolutionV1?` | `null` | The fields to set on each duplicate. **Required unless `DryRun`** |
| `ResolveBatchSize` | `int` | `50` | Duplicates per resolve step call, 1 to 200 ([9](#9-resolving-duplicates)) |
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
- The resolution is checked separately ([9](#9-resolving-duplicates)), because a dry run needs none. The workflow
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
  [14](#14-known-limitations-and-what-is-unverified)). Cancellation is cooperative, and the budgets stay necessary: they
  bound a find that nothing cancels. "Cancelled" means the step's **own** token: an `OperationCanceledException` raised
  while that token is live, which is what an `HttpClient` timeout produces, is a failure and is handled as one
  ([9](#9-resolving-duplicates), [12](#12-servicenow-specifics)).
- A rule that only compares `derived.*` values pays the text cost once per ticket, so it keeps the **normal** ceiling.
  That is the recommended style for large groups ([7.5](#75-choosing-between-operators-and-derived-fields)).
- Measured in a unit-test probe on a development machine (matcher only, no product I/O): 1,999,000 plain equality
  evaluations took about 4.2 s, and 199,396 regex evaluations about 0.28 s.

## 6. The comparison rule

`ComparisonRule` is a JSON object (a `System.Text.Json.Nodes.JsonObject`, [6.1](#61-building-the-rule)) holding a
JsonLogic rule: **one operator at the top**, and exactly one operator in every nested object. It is evaluated once per
pair, and a truthy result means "duplicate".

**The data a rule sees:**

| Path | Value |
|---|---|
| `primary.<field>` | A field of the primary ticket (a string, or null) |
| `candidate.<field>` | A field of the ticket being tested |
| `primary.<a>.<b>` | A dot-walked field: the product's `cmdb_ci.name` is read as `primary.cmdb_ci.name` |
| `primaryGroup`, `candidateGroup` | The group names (text, no members) |
| `primary.derived.<name>`, `candidate.derived.<name>` | A derived field ([7.4](#74-derived-fields)) |

Any other root (`foo`, `primaryGroup.x`) is rejected. All values are strings or null, as the product returns them.

```json
{"and": [
  {"==": [{"var": "primary.short_description"}, {"var": "candidate.short_description"}]},
  {"==": [{"var": "primary.cmdb_ci"},           {"var": "candidate.cmdb_ci"}]}
]}
```

**Fields are fetched for you.** The step reads the union of `Fields`, the field paths found in the rule,
`ComparisonFields`, `ExactMatchFields`, each derived field's `Source`, the identifier, record-id and order fields. A field
the rule reads but you did not request is fetched and **not returned**; this is deliberate, because a field that was not
fetched would read as null on both sides and match everything.

**The analysis fails closed.** The rule text is walked. The fields cannot be told from it, and `ComparisonFields` must then
list every field the rule reads, when the rule uses:

- a `var` whose path is not a literal, an empty path, or the whole record (`{"var": "primary"}`);
- `missing` or `missing_some`;
- a `var` inside the element context of `all`, `some`, `none`, `map`, `filter` or `reduce` (the first argument of those, and
  the initial value of `reduce`, are still read in the outer context);
- a custom operator that reads the current data ([6.2](#62-custom-operators)).

An unknown operator, a malformed rule, an undefined `derived.<name>` and invalid JsonLogic are all rejected at validation.

**Empty values match each other.** In JsonLogic `"" == ""` and `null == null` are both true, so a rule on a field that
can be empty reports every ticket with an empty value as a duplicate of the first. Guard the rule:

```json
{"and": [
  {"!!": [{"var": "primary.short_description"}]},
  {"==": [{"var": "primary.short_description"}, {"var": "candidate.short_description"}]}
]}
```

A derived field with `SkipIfEmpty` (the default) does this for you ([7.4](#74-derived-fields)).

**A rule that throws fails the run.** If the rule cannot be evaluated for a pair (for example `~=` given a null input,
which it rejects), the find step throws an `InvalidOperationException` that names both ticket numbers, and the run ends
with `FindFailed`. It is not retried (an `InvalidOperationException` is a caller-or-configuration failure, see
[1](#1-how-a-run-works)), and nothing is resolved.

The operators are those of JsonLogic as [jsonlogic.com](https://jsonlogic.com/) defines them, with its JavaScript rules
for comparing and converting values (so `"1" == 1`, and `{"in": ["", "abc"]}` is true), plus `~=` (alias `regex`; a
boolean regex test), `toUpperCase` and the text operators of [7](#7-comparing-descriptions), and the aliases `eq`, `ne`,
`gt`, `ge`, `lt`, `le`, `not`, `&&`, `||`, `add` and so on. Where the engine differs from jsonlogic.com (decimal arithmetic,
content equality of arrays and objects, limits) is in [JSON](../json/index.md#25-where-it-differs-from-jsonlogiccom).

**`in` with an empty needle.** `in` is as jsonlogic.com defines it, so an empty text is found in any text:
`{"in": ["", "abc"]}` is true. A rule that uses `in` on fields that can be empty (`{"in": [{"var": "primary.short_description"},
{"var": "candidate.short_description"}]}`) therefore reports every ticket with a non-blank candidate as a duplicate of a
ticket whose field is empty. Test that the field is non-empty first, with `!!` (or `!` for the opposite):

```json
{"and": [
  {"!!": [{"var": "primary.short_description"}]},
  {"in": [{"var": "primary.short_description"}, {"var": "candidate.short_description"}]}
]}
```

Review the same way any rule whose ordering (`<`, `>`), `max`, `min`, `+` or `*` reads a field that can be empty, blank or
non-numeric: such a value is converted as in JavaScript. For ordering, `max` and `min` a blank text is 0, `"0x10"` is 16 and
`"1,000"` is not a number. `+` and `*` read only the leading decimal number of a text instead: a blank text gives no number (the
result is `null`), `"0x10"` is 0 and `"1,000"` is 1.

**When the rules or the operators change.** The verdict of a pair depends on the rule, on the rules of the engine and on
the operators the host registered, so all of them are part of the deployment. Before a deployment that changes any of them,
let the in-flight dedup runs finish (a run that is still finding can close tickets under the new verdicts, because
`DryRun` is off by default and resolution follows the find), or run the new rule once with `DryRun` set and compare its
report with the last real run.

### 6.1 Building the rule

The input carries the rule as a `JsonObject` (`System.Text.Json.Nodes`), because the Workflow engine serializes its inputs
as JSON (with System.Text.Json by default) and a rule is JSON. Two helpers in `ServiceNow.Workflow.Abstractions` build one:

| Helper | Use |
|---|---|
| `TicketComparisonRules.Parse(string json)` | The rule as JSON text; comments are skipped. Throws `ArgumentException` for null, empty or white-space text and `JsonException` when the text is not one JSON object |
| `TicketComparisonRules.From(JsonNode rule)` | A rule built with System.Text.Json nodes (the type the rest of the repository, and JsonLogic itself, uses). Returns a deep copy with no parent, so the input does not share a tree with the caller. Throws `ArgumentNullException` for null and `JsonException` when the node is not an object |

```csharp
JsonObject rule = TicketComparisonRules.Parse("""{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""");
```

- The helpers only check that the text is one JSON object. Whether it is a valid JsonLogic rule is checked by
  `TicketDedupValidation` ([4](#4-inputs-and-defaults)).
- **Literals are kept as written.** System.Text.Json does not read dates or numbers into .NET values when it builds a
  `JsonObject`, so a string literal that looks like a date (`"2026-01-01T10:00:00+05:30"`) and a number such as `1.10`
  reach the step exactly as the caller wrote them, through the workflow history and back.
- A `JsonObject` compares by reference, so two inputs with equal rules are not equal as records; compare rules with
  `JsonNode.DeepEquals`.
- The 16,384-character limit applies to the compact JSON text (`rule.ToJsonString()` with relaxed escaping, so `+`, `<`,
  `>`, `&`, `'` and non-ASCII characters count as written). Nesting deeper than 32 levels is rejected by validation,
  although System.Text.Json itself allows 64 by default.

### 6.2 Custom operators

A rule may use operators of your own. Implement `IJsonLogicOperator` and register it; the registration also registers the
JsonLogic engine, which every ticket-dedup registration (`AddITSMTicketDedupWorkflow`, `AddITSMTicketDedupOrchestration`,
`AddITSMServiceNowTicketDedupSteps`, `AddITSMServiceNowTicketDedupActivities`) uses:

```csharp
services.AddJsonLogicOperator<SameTicketFamilyOperator>();   // constructed by the container
services.AddJsonLogicOperator(new DaysBetweenOperator());    // or an instance
```

The engine is one per container, so every ITSM instance (service key) sees the same operators. A class derived from
`TicketDedupWorkflowBase<TInput>` or `TicketDedupOrchestrationBase<TInput>`, or from `TicketDedupStepsBase` or
`TicketDedupActivitiesBase`, takes the engine in its constructor and forwards it:

```csharp
internal sealed class ImportDedupWorkflow(IJsonLogicEngine ruleEngine) : TicketDedupWorkflowBase<ImportDedupInputV1>(ruleEngine)
```

An operator is a singleton: it must be thread-safe, synchronous, free of scoped dependencies and free of I/O. Anything it
throws (other than a cancellation) fails the find like any other rule that cannot be evaluated, with the tickets named, and
is not retried. Its cost is unknown, so a rule that uses one has the lower comparison ceiling of the text rules
([5.4](#54-the-comparison-budget)). An operator that sets `ReadsData` and reads the current data makes the fields the rule
reads unknowable, so `ComparisonFields` must name them.

**Deployment rule.** The workflow or orchestration body validates the rule with the same engine on every turn, replays
included, and the verdict depends on which operators the host registered. Treat the set of operators as part of the code of
the workflow: give every worker the same set, including workers that run only the steps or activities; add operators at any
time; remove or rename one only when no run is in flight, or under a new workflow version. A run that replays on a host
that lacks an operator its rule uses faults, even after tickets were closed, and then reports no resolutions.

## 7. Comparing descriptions

JsonLogic as jsonlogic.com defines it has no split, replace or capture operator, and `~=` only returns true or false, so "compare descriptions
but ignore some lines", "compare only some lines" and "compare a value pulled out of the description" were not
expressible. Two mechanisms close the gap. They call **one implementation**, `JsonLogicTextTransforms`, so they behave
identically, and a consumer may use either, both, or neither.

- **Operators** in the rule: `excludeLines`, `includeLines`, `extract`, `extractAll`, `replace`.
- **`DerivedFields`** in the input: named values computed once per ticket by ordered steps.

### 7.1 Three recipes

Each is shown with the operators and with `DerivedFields`. The text is split into lines on `\r\n`, `\n` or `\r`, and
rejoined with `\n`.

**1. Ignore specific lines** (a mail signature and an unsubscribe footer).

Operators:

```json
{"==": [
  {"excludeLines": [{"excludeLines": [{"var": "primary.description"},   "startsWith", "Sent from"]}, "contains", "unsubscribe"]},
  {"excludeLines": [{"excludeLines": [{"var": "candidate.description"}, "startsWith", "Sent from"]}, "contains", "unsubscribe"]}
]}
```

Derived fields:

```csharp
DerivedFields =
[
    new TicketDerivedFieldV1("body", "description",
    [
        new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Sent from" },
        new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.Contains, Pattern = "unsubscribe" },
        new TicketTextStepV1(TicketTextOp.Normalize),
    ]),
],
ComparisonRule = TicketComparisonRules.Parse("""{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}"""),
```

**2. Compare only specific lines** (the lines that mention an error).

Operators: replace `excludeLines` by `includeLines` and the arguments by `"contains", "error code"`.

Derived fields: one step, `new TicketTextStepV1(TicketTextOp.IncludeLines) { Mode = TicketLineMatchMode.Contains, Pattern = "error code" }`,
then `Normalize` if the case and spacing should not matter.

**3. Compare a value extracted from the description** (the error code).

Operators (guarded, because `extract` returns null when there is no match):

```json
{"and": [
  {"!!": [{"extract": [{"var": "primary.description"}, "Error code:\\s*(\\w+)"]}]},
  {"==": [
    {"extract": [{"var": "primary.description"},   "Error code:\\s*(\\w+)"]},
    {"extract": [{"var": "candidate.description"}, "Error code:\\s*(\\w+)"]}
  ]}
]}
```

Derived fields (`Extract` yields an empty value when nothing matches, and `SkipIfEmpty` drops such a ticket from the
matching, so no guard is needed):

```csharp
DerivedFields = [new TicketDerivedFieldV1("errorCode", "description",
    [new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)" }])],
ComparisonRule = TicketComparisonRules.Parse("""{"==":[{"var":"primary.derived.errorCode"},{"var":"candidate.derived.errorCode"}]}"""),
```

### 7.2 Line match modes

`excludeLines` and `includeLines` (and the `ExcludeLines` and `IncludeLines` steps) take an explicit **mode**. There is no
default mode: someone who types `Sent from (iPhone)` would otherwise silently get a regular-expression group.

| Mode | A line matches when | Operator example | Step example |
|---|---|---|---|
| `startsWith` | it starts with the value | `[text, "startsWith", "Sent from"]` | `Mode = StartsWith, Pattern = "Sent from"` |
| `endsWith` | it ends with the value | `[text, "endsWith", "failed"]` | `Mode = EndsWith, Pattern = "failed"` |
| `contains` | it contains the value | `[text, "contains", "unsubscribe"]` | `Mode = Contains, Pattern = "unsubscribe"` |
| `equals` | the whole line equals the value | `[text, "equals", "--"]` | `Mode = Equals, Pattern = "--"` |
| `regex` | the regular expression matches **anywhere** in the line | `[text, "regex", "^\\s*(--\|Regards)\\b"]` | `Mode = Regex, Pattern = @"^\s*(--\|Regards)\b"` |

- **The four literal modes** use ordinal string comparison; no regular expression is involved. They compare the line with
  its leading and trailing whitespace **trimmed**, so an indented line still "starts with" its text. They are
  **case-insensitive by default** (`OrdinalIgnoreCase`); `options = "Ordinal"` makes them case-sensitive. An empty value is
  rejected, because it would match every line.
- **`regex` mode** sees the raw line, so `^` and `$` anchor the line and you control the whitespace. `options` are
  `RegexOptions` names, comma separated; **without options the default is `IgnoreCase`, and giving options replaces it**.
- The mode name in an operator is case-insensitive; anything else throws.
- For several values, chain the steps (derived fields) or nest the operator (rules); in `regex` mode use `|`.

### 7.3 Operator reference

| Operator | Arguments | Returns | Notes |
|---|---|---|---|
| `excludeLines` | `[text, mode, value, options?]` | the text without the matching lines | null or empty text gives `""` |
| `includeLines` | `[text, mode, value, options?]` | only the matching lines | null or empty text gives `""` |
| `extract` | `[text, pattern, group?, options?]` | the first match's group, or `null` if none | `group` defaults to 1 when the pattern has capture groups, else 0; a group the pattern lacks throws |
| `extractAll` | `[text, pattern, group?, options?]` | an array of every match's group (empty if none) | same `group` default |
| `replace` | `[text, pattern, replacement, options?]` | the text with every match replaced | `$1` style references work in the replacement |
| `~=`, `regex` | `[input, pattern, options?]` or `{input, pattern, options}` | `true` or `false` | Backtracking engine with a 1 s match timeout; **throws on a null input** |
| `toUpperCase` | `[text]` | the upper-cased text | Throws on null |

All five new operators take an **array** of arguments and evaluate each argument as a rule, so a `var` or a nested operator
works anywhere. Errors (wrong argument count, unknown mode, bad pattern, a text longer than 1,000,000 characters) throw
`JsonLogicException`, which fails the pair as described in [6](#6-the-comparison-rule).

### 7.4 Derived fields

```csharp
public record TicketDerivedFieldV1(string Name, string Source, IReadOnlyList<TicketTextStepV1> Steps)
{
    public bool SkipIfEmpty { get; init; } = true;
}

public record TicketTextStepV1(TicketTextOp Op)
{
    public TicketLineMatchMode? Mode { get; init; }
    public string? Pattern { get; init; }
    public string? Replacement { get; init; }
    public int? Group { get; init; }
    public string? Options { get; init; }
    public string Separator { get; init; } = "\n";
}
```

- `Name` is the key under `derived` (`primary.derived.<name>`); letters, digits and underscores, starting with a letter or
  underscore, at most 64 characters, unique. `Source` is the ticket field the first step reads (a dotted name is allowed
  and is fetched for you).
- The steps run in order, each on the result of the previous one. At most 8 fields and 8 steps per field.
- Derived values are computed **once per ticket** before matching and are **never returned** in the result.
- **`SkipIfEmpty`** (default `true`): a ticket whose derived value is empty is left out of the matching entirely: never
  compared, never a primary, never a duplicate. It is counted in the group summary's `Skipped`. Set it to `false` to let
  empty equal empty on purpose.

| `Op` | Required | Optional | Result |
|---|---|---|---|
| `ExcludeLines`, `IncludeLines` | `Mode`, `Pattern` | `Options` | the filtered text |
| `Extract` | `Pattern` | `Group`, `Options` | the first match's group, or `""` when nothing matches |
| `ExtractAll` | `Pattern` | `Group`, `Options`, `Separator` | every match's group joined with `Separator` (default `"\n"`) |
| `Replace` | `Pattern`, `Replacement` (may be empty) | `Options` | the text with every match replaced |
| `Normalize` | none (a `Pattern` is rejected) | `Options` | see below |

`Mode` is **required for `ExcludeLines` and `IncludeLines` and rejected for every other `Op`**. `Options` means regex options
in `Regex` mode (and for `Extract`, `ExtractAll`, `Replace`), `Ordinal` or `OrdinalIgnoreCase` in a literal mode.

`Normalize` takes `Options` as a comma-separated subset of `Trim`, `CollapseWhitespace` and `IgnoreCase`; `null` means all
three, `None` means no normalization (and cannot be combined). It collapses runs of whitespace to one space, trims, and
lower-cases with the invariant culture, so texts that differ only in spacing or case compare equal.

Every pattern and option set is compiled during validation, so a bad one is reported before any ticket is read.

### 7.5 Choosing between operators and derived fields

| | Operators in the rule | `DerivedFields` |
|---|---|---|
| Evaluated | on every pair | once per ticket |
| Comparison ceiling | the text-rule ceiling (200,000) | the normal ceiling (2,000,000) |
| Flexibility | any JsonLogic composition (`if`, `in`, mixing fields) | a straight pipeline of steps per field |
| Empty or missing text | text operators treat null as `""`; the rule must guard `""` itself | `SkipIfEmpty` leaves such tickets out |
| Best for | small groups, one-off or conditional logic | large groups, and anything the rule compares with `==` |

Mixing is fine: a derived field can be one side of a larger rule.

### 7.6 Regular-expression limits

The text operators and steps build their regular expressions with `RegexOptions.NonBacktracking | CultureInvariant`, a
**linear-time engine**, plus the caller's options. Consequences:

- **Not supported:** look-ahead and look-behind, back-references, atomic groups, and the `RightToLeft`, `ECMAScript` and
  `Compiled` options. A pattern that uses one is rejected with a message that says so.
- Each match has a **1-second timeout**; a text over **1,000,000 characters** is rejected.
- Built regexes are cached (256 entries; the cache is emptied when it fills).
- `~=`/`regex` uses the backtracking engine with the 1-second timeout, so a pattern can use look-around, and a pattern prone
  to catastrophic backtracking fails instead of holding the worker.

## 8. The result

`TicketDedupResultV1(Succeeded, EffectiveScope)` derives `BaseResult`.

| Member | Meaning |
|---|---|
| `Succeeded` | `true` when the find completed in full and no resolution failed |
| `EffectiveScope` | The scope that was used ([5.1](#51-scope)) |
| `DryRun` | Echo of the input |
| `Duplicates` | `Dictionary<primary group, Dictionary<primary ticket id, Dictionary<duplicate group, IReadOnlyList<TicketRecordV1>>>>` |
| `Primaries` | `Dictionary<ticket id, TicketRecordV1>` for the primaries the scope lists ([5.2](#52-order-claim-once-and-no-chains)) |
| `Groups` | One `TicketDedupGroupSummaryV1(Group, Order, Fetched, Truncated, Primaries, Duplicates) { Skipped }` per group |
| `Resolutions` | One `TicketResolveOutcomeV1(Id, Group, PrimaryId, Status) { ErrorCode, Error }` per duplicate |
| `ErrorCode`, `Error` | Set when `Succeeded` is `false` (bounded to 512 characters) |

`TicketRecordV1(Id, RecordId, Group) { Fields }`: `Id` is the ticket number, `RecordId` the product's internal id (the
`sys_id` for ServiceNow) and `Fields` holds **only the fields requested in `Fields`**. `Id`, `RecordId` and `Group` are
always present because resolution needs them. `TicketResolveStatus` is `Resolved`, `NotFound`, `Failed` or `Skipped`.

**Error codes** (`ServiceNowWorkflowConstants`):

| `ErrorCode` | When |
|---|---|
| `InvalidInput` | Defined in `ServiceNowWorkflowConstants` but **not returned by any code path**: an invalid workflow input faults the instance with an `ArgumentException`, and an invalid step request throws one |
| `FindFailed` | The find step failed (after its retries), or returned nothing |
| `FindTruncated` | A group was cut at `MaxTicketsPerGroup`, or the comparison budget was used up. The partial map is returned and nothing is resolved |
| `ResolveFailed` | At least one resolve outcome is `Failed`, or a step failure escaped an overridden `ResolveDuplicatesAsync`. `NotFound` and `Skipped` do not count |

**What `Primaries` holds under `CrossGroup` and `All`.** A primary is a ticket that is not a duplicate of another, so
the dictionary includes tickets that have no duplicates. Use `Duplicates` to find the tickets that have duplicates: a
non-empty `Primaries`, or a group count above 0, does not mean that anything duplicates. (Earlier versions listed only
primaries with duplicates, in every scope.)

- Not listed: duplicates, tickets skipped by `SkipIfEmpty`, a second copy of a ticket an earlier group already holds, and
  tickets beyond `MaxTicketsPerGroup`.
- Under `CrossGroup`, two equal tickets of one group are never compared with each other, so both are listed unless a
  lower-order ticket claims them.
- When the comparison budget runs out, the primaries found before the stop are listed; the ticket being compared and all
  later ones are not.
- On any truncated find, a listed ticket can have duplicates, or be a duplicate of a ticket, that was not read or
  compared.
- The dictionary is keyed by ticket number. Listed tickets that share a number get one entry (the one that has
  duplicates, else the first), while the group counts include each of them. If several of them have duplicates, the entry
  is the one whose duplicate was claimed last: the others' duplicates then resolve with its `{primary.recordId}` and
  `{primary.group}`, and duplicate lists of one group merge (this last case applies in every scope, `WithinGroup`
  included).

**Example.** Two groups, default scope (`CrossGroup`): the Service Desk tickets `INC0010005` and `INC0010009` duplicate the
Network Ops ticket `INC0010001`; `INC0010002` and `INC0010007` duplicate nothing. Shown as the Workflow engine writes it:
camelCase property names, enums as names and null members left out. Dictionary keys (group names, ticket numbers, field
names) are written as they are. The empty `additionalData` bag that every `BaseResult` carries is left out of the example.
The member names in the tables above are the .NET names.

```json
{
  "succeeded": true,
  "effectiveScope": "CrossGroup",
  "dryRun": false,
  "duplicates": {
    "Network Ops": {
      "INC0010001": {
        "Service Desk": [
          { "id": "INC0010005", "recordId": "9de5069c5f3322001a3bcd1de05c3b1a", "group": "Service Desk",
            "fields": { "short_description": "VPN down in Berlin", "opened_at": "2026-10-08 07:12:41" } },
          { "id": "INC0010009", "recordId": "3f1b2f825f3322001a3bcd1de05c3b4c", "group": "Service Desk",
            "fields": { "short_description": "VPN down in Berlin", "opened_at": "2026-10-08 09:40:02" } }
        ]
      }
    }
  },
  "primaries": {
    "INC0010001": { "id": "INC0010001", "recordId": "1c741bd70b2322007518478d83673af3", "group": "Network Ops",
                    "fields": { "short_description": "VPN down in Berlin", "opened_at": "2026-10-08 06:55:10" } },
    "INC0010002": { "id": "INC0010002", "recordId": "46b9490da9fe1981003c938dab89bda3", "group": "Network Ops",
                    "fields": { "short_description": "Switch fan alarm", "opened_at": "2026-10-08 06:58:33" } },
    "INC0010007": { "id": "INC0010007", "recordId": "57af7aec73d4300bc1f4a5b9bac1a8c1", "group": "Service Desk",
                    "fields": { "short_description": "Printer out of toner", "opened_at": "2026-10-08 08:03:27" } }
  },
  "groups": [
    { "group": "Network Ops",  "order": 0, "fetched": 2, "truncated": false, "primaries": 2, "duplicates": 0, "skipped": 0 },
    { "group": "Service Desk", "order": 1, "fetched": 3, "truncated": false, "primaries": 1, "duplicates": 2, "skipped": 0 }
  ],
  "resolutions": [
    { "id": "INC0010005", "group": "Service Desk", "primaryId": "INC0010001", "status": "Resolved" },
    { "id": "INC0010009", "group": "Service Desk", "primaryId": "INC0010001", "status": "Resolved" }
  ]
}
```

The shape is `Duplicates[primary group][primary ticket number][duplicate group] = [tickets]`. `Fetched` counts the rows read,
including a row dropped because an earlier group already held that ticket; `Primaries` in a group summary counts the
primaries of the group that the scope lists.

## 9. Resolving duplicates

- **On by default.** A run that is not a `DryRun` resolves what it finds. Because that is destructive, validation **fails
  closed**: an input with no `Resolution` (and not `DryRun`) faults before any ticket is read. Start with `DryRun = true`
  to review the map.
- **`Resolution`** is `TicketResolutionV1(Dictionary<string, string> Fields)`: the fields to set on each duplicate, at
  most 32, each name a valid field name and each value at most 4,096 characters. A value may contain placeholders:

  | Placeholder | Replaced by |
  |---|---|
  | `{primary.id}` | the primary's ticket number |
  | `{primary.recordId}` | the primary's record id |
  | `{primary.group}` | the primary's group |
  | `{duplicate.id}` | the duplicate's ticket number |
  | `{duplicate.group}` | the duplicate's group |

  `{{` and `}}` give literal braces; a substituted value is not expanded again; an unknown placeholder or an unpaired brace
  is rejected at validation (`TicketResolutionTemplate.Check`).
- **Batches.** The default `ResolveDuplicatesAsync` flattens the map in a fixed order (group, then primary, then
  duplicate), cuts it into batches of `ResolveBatchSize`, and calls `ITSM/Ticket/ResolveDuplicates` once per batch. The
  batch size is raised if needed so that a run makes at most 100 calls (history stays small) and is capped at 200.
- **Never retried.** The resolve step changes state, so the workflow calls it without retry. A failed batch (the step
  itself fails) marks its tickets `Failed` with a message that says their outcome is unknown and that they may already
  have been resolved, because the step can fail after it resolved some of the batch; the later batches still run. The
  step records a failure **per ticket**: an exception for one ticket becomes that ticket's `Failed` outcome (message
  bounded to 512 characters) and the rest of the batch is still processed; only a cancellation of the step's own token
  propagates. An `HttpClient` timeout is not one: that ticket becomes `Failed` (its update may have been applied) and
  the batch goes on. A ticket the step returns no outcome for is also `Failed`, so no duplicate silently drops out.
- **Idempotent by construction.** Resolution is a field update to fixed values, so repeating it is harmless. A step runs
  at least once: after a lease lapses mid-run, its message is redelivered. A product adapter must keep
  `ResolveTicketAsync` idempotent.
- **Re-runs.** A resolved ticket is still a ticket in the group. Unless `TicketFilter` excludes it (for example
  `active=true` once closing sets `active` to false), the next run finds it again, updates it again and repeats any work
  note. Always filter on the state that resolution changes.

## 10. Overriding resolution

Some teams close tickets with the Table API (the default), others with the Import Set API. Resolution is therefore a
virtual step of an abstract base:

```
WorkflowBase<TInput, TicketDedupResultV1>
 └─ TicketDedupWorkflowBase<TInput> where TInput : TicketDedupInputV1   (public, abstract, no [Workflow])
     ├─ TicketDedupWorkflowBase                                          (TInput = TicketDedupInputV1)
     │   └─ TicketDedupWorkflow                                          (internal, [Workflow] ITSM/Ticket/Dedup V1)
     └─ your workflow                                                    (needs its own [Workflow] name and version)
```

| Member | Default | Override to |
|---|---|---|
| `protected virtual Task<IReadOnlyList<TicketResolveOutcomeV1>> ResolveDuplicatesAsync(WorkflowRunContext context, TInput input, TicketDuplicateFindResultV1 found)` | batches `ITSM/Ticket/ResolveDuplicates` calls | resolve in your own way; return one outcome per duplicate |
| `protected virtual string? ValidateResolution(TInput input)` | requires `Resolution.Fields` ([9](#9-resolving-duplicates)) | validate your own inputs instead; return an error text or `null`. Called only for a run that is not a dry run and whose input is otherwise valid ([4](#4-inputs-and-defaults)) |
| `protected static IReadOnlyList<TicketDuplicateResolveItemV1> CreateResolveItems(TicketDuplicateFindResultV1 found)` | n/a | helper: the deterministic flat list of (duplicate, primary) |
| `protected static ITicketDedupSteps CreateResolveSteps(WorkflowRunContext context, TInput input)` | n/a | helper: the non-retrying step client for `input.ServiceKey` |

An override takes the tickets to change from `CreateResolveItems` or `Duplicates`, never from every entry of
`Primaries`, which under `CrossGroup` and `All` also holds tickets without duplicates.

`ExecuteAsync` is sealed; the flow of [1](#1-how-a-run-works) cannot be changed. The generic form lets an override take
extra input: derive your input from `TicketDedupInputV1` and pass it as `TInput`.

**Rules for an override.** It runs inside the workflow body, which is replayed from the start on every turn, so it must
be deterministic and replay-safe (see [`workflow/authoring-guide.md`](../workflow/authoring-guide.md#the-determinism-rule)):

- Read time only from the context (`CurrentUtcDateTime`), wait only with its durable timers, create ids only with its
  `NewGuid`. No system clock, random numbers, thread sleeps, I/O, environment variables or static mutable state.
- Emit no log lines or metrics (they would repeat on every replay); steps carry the telemetry.
- Await with `ConfigureAwait(true)`; catch only `StepFailedException` and `SubWorkflowFailedException`.
- Do not throw for a per-ticket failure: return a `Failed` outcome. A step failure that escapes is caught by the base class
  and reported as `ResolveFailed` with no outcomes.
- A state-changing call must not be retried by the workflow (use `CreateClient`, not `CreateRetryableClient`).
- Keep the history small: batch, as the default does.

**Example: resolve through the Import Set API.** (Adapted from the test workflow
`test/servicenow/Workflow/Workflows/ImportDedupTestWorkflow.cs`, which uses a stand-in import contract. The snippet below
substitutes `IServiceNowImportApiSteps`; the staging-table columns are placeholders for your own transform map, and the
snippet itself is not compiled.)

```csharp
public sealed record ImportDedupInputV1(string TicketType, IReadOnlyList<string> AssignmentGroups, JsonObject ComparisonRule, string StagingTable)
    : TicketDedupInputV1(TicketType, AssignmentGroups, ComparisonRule);

[Workflow(Name = "Acme/ITSM/Ticket/ImportDedup", Version = "V1")]
internal sealed class ImportDedupWorkflow(IJsonLogicEngine ruleEngine) : TicketDedupWorkflowBase<ImportDedupInputV1>(ruleEngine)
{
    protected override string? ValidateResolution(ImportDedupInputV1 input)
        => string.IsNullOrWhiteSpace(input.StagingTable) ? "StagingTable is required." : null;

    protected override async Task<IReadOnlyList<TicketResolveOutcomeV1>> ResolveDuplicatesAsync(
        WorkflowRunContext context, ImportDedupInputV1 input, TicketDuplicateFindResultV1 found)
    {
        IServiceNowImportApiSteps import = context.CreateClient<IServiceNowImportApiSteps>(input.ServiceKey);
        List<TicketResolveOutcomeV1> outcomes = [];
        foreach (TicketDuplicateResolveItemV1 item in CreateResolveItems(found))
        {
            TicketResolveStatus status;
            try
            {
                StepResponse<ServiceNowImportSetResponse> response = await import.PostV2Async(
                    input.StagingTable,
                    new Dictionary<string, object>
                    {
                        ["u_sys_id"] = item.Duplicate.RecordId,
                        ["u_duplicate_of"] = item.Primary.Id,
                    }).ConfigureAwait(true);
                status = response.Code == StepCode.Success ? TicketResolveStatus.Resolved : TicketResolveStatus.Failed;
            }
            catch (StepFailedException)
            {
                status = TicketResolveStatus.Failed;
            }

            outcomes.Add(new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, status));
        }

        return outcomes;
    }
}
```

Register it next to the Import API steps and start the run with the new workflow's name and version:

```csharp
worker.AddITSMTicketDedupWorkflow<ImportDedupWorkflow>();   // instead of, or next to, the default
worker.AddITSMServiceNowTicketDedupSteps();                  // the find step is still the standard one
worker.AddITSMServiceNowImportApiSteps();
```

## 11. Adding another ITSM product

Contributor material, moved to [docs/dev/itsm-ticket-dedup.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/itsm-ticket-dedup.md#11-adding-another-itsm-product).

## 12. ServiceNow specifics

`ServiceNowTicketDedupSteps` (`internal sealed`) uses the Table API through `IServiceNowTableApiClient`: `number`,
`sys_id` and `sys_created_on` are the three fields above.

**Query composition** (`ServiceNowTicketQueryBuilder`, per group):

| Part | Rule |
|---|---|
| Group clause | A 32-character hexadecimal value is taken as a `sys_id` → `assignment_group=<sys_id>`; anything else is a name → `assignment_group.name=<name>` |
| Escaping | A `^` inside a value is written `^^` |
| Filter | Split on `^NQ`; the group clause is put in front of **every** OR segment, so the group applies to all of them |
| First condition | A filter, or a `^NQ` segment of it, may not start with `OR` (`ORcaller_id=jane`): `^OR` joins the condition in front of it, which would be the group condition, so such a filter is refused with an `ArgumentException` before anything is sent |
| Ordering | Any `ORDERBY` already in the filter is dropped. The query ends with `^ORDERBY<field>` (or `^ORDERBYDESC<field>`) and then `^ORDERBYsys_id` as tie-break |
| Table | `TicketType` must look like a table name (lower-case letters, digits, underscores; starts with a letter) |

**The filter is trusted input.** It is passed into ServiceNow's own query language, so by design it can add conditions of
its own with `^`, `^OR` and `^NQ`. It decides which tickets of a group the run reads, and so which it resolves. Take the
value from the workflow author or an administrator, never from an end user or from the text of a ticket.

For groups `Network Ops` and the filter `active=true^priority<=2^NQactive=true^category=network` the query is
`assignment_group.name=Network Ops^active=true^priority<=2^NQassignment_group.name=Network Ops^active=true^category=network^ORDERBYsys_created_on^ORDERBYsys_id`.

**Reading.** `GET /api/now/v2/table/{table}` with `sysparm_query`, `sysparm_fields` (the fetch set),
`sysparm_exclude_reference_link=true`, `sysparm_display_value` (`true` or `false` from `UseDisplayValues`),
`sysparm_no_count` and offset paging in pages of **200**; it stops at `Limit` or on a short page. Cell values are turned into
strings (a number or boolean keeps its JSON text). A reference field is the `sys_id` with `UseDisplayValues = false` and the
display value with `true`, so write the rule and `ExactMatchFields` for the representation you chose. A non-success
status, or an answer that cannot be read, is thrown as an `InvalidOperationException` with a bounded message such as
`ServiceNow answered the ticket query on table 'incident' with HTTP 503 (ServiceUnavailable)`, which is the failure the
workflow sees from the find step.

**Resolving.** `PATCH /api/now/v2/table/{table}/{sys_id}` with the expanded fields as the body, asking for `sys_id,number`
back. `Resolved` when the status says so (even if the response body cannot be read; a warning is logged), `NotFound` on
404, otherwise a thrown `InvalidOperationException` with a bounded message such as `HTTP 500 (InternalServerError)`. A record id that is not a
32-character `sys_id`, a table name that is not a table name, or an invalid field name fails that ticket and **sends
nothing**. A transport failure (a refused connection, say) is rethrown as its real exception type. An `HttpClient`
timeout is thrown as a `TimeoutException`, with the `TaskCanceledException` inside it: from a query it fails the find step
as a transient failure ("The ServiceNow ticket query on table 'incident' timed out."), from an update it fails that
ticket ("The ServiceNow ticket update on table 'incident' timed out; it may have been applied.").

**Retries.** A call to ServiceNow can be retried at two levels. The ServiceNow client retries at the HTTP level, inside
every call it makes (to the dedup steps and to the Table and Import API steps alike); the workflow retries the whole
find step ([1](#1-how-a-run-works)). The HTTP-level layer, its rules and how to tune it:

- **What is retried.** A safe request (`GET`, `HEAD`, `OPTIONS`) is retried on a transport failure
  (`HttpRequestException`), `408`, `429` and any `5xx`. A state-changing request (`POST`, `PUT`, `PATCH`, `DELETE`, so the
  resolve `PATCH`) is retried on `429` only, because ServiceNow refused it before acting; it is never replayed after a `5xx`.
  A host-supplied `ShouldHandle` can narrow this but never widen the state-changing rule.
- **Defaults.** 3 retries, exponential backoff with jitter starting at 2 s. A `Retry-After` header is honoured and capped at
  `MaxDelay` (30 s by default). When the retries run out, the caller gets the last response, so a persistent `503` still reaches
  the step as a `503`.
- **Tuning.** Configure the named `HttpRetryStrategyOptions` of the HTTP client:
  `services.Configure<HttpRetryStrategyOptions>("<http client name>", options => options.MaxRetryAttempts = 5)`
  (`Microsoft.Extensions.Http.Resilience`). The options name is the effective HTTP client name: the `httpClientName`
  argument of the registration method, or the client's service key when it is omitted. `Delay` and `MaxDelay` are settable
  too, and a `ShouldHandle` that returns `false` switches the retries off.
- **Limits of the layer.** It is a retry strategy only: no attempt timeout and no circuit breaker are added.
  `HttpClient.Timeout` (100 s by default) bounds the whole sequence, waits included: when it elapses, for example during
  a long `Retry-After` wait, the query fails as a transient timeout and the update's ticket is reported `Failed` (the
  update may have been applied). Set it where the client is registered (`client.Timeout = ...` in the `AddHttpClient`
  configure action). The layer is installed once per HTTP
  client name, however many of the `AddServiceNow*ApiClient` methods share the name. Do not add another retry
  handler (for example `AddStandardResilienceHandler`) to the same named client, or the attempts multiply.

How the two levels combine:

- A non-success HTTP status that is still there after the HTTP-level retries is thrown as an `InvalidOperationException`
  (see Reading and Resolving above). The workflow classifies that as a caller-or-configuration failure and does not retry
  it again, so a status is never retried at both levels and the retries do not multiply.
- A transport failure keeps its real exception type in the step's failure details (`HttpRequestException`, timeout),
  which the engine classifies as transient: the HTTP-level layer retries a safe request on it and, if it persists, the
  workflow's find retry runs the whole step again. Lower `Retry.MaxAttempts` (1 disables it) where the HTTP-level layer
  should be the only retry.
- An `HttpClient.Timeout` that elapses (it bounds the whole HTTP-level sequence, waits included) reaches the step as a
  `TaskCanceledException`. While the step's own token is live that is a failure, not a cancellation. A query fails as a
  transient `TimeoutException`, so the workflow's find retry runs the whole step again, each attempt with its own HTTP
  retries and its own timeout: a find that times out on every attempt takes about `Retry.MaxAttempts` ×
  `HttpClient.Timeout`, plus the backoff. A resolve marks that ticket `Failed` and goes on with the next one; its update
  may have been applied, and neither level retries it.
- The resolve step is never retried by the workflow; only the HTTP-level rules apply to its requests.

**Why the legacy client methods.** The steps call `IServiceNowTableApiClient.GetRecordsAsync` and `UpdateRecordAsync`
(the "legacy" methods, which return `ServiceNowTableQueryResult` and `ServiceNowTableRecordResult`) instead of the generic
`GetAsync<TResp>` and `UpdateAsync<TReq, TResp>`. The legacy methods return types that model ServiceNow's
`{"result": ...}` envelope themselves, so the steps read the rows from `ServiceNowTableQueryResult.Result` and the
updated ticket from `ServiceNowTableRecordResult.Result`. The generic methods declare the payload as their response type
instead, and the response transformer of `ServiceNow.Api.Client` (`ServiceNowTransformingHandler`) unwraps the envelope
for them, so `GetV2Async<T>`, `CreateV2Async`, `UpdateV2Async` and the other V2 methods of `ServiceNowTableApiSteps` get
the record itself. The transformer deliberately skips the six legacy methods (`GetRecordsAsync`, `CreateRecordAsync`,
`GetRecordByIdAsync`, `UpdateRecordAsync`, `ReplaceRecordAsync`, `DeleteRecordAsync`): they share their URL templates with
the generic methods, so it tells them apart by the Refit method name, and unwrapping their responses would leave
`Result` empty.

**Telemetry.** Instruments `step.servicenow_ticket_dedup.{query|resolve}.{runs|failures|active}` on the shared
`WorkflowInfrastructureMeter` (or a meter created by an injected `IMeterFactory`), with no tags (a ticket, group or
execution id would make the number of series unbounded). Logs carry the table, status code, offset and counts; never
response bodies, filters or group names. The workflow body emits neither metrics nor log lines ([10](#10-overriding-resolution)).

## 13. Limits

| Constant (`ServiceNowWorkflowConstants`) | Value | Applies to |
|---|---|---|
| `MAX_ASSIGNMENT_GROUPS` | 20 | groups per run |
| `DEFAULT_MAX_TICKETS_PER_GROUP` | 500 | `MaxTicketsPerGroup` default |
| `MAX_TICKETS_PER_GROUP` | 5,000 | `MaxTicketsPerGroup` maximum |
| `MAX_TOTAL_TICKETS` | 10,000 | `groups × MaxTicketsPerGroup` |
| `MAX_COMPARISONS` | 2,000,000 | rule evaluations per run |
| `MAX_COMPARISONS_TEXT_RULES` | 200,000 | the same, for a rule with a regex, a text operator or a custom operator |
| `MAX_DERIVED_FIELDS` | 8 | derived fields per run |
| `MAX_STEPS_PER_DERIVED_FIELD` | 8 | steps per derived field |
| `DEFAULT_RESOLVE_BATCH_SIZE` | 50 | `ResolveBatchSize` default |
| `MAX_RESOLVE_BATCH_SIZE` | 200 | `ResolveBatchSize` maximum, and the cap of the automatic raise |
| `MAX_FIELDS` | 64 | entries in each of `Fields`, `ComparisonFields`, `ExactMatchFields` |
| `MAX_RULE_LENGTH` | 16,384 | characters of the compact JSON text of `ComparisonRule` (nesting depth is also limited to 32) |
| `MAX_RESOLUTION_FIELDS` | 32 | fields in `Resolution` |
| `MAX_TIMER_DAYS` | 366 | longest retry interval |
| `MAX_ERROR_LENGTH` | 512 | characters of any reported error text, including the joined validation messages |
| `MAX_VALIDATION_MESSAGES` | 20 | problems one validation reports ([4](#4-inputs-and-defaults)) |
| `JsonLogicTextTransforms.MAX_TEXT_LENGTH` | 1,000,000 | characters of text given to a text operator or step |

Retry policy limits: 1 to 20 attempts, positive intervals, a finite backoff coefficient of at least 1.
`ServiceNowDTFxConstants` carries the same constants with the same values for the Durable Task adapter
([16.3](#163-differences-from-the-workflow-adapter)).

## 14. Known limitations and what is unverified

- **Not verified against a live ServiceNow instance.** The unit tests pin only the strings this feature generates and
  parses, against a stubbed HTTP handler. Unconfirmed: the `^^` escape for a literal caret in a value; dot-walking
  `assignment_group.name=<name>` for a group given by name; that an `^ORDERBY...` appended after the last `^NQ` segment
  orders the whole union; the `True` casing Refit sends for `sysparm_no_count` and `sysparm_exclude_reference_link`;
  that reference fields come back as plain strings with `exclude_reference_link=true`; that `sysparm_fields` on the PATCH
  trims the response to `sys_id,number`.
- **The steps depend on the transformer leaving the legacy methods enveloped.** `GetRecordsAsync` and `UpdateRecordAsync`
  read the `{"result": ...}` envelope themselves ([12](#12-servicenow-specifics)); the envelope tests of
  `ServiceNow.Api.Client.Tests` pin that `ServiceNowTransformingHandler` does not unwrap them.
- **No timeout of its own.** The dedup input has no step-timeout option (compare NetTiller's `NetTillerStepOptions.StepTimeout`),
  and the workflow schedules its steps without an attempt timeout. The step does observe the engine's cancellation token
  ([5.4](#54-the-comparison-budget)), and the two budgets and the paging limits bound the work. The only time bound on
  the ServiceNow calls is `HttpClient.Timeout` of the named client (100 s by default), per HTTP call. A timed-out update
  fails only its own ticket and the batch goes on, so a hung ServiceNow can hold a resolve batch for up to the batch
  size × `HttpClient.Timeout`: 50 × 100 s, about 83 minutes, for the default batch of 50, and about 5.6 hours for the
  largest batch of 200. Lower `HttpClient.Timeout` on the named `HttpClient` (for example `client.Timeout =
  TimeSpan.FromSeconds(20)` in the `AddHttpClient` configure action) where that is too long, and keep it above the
  longest `Retry-After` you want the retry layer to wait out.
- **Authentication is the host's job.** Nothing in `ServiceNow.Api.Client` attaches credentials. The host must add its
  authentication (a delegating handler, for example `AddOAuth2TokenHandler` from the foundation `Http` project, or basic
  authentication) to the named `HttpClient`.
- **The result is held in history, and can be large** (both adapters). Under `CrossGroup` and `All`, `Duplicates` and
  `Primaries` together can hold every ticket read (up to `MAX_TOTAL_TICKETS`, 10,000), even in a dry run or when nothing
  duplicates, and they are stored both in the find's result and in the run's output. On the Durable Task adapter a large
  result may exceed a backend's message limit (4 MB is a common gRPC default; the limit that applies was not verified).
  No payload limit of the Workflow engine was verified either. List only the `Fields` needed, and narrow `TicketFilter`
  for large runs (a `MaxTicketsPerGroup` below a group's size truncates the run, so nothing is resolved).
- **A ticket returned for more than one group** (for example one that moved while the run was reading) is kept in the
  first group only ([5.2](#52-order-claim-once-and-no-chains)).
- **The matcher is quadratic within a bucket.** `ExactMatchFields` is the lever for large groups.
- **One product.** The base class and the workflow live in the `servicenow` product, so a second ITSM product cannot
  reuse them without a new sanctioned architecture exception ([11](#11-adding-another-itsm-product)).

## 15. Testing

Contributor material, moved to [docs/dev/itsm-ticket-dedup.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/itsm-ticket-dedup.md#15-testing).

## 16. The Durable Task adapter

The same feature runs on the Durable Task Framework: the orchestration `ITSM/Ticket/Dedup` `V1`
(`ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME` and `_VERSION`) calls two activities, `ITSM/Ticket/FindDuplicates` and
`ITSM/Ticket/ResolveDuplicates` (`ACT_TICKET_FIND_DUPLICATES_*` and `ACT_TICKET_RESOLVE_DUPLICATES_*`, both `V1`). The flow
is that of [1](#1-how-a-run-works), with the orchestration for the workflow and the activities for the steps: an invalid
input faults the instance (`Failed`) with an `ArgumentException` named `input` before any activity is scheduled; a failed find or
resolve is a `Completed` instance whose result has `Succeeded = false`. The input, the result, the error codes, the limits and
the matching rules are those of [4](#4-inputs-and-defaults) to [9](#9-resolving-duplicates) and [13](#13-limits);
[16.3](#163-differences-from-the-workflow-adapter) lists what differs. The stack itself is described in
[`dtfx/`](../dtfx/index.md).

### 16.1 Projects and layering

Contributor material, moved to [docs/dev/itsm-ticket-dedup.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/itsm-ticket-dedup.md#161-projects-and-layering).

### 16.2 Registration and starting a run

```csharp
services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com/"));

services.AddDurableTaskWorker(worker =>
{
    worker.AddITSMTicketDedupOrchestration();         // ServiceNow.DTFx: the orchestration
    worker.AddITSMServiceNowTicketDedupActivities();  // ServiceNow.DTFx: the ServiceNow activities
});
```

| Method (on `IDurableTaskWorkerBuilder`) | Effect |
|---|---|
| `AddITSMTicketDedupOrchestration()` | Registers the default orchestration `ITSM/Ticket/Dedup` `V1` |
| `AddITSMTicketDedupOrchestration<TOrchestration>()` | Registers a subclass of `TicketDedupOrchestrationBase<TInput>` under its own `[Orchestration]` name and version. Throws `InvalidOperationException` if the type is abstract or lacks its **own** attribute: the bases carry none and an attribute is not read from a base class |
| `AddITSMServiceNowTicketDedupActivities(serviceKey = null, tableApiClientServiceKey = null, httpClientName = null, settings = null)` | Registers the Table API client under `tableApiClientServiceKey` (blank means `serviceKey` when one is given, so that two instances never share a client, otherwise `"ServiceNow"`), `ITicketDedupActivities` (transient, or keyed transient with a `serviceKey`), then the two annotated activities. A `serviceKey` prefixes both activity names (`prod-snow/ITSM/Ticket/FindDuplicates`) |

The host also registers a Durable Task storage provider and, to start runs from code, a `TaskHubClient` built with a
`TypelessJsonDataConverter` (`samples/Web/NetTillerDTFxWorker` shows the pieces). **Several ITSM instances** work as in
[3](#3-registration-and-starting-a-run): register the orchestration once and the activities once per instance under its own
key, and name the key in the input's `ServiceKey`; the orchestration calls `context.CreateClient<ITicketDedupActivities>(input.ServiceKey)`.
Each client key needs a named `HttpClient` of the same name (or pass `httpClientName`). The dedup activities and
`AddITSMServiceNowTableApiActivities` can share one client key; the client and its handler are registered once.

Start a run with a `TicketDedupInputV1` built as in [3](#3-registration-and-starting-a-run) (its rule is a `JObject`):

```csharp
TaskHubClient client = provider.GetRequiredService<TaskHubClient>();
OrchestrationInstance instance = await client.CreateOrchestrationInstanceAsync(
    ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME, ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_VERSION, input);
OrchestrationState? state = await client.WaitForOrchestrationAsync(instance, TimeSpan.FromMinutes(10), cancellationToken);
TicketDedupResultV1 result = new TypelessJsonDataConverter().Deserialize<TicketDedupResultV1>(state!.Output);
```

(The snippets are not compiled.)

### 16.3 Differences from the workflow adapter

| Topic | Workflow adapter | Durable Task adapter |
|---|---|---|
| Contract and constants | `ITicketDedupSteps`, `TicketDedupStepsBase`, `ServiceNowWorkflowConstants` (`WORKFLOW_*`, `STEP_*`) | `ITicketDedupActivities`, `TicketDedupActivitiesBase`, `ServiceNowDTFxConstants` (`ORCH_*`, `ACT_*`). Every limit and error-code constant has the same name and value ([13](#13-limits)) |
| Comparison rule type | `System.Text.Json.Nodes.JsonObject` | Newtonsoft `JObject`. `TicketComparisonRules.Parse(string)` and `From(JsonNode)` exist on both and read literals as written; here they throw `JsonReaderException` for text that is not one JSON object |
| Rule literals in history | Kept as written | Date-shaped strings and numbers are normalized when the orchestration input is read back ([16.4](#164-wire-format)) |
| Cancellation | The find step gets the engine's token and checks it before each group and evaluation ([5.4](#54-the-comparison-budget)) | The framework hands an activity no token: the activities pass `CancellationToken.None` and the matcher checks none. Only the two budgets, the paging limits and `HttpClient.Timeout` bound a find |
| `HttpClient` timeout | Turned into a `TimeoutException`: a transient find failure, or the one ticket's `Failed` outcome ([9](#9-resolving-duplicates), [12](#12-servicenow-specifics)) | Turned into a `TimeoutException` as in the workflow adapter: a find failure that is retried, or the one ticket's `Failed` outcome ([16.5](#165-retry-timeouts-and-idempotency)) |
| Find retry | `Retry` policy; none for a failure marked non-retriable or in the category `CallerOrConfig` | `Retry` policy through `CreateRetryableClient`; none when the failure, or a failure it wraps (to a depth of 16), is an `ArgumentException` or `InvalidOperationException` or a subclass. A `FormatException` or `KeyNotFoundException` **is** retried. `MaxAttempts` of 1 uses a plain client |
| Overriding resolution | `TicketDedupWorkflowBase<TInput>`; `ResolveDuplicatesAsync(WorkflowRunContext, ...)`, `CreateResolveSteps` | `TicketDedupOrchestrationBase<TInput>` (and `TicketDedupOrchestrationBase` for the standard input); `ResolveDuplicatesAsync(EOrchestrationContext, TInput, TicketDuplicateFindResultV1)`, `ValidateResolution`, `CreateResolveItems`, `CreateResolveActivities` |
| Telemetry | `step.servicenow_ticket_dedup.*` | `activity.servicenow_ticket_dedup.{query\|resolve}.{runs\|failures\|active}` on `DTFxMeter.Instance` (meter `GoldBull.DTFx`) or a meter an injected `IMeterFactory` creates; no tags |

An override follows the rules of [10](#10-overriding-resolution) with the engine's names: time only from
`context.CurrentUtcDateTime`, waiting only with `context.CreateTimer`, ids only from `context.NewGuid`, `ConfigureAwait(true)`,
no logs or metrics, and catching only `TaskFailedException` and `SubOrchestrationFailedException` (`SourceHygieneTests` scans
the shipped bases for forbidden APIs). A derived class needs its own `[Orchestration]` name and version, and an older version
stays registered while instances of it run. A state-changing call uses `CreateClient`, never `CreateRetryableClient`.

### 16.4 Wire format

The framework stores the orchestration input and output and every activity request and result in its history as JSON from
`TypelessJsonDataConverter` (Newtonsoft) and replays running instances from it, so the DTOs are a wire contract: renaming a
member or changing its type breaks an instance that started before the change (see also the
[constraint](../dtfx/index.md#2-the-wire-format-is-the-typeless-newtonsoft-converter) in the DTFx documentation).
Those history entries can be large; see the note on result size in [14](#14-known-limitations-and-what-is-unverified).

- **Shape.** camelCase member names, enums as their names (`"CrossGroup"`, `"Failed"`), a `TimeSpan` as `"00:00:05"`, no
  type metadata, `null` dictionary values kept, and the extension-data bag of `BaseInput` and `BaseResult` as a nested
  `additionalData` object.
- **Golden files.** `test/servicenow/DTFx/Goldens` holds one file for every DTO and enum of the feature and for the ServiceNow
  REST types the activities share ([16.6](#166-the-servicenow-rest-client)). `WireGolden` (`test/dtfx/Testing`) serializes a
  sample with every member set to a non-default value and compares the JSON, so a renamed, retyped or dropped member fails; it
  also reads each golden back into the type, as a replay does, and checks it serializes to the same JSON. A changed golden is
  a wire-format change and needs a new DTO version, not an edited file. Names and versions are contract too: a behaviour
  change ships as a new version constant next to the old one. Another test fails on any DTO member named like a credential
  (`ServiceKey` is the one exemption).
- **The rule is normalized once.** When the framework deserializes the orchestration input it reads dates: a string literal in
  `ComparisonRule` that looks like a date comes back as UTC (`"2026-01-01T10:00:00+05:30"` becomes `"2026-01-01T04:30:00Z"`)
  and `1.10` as `1.1`. The find request is built from that input, so the activity evaluates the normalized rule, and a second
  trip changes nothing more. Compare dates as numbers or in their normalized form, or put the value in a ticket field.
- **Activity arguments stay verbatim.** `DTFx.Core` reads the argument array of an activity request without date parsing, so
  a date-shaped string in a request, such as a resolution value for a date column, reaches the activity as written.

### 16.5 Retry, timeouts and idempotency

- **Find.** It only reads, so the orchestration retries it per `Retry` (defaults as in [4](#4-inputs-and-defaults): 3 attempts,
  5 s, ×2, 1 min) with the predicate of 16.3. A failure that remains, or a find that returns nothing, ends the run with
  `Succeeded = false` and `ErrorCode = FindFailed` (message bounded to 512 characters). A truncated find is `FindTruncated`
  and resolves nothing, also in a dry run.
- **Two retry levels.** The HTTP retry layer of [12](#12-servicenow-specifics) lives in `ServiceNow.Api.Client`, which the
  activities register in the same way, so it applies unchanged, with the same tuning. The query activity throws every failure
  as a `DurableTaskFailureException` whose inner exception is the original, a non-success status being an
  `InvalidOperationException`, and the retry predicate follows inner failures, so a status error that survives the HTTP layer
  (a persistent `503`, say) is **not** retried by the orchestration: the HTTP layer has tried it four times already, and a
  second layer would multiply the attempts. A timeout and a transport failure are retried. Lowering `Retry.MaxAttempts`
  leaves the HTTP layer as the only retry.
- **Resolve.** The orchestration never retries it (`CreateResolveActivities` returns a plain client), because it cannot tell
  whether a failed attempt applied. Batches run one after the other, at most 100 calls per run (the batch size is raised to
  fit, capped at 200). A batch whose activity fails reports every ticket in it as `Failed` with `ResolveFailed` and the failure
  message, as it does a ticket the activity returned no outcome for; later batches still run. A failure for one ticket inside
  the activity becomes that ticket's `Failed` outcome and the batch goes on, except an `OperationCanceledException`, which
  the base class and the ServiceNow activities let through.
- **Timeouts.** An `HttpClient` timeout is a `TaskCanceledException`; the activities pass no cancellation token, so every
  cancellation they see is that timeout, and they turn it into a failure as the workflow adapter does. A query fails as a
  `DurableTaskFailureException` that wraps a `TimeoutException`, which the orchestration retries ("The ServiceNow ticket
  query on table 'incident' timed out."); an update fails only that ticket, with the message "The ServiceNow ticket update
  on table 'incident' timed out; it may have been applied." (the update may have been applied before the timeout, and a
  repeat is harmless). Both are counted as failures and logged once.
- **Idempotent by construction.** Resolution sets fixed values, so repeating it is harmless; a product adapter must keep
  `ResolveTicketAsync` safe to repeat. The re-run advice of [9](#9-resolving-duplicates) applies.

### 16.6 The ServiceNow REST client

`ServiceNowTicketDedupActivities` (`internal sealed`) calls the legacy `IServiceNowTableApiClient.GetRecordsAsync` and
`UpdateRecordAsync`, and `ServiceNowTicketQueryBuilder` is the same code as on the workflow side, so the query composition, the
200-row paging, the PATCH asking for `sys_id,number` and the statuses (`Resolved`, `NotFound`, anything else thrown) are those
of [12](#12-servicenow-specifics).

The generic activities are registered separately, with the same parameters as the dedup method:
`AddITSMServiceNowTableApiActivities` for `IServiceNowTableApiActivities` (`ServiceNow/TableApi/Query`, `Create`, `GetById`,
`UpdateById` and `ReplaceById`, each as a generic `V2`, and `DeleteById` as `V1`) and
`AddITSMServiceNowImportApiActivities` for `IServiceNowImportApiActivities` (`ServiceNow/ImportApi/Post` and `GetById`, `V2`). They answer with `ActivityResponse<T>` (`Success`, `Failure` or `NotFound`) and name the REST client's own types
(`ServiceNowParms`, `ServiceNowParmsExtended`, `ServiceNowImportSetResponse` and its result item) in their signatures; the golden
files were recorded from the copies those types replaced and pin that they write and read the same history entries.

### 16.7 Adding another ITSM product

Contributor material, moved to [docs/dev/itsm-ticket-dedup.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/itsm-ticket-dedup.md#167-adding-another-itsm-product).
