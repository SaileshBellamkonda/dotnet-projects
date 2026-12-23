# ITSM Ticket Dedup: the comparison rule, descriptions and the result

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

The ticket dedup registrations do not enable the
[JSON Logic extension operators](../json/index.md#26-extension-operators). When a host registers an engine that does, the
analysis reads `val` and `exists` like `var`: `{"val":["primary","short_description"]}` names the field
`short_description`. `ComparisonFields` must then also list the fields when:

- a segment of `val` or `exists` is computed, `null`, a boolean or empty, or holds a dot, or is a number that is not
  written as a plain whole number (`1e3`, `1.0` or `-0`), or there is no segment;
- a `var`, `val` or `exists` is in the key rule of `sort`, or in the last of two or more rules of `try`, which read other
  data than the ticket pair.

A rule that uses an extension operator has the lower comparison ceiling of the text rules
([5.4](index.md#54-the-comparison-budget)).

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
[1](index.md#1-how-a-run-works)), and nothing is resolved.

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
  `TicketDedupValidation` ([4](index.md#4-inputs-and-defaults)).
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
([5.4](index.md#54-the-comparison-budget)). An operator that sets `ReadsData` and reads the current data makes the fields the rule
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
- **`SkipIfEmpty`** (default `true`): a ticket whose derived value is empty is left out of the matching entirely. It is never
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
| `EffectiveScope` | The scope that was used ([5.1](index.md#51-scope)) |
| `DryRun` | Echo of the input |
| `Duplicates` | `Dictionary<primary group, Dictionary<primary ticket id, Dictionary<duplicate group, IReadOnlyList<TicketRecordV1>>>>` |
| `Primaries` | `Dictionary<ticket id, TicketRecordV1>` for the primaries the scope lists ([5.2](index.md#52-order-claim-once-and-no-chains)) |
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
