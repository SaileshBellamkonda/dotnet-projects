# TextExtract — Public API

## 8. Public API

### 8.1 Packaging and constraints

- Project `src/foundation/TextExtract`, package and assembly `GoldBull.TextExtract`, root namespace `GoldBull.TextExtract`.
  A foundation project: **no package references and no project references**. All public types live in the project's root
  folder, hence in the root namespace. The assembly holds the template engine, the catalog and the library, and nothing
  that reads the legacy template format: the importer for that format is internal to the converter application (converter §3, `docs/dev/textextract/converter-spec.md`), so
  the package carries no code that knows a third-party format and writes no licence notice. The assembly makes its internals
  visible to the converter application, which reuses a few engine helpers (the diagnostic bag and factory, the name and
  keyword rules, the pattern-syntax scanner and the text cutter); no public member depends on that. The assembly stays free
  of package and project references of its own.
- **AOT and trimming.** The assembly is marked AOT-compatible. It uses no reflection (no `System.Reflection`, `Activator`,
  `Type.GetType`, expression trees, serializers), no `RegexOptions.Compiled`, and builds every regex through the public
  `Regex` constructors. The template and catalog readers are hand-written scanners, not regexes. The assurance for ahead-of-time
  compilation and trimming is the AOT and trim analyzers of the build, which must report no warning, and the guard tests of the
  engine (`AotGuardTests`). No published smoke host runs the engine: the NetTiller smoke host leaves it out.
- **The one sanctioned catch.** When a screen is built for the first time (§4.3) the engine catches `NotSupportedException`
  (which includes `PlatformNotSupportedException`) and runs the rule without a screen from then on. This is the platform's
  way of saying that a construct is unsupported. It is a deliberate departure from the repository rule never to catch and
  discard an exception silently (C42): a foundation library has no logger and no diagnostic channel at run time, the
  refusal is an expected outcome and not a failure, and the catch is narrow (one exception type around one call). For the
  constructs that the scan of §4.3 knows, TX0310 is the record; a refusal for any other reason (an automaton larger than
  the platform allows) leaves no trace and is not counted in `BacktrackingRuleCount`. Under `TemplateOptions.RequireScreens`
  (§8.4) the screens are built while the template is read and every refusal is the error TX0311. Every other exception is left
  alone: the engine does not swallow exceptions (§8.9).
- **Thread safety.** `TextExtractTemplate`, `TemplateSet`, `TemplateCatalog`, `TemplateLibrary`, every options type, every
  result type and `Diagnostic` are safe for concurrent use. Compiled templates are immutable once returned; the only mutation
  is the lazy publication of screens and the library's caches. A lazily built screen is published with
  `Interlocked.CompareExchange` (or an equivalent publication-only scheme): it may be built twice by racing threads, but a
  half-built one is never used. Each `Extract` call owns its mutable state, so one template can serve any number of
  concurrent extractions. There is no static mutable state. Every list that the API exposes (`FieldNames`, `Items`, `Fields`,
  `KeyFieldNames`, `StateNames`, `Templates`, `Entries`, `TemplateNames`, `Diagnostics`, `Records`) is read-only for the
  caller and stays so: an immutable array or a read-only wrapper, never a mutable list or array handed out through the
  interface.
  An empty array is an acceptable empty list, since there is nothing in it to change; a list with elements is never a
  `T[]` or a `List<T>`.
- **Allocation expectations.**
  - Reading a template allocates in proportion to its size plus the regex objects, and builds **no** non-backtracking regex
    (§4.3), except under `TemplateOptions.RequireScreens`.
  - `Extract(string)` holds the input as that string and matches each line as a range of it; a line that the screen
    rejects allocates nothing (the screen is called with the `ReadOnlySpan<char>` slice of the line), and neither does a rule
    without a screen that fails to match (the failed `Match` is the shared empty one). A rule that matches allocates its
    `Match`; each referenced field allocates the captured string once. Each emitted record allocates one array of cells and
    copies lists. The input is never split into a collection of lines.
  - `Extract(ReadOnlySpan<char>)` copies the span into a string once (regex captures need a string), then behaves as above.
  - `Extract(TextReader)` allocates one string per line, split from a rented array-pool buffer (4,096 characters, growing for a
    longer line, cleared when it is returned), and keeps no line beyond its processing.
  - Memory is `O(input)` for the string forms and `O(longest line + records)` for readers, except that a template set of
    two or more templates reads and buffers a reader first (§3.11) and then needs `O(input)` too. A trace (§3.10) adds memory in
    proportion to the lines it records.
  - These expectations are testable (an allocation-measuring test, a benchmark) and should have such a test; the platform's
    span overload of `IsMatch` and the shared empty `Match` make them hold on the target runtime.
- **Culture, time, randomness.** None is consulted (§4.6). The API contains no clock and no `TimeProvider`.
- **Language level.** The signatures below follow the repository's standards: nullable annotations enabled, XML documentation
  on every public member, `ArgumentNullException.ThrowIfNull` first in public methods, `CancellationToken` last.
  - *Strings.* The repository prefers `ArgumentException.ThrowIfNullOrWhiteSpace` for string parameters. This API departs from
    that where the empty or blank text is a valid input with a defined result (C41): the text of a template, a catalog or an
    extraction, the platform and command of `Find`, the name given to `GetTemplate`, the code given to `GetName` and
    the name given to the record indexer (an empty template is TX0002, an empty name TX2014, an unknown code `null`, an empty
    field name `KeyNotFoundException`) are checked with `ThrowIfNull` only. Parameters that are labels are checked for blank
    text: the set name and the template names of `TemplateSet.Create`.
  - *Nullability of results.* The result types annotate `Succeeded` with `[MemberNotNullWhen(true, ...)]` for their nullable
    member (`Template`, `Set`, `Catalog`).
  - *Types.* Types shown as `sealed class` may be written as `sealed record` where the standards prefer it; the members and the
    semantics stated here are the contract.
  - *Equality.* `TextExtractTemplate`, `TemplateSet`, `TemplateCatalog`, `TemplateLibrary` and `ExtractRecord` are classes (never
    records); only `ExtractRecord`, `FieldValue`, `Diagnostic` and `ExtractStatistics` have value equality, as specified. The
    options types are records (the `with` expression is how limits are overridden). `FieldDefinition`, `CatalogEntry` and the
    result types (`ExtractResult`, `TemplateParseResult`, `TemplateSetResult`, `CatalogParseResult` and `LibraryLookup`) may be
    classes or records; their equality is not part of the contract and tests must not depend on it. The result types
    `TemplateParseResult`, `TemplateSetResult`, `CatalogParseResult` and `LibraryLookup` share the pair `Succeeded` and
    `Diagnostics` and may share a base type.
  - *Regular expressions.* The repository's advice to prefer source-generated regular expressions does not apply to this
    assembly: its patterns are data supplied at run time, so a warning that suggests it is suppressed here.

### 8.2 Diagnostics

```csharp
namespace GoldBull.TextExtract;

public enum DiagnosticSeverity { Info = 0, Warning = 1, Error = 2 }

public readonly record struct Diagnostic(
    string Code,                      // "TX0104"
    DiagnosticSeverity Severity,
    string Message,                   // §6.1
    int Line,                         // template/catalog/legacy line; the input line of a run-time code (0 = n/a, as for TX1101); the example line for TX1110 to TX1112
    int Column,                       // 1-based, 0 = n/a
    string? Source = null)            // template or catalog name, when known
{
    public override string ToString(); // "[Source: ]CODE Severity[ at Line:Column]: Message"
}

public static class DiagnosticCodes   // one const string per code of §6.2 to §6.4 and §6.6, e.g. TX0104 = "TX0104"
{
    public static string? GetName(string code);   // the name of §6.2 to §6.4 or §6.6 ("DuplicateField"), or null for an unknown, unassigned or importer code (§6.5)
}
```

`ToString` writes the source and a colon and a space when `Source` is not null, then the code, a space and the severity name,
then ` at Line:Column` only when `Line` is not 0 (so `Column` 0 prints as `2:0`), then a colon, a space and the message.
Example: `second: TX1001 Error at 2:0: Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 2 is 'x'.`
When `Line` is 0 the ` at Line:Column` part is left out: `first: TX2002 Error: Template 'first' declares no key field, ...`
and `TX2001 Error: A template set needs at least one template.` Equality of `Diagnostic` is the structural equality of the record.
`GetName` throws `ArgumentNullException` for a null code and is a pure table lookup (no culture, no allocation beyond the
result). It compares the code exactly: only an upper-case code of §6.2 to §6.4 and §6.6 has a name, so a code in lower case (`tx0104`), a
code padded with spaces (`" TX0104"`, `"TX0104 "`) and a name (`DuplicateField`) give `null`. The type name
`Diagnostic` can collide with the compiler platform's type of the same name in a project that references both; such a
consumer uses an alias.

### 8.3 Values, records and results

```csharp
public enum FieldType { Text, Int, UInt, Bool, IPv4, IPv6, Mac, Duration, Bytes, Decimal, Cidr4, Cidr6 }   // Text: no typed value

public readonly struct FieldValue : IEquatable<FieldValue>
{
    public static FieldValue FromText(string text);
    public static FieldValue FromItems(IReadOnlyList<string> items);
    public bool IsList { get; }
    public string Text { get; }                    // the text of a scalar; "" for a list
    public IReadOnlyList<string> Items { get; }    // the items of a list; empty for a scalar
    public FieldType Type { get; }                 // Text for a list, an empty cell, a text that is not valid, and a field without `as`
    public string Canonical { get; }               // the canonical text of §5.1 for a typed cell; Text otherwise
    public bool TryGetInt64(out long value);       // Int
    public bool TryGetUInt64(out ulong value);     // UInt and Bytes
    public bool TryGetBoolean(out bool value);     // Bool
    public bool TryGetTimeSpan(out TimeSpan value);   // Duration
    public bool TryGetAddress([NotNullWhen(true)] out System.Net.IPAddress? value);   // IPv4 and IPv6 only; a Mac has no accessor: use Canonical
    public bool TryGetDecimal(out decimal value);  // Decimal
    public bool TryGetPrefix([NotNullWhen(true)] out System.Net.IPAddress? address, out int prefixLength);   // Cidr4 and Cidr6
    public bool Equals(FieldValue other);
    public override bool Equals(object? obj);
    public override int GetHashCode();
    public static bool operator ==(FieldValue left, FieldValue right);
    public static bool operator !=(FieldValue left, FieldValue right);
    public override string ToString();
}

public sealed class ExtractRecord : IEquatable<ExtractRecord>
{
    public IReadOnlyList<string> FieldNames { get; }       // declaration order; shared by all records of a result
    public int Count { get; }
    public FieldValue this[int index] { get; }
    public FieldValue this[string fieldName] { get; }      // ordinal, case-sensitive
    public bool TryGetValue(string fieldName, out FieldValue value);
    public bool Equals(ExtractRecord? other);
    public override bool Equals(object? obj);
    public override int GetHashCode();
    public override string ToString();
}

public readonly record struct ExtractStatistics(
    long LinesRead, long LinesUnmatched, long RuleMatches, long RecordsEmitted, long RecordsSuppressed);   // §3.10

public sealed class ExtractResult
{
    public bool Succeeded { get; }                         // no Error diagnostic
    public IReadOnlyList<string> FieldNames { get; }       // also when the run failed
    public IReadOnlyList<ExtractRecord> Records { get; }   // empty when !Succeeded
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
    public ExtractStatistics Statistics { get; }
    public ExtractTrace? Trace { get; }                    // null unless ExtractOptions.Trace was set (§3.10)
    public ExtractDrift? Drift { get; }                    // null unless ExtractOptions.Drift was set (§3.10)
    public int FailureRuleLine { get; }                    // the template line behind TX1001 and TX1005, else 0
    public bool MatchedNonBlankLine { get; }               // a rule matched a line that is not blank; a set: its first template
}

public sealed class ExtractTrace
{
    public IReadOnlyList<ExtractTraceLine> Lines { get; }
    public bool IsTruncated { get; }                       // a line was examined after MaxLines entries
}

public sealed record ExtractTraceLine(int LineNumber, string State, IReadOnlyList<ExtractTraceRule> Rules, string? Source);

public sealed record ExtractTraceRule(
    int RuleLine, IReadOnlyList<ExtractTraceCapture> Captures, string RecordAction, string FlowAction, string NextState);

public readonly record struct ExtractTraceCapture(string Field, string? Text);   // Text: null when the group took no part

public sealed class ExtractDrift
{
    public IReadOnlyList<UnmatchedLine> UnmatchedLines { get; }
    public IReadOnlyList<DroppedJoinRecord> DroppedJoinRecords { get; }
    public long DroppedJoinRecordCount { get; }            // also those left out because of MaxEntries
    public bool IsTruncated { get; }
}

public readonly record struct UnmatchedLine(string? Source, int LineNumber);
public readonly record struct DroppedJoinRecord(string? Source, int RecordNumber);   // 1-based among the template's records
```

The value type is a union (text or list) **per record**, not per column: a template-set result can hold a list in some rows and
an empty text in others for the same `collect` column (§3.11).

Contracts:

- **`FieldValue`.** `default(FieldValue)` is the empty scalar (`IsList` false, `Text` `""`, `Items` empty). `Text` and `Items`
  are never null. `FromText(null)` and `FromItems(null)` throw `ArgumentNullException`; a null item throws
  `ArgumentException`. `FromItems` copies the list, so a `FieldValue` is immutable whatever the caller does afterwards.
  Equality: both scalars with ordinal-equal text, or both lists of the same length with ordinal-equal items in the same
  order; a scalar `"x"` is **not** equal to the list `["x"]`; the empty scalar is not equal to the empty list.
  `GetHashCode` is consistent with `Equals`. `ToString` returns the text of a scalar and, for a list, the items in double quotes
  (a backslash and a double quote inside an item written with a backslash before them), separated by `, ` inside square
  brackets: `["a", "b"]`, `[]`. It is meant for debugging; tests should not depend on it.
- **Typed values.** `FieldValue.Text` and `Items` are unchanged and never null. A typed accessor returns `false` for any cell of
  another type, for a list and for a text that is not valid, and `default(FieldValue).Type` is `Text`. A `mac` has no .NET
  accessor: its typed form is `Canonical`. `FieldValue` equality, its hash code and `ExtractRecord` equality compare texts and
  ignore the type. `FromText` and `FromItems` create cells of type `Text`; only an extraction creates a typed cell.
- **`ExtractRecord`.** Immutable. The integer indexer throws `ArgumentOutOfRangeException`; the name indexer throws
  `ArgumentNullException` for null and `KeyNotFoundException` for a name that is not a field. Names are compared ordinally
  and case-sensitively: the API offers no case-insensitive lookup. Field names are unique ignoring case, so a caller that
  wants case-insensitive keys lower-cases `FieldNames` once. Equality: the same names (ordinal, same order) and equal
  values. `ToString` is for debugging (`{NAME="value", LIST=["a"]}`).
- **`ExtractResult`.** `FieldNames` is always the declared field names (for a set, the joined columns of §3.11), also when
  the run failed; `Records` is empty exactly when the run failed or produced no record. The lists of a trace and of the drift
  signals are read-only; `Equals` of `ExtractTraceLine` and `ExtractTraceRule` compares their lists by reference.

### 8.4 Options and limits

```csharp
public sealed record TemplateLimits   // §7.1; all init-only with the documented defaults
{
    public static TemplateLimits Default { get; }
    public int MaxTemplateChars { get; init; }          // 262_144
    public int MaxFields { get; init; }                 // 512
    public int MaxStates { get; init; }                 // 64
    public int MaxRules { get; init; }                  // 4_096
    public int MaxRulesPerState { get; init; }          // 1_024
    public int MaxPatternChars { get; init; }           // 4_096; a literal of a rule, field or fragment
    public int MaxExpandedPatternChars { get; init; }   // 16_384; also the expansion of a fragment and of a field pattern with fragments
    public int MaxNameChars { get; init; }              // 64
}

public sealed record TemplateOptions
{
    public static TemplateOptions Default { get; }
    public TemplateLimits Limits { get; init; }
    public TimeSpan MatchTimeout { get; init; }         // 2 seconds
    public bool RequireScreens { get; init; }           // false: a rule without a screen is TX0311 when true
    public bool RejectBacktrackingRisk { get; init; }   // false: a rule that may backtrack catastrophically is TX0312 when true
}

public sealed record ExtractLimits
{
    public static ExtractLimits Default { get; }
    public int MaxInputChars { get; init; }             // 33_554_432
    public int MaxLineChars { get; init; }              // 65_536
    public int MaxRecords { get; init; }                // 100_000
}

public sealed record ExtractOptions
{
    public static ExtractOptions Default { get; }
    public ExtractLimits Limits { get; init; }
    public bool StrictTypes { get; init; }              // false: a text that is not valid for its type stays a text (§5.2)
    public ExtractTraceOptions? Trace { get; init; }    // null: no trace (§3.10)
    public ExtractDriftOptions? Drift { get; init; }    // null: no drift signals (§3.10)
}

public sealed record ExtractTraceOptions
{
    public static ExtractTraceOptions Default { get; }
    public int MaxLines { get; init; }                  // 10_000
}

public sealed record ExtractDriftOptions
{
    public static ExtractDriftOptions Default { get; }
    public int MaxEntries { get; init; }                // 100; applied to each list
}

public sealed record CatalogOptions
{
    public static CatalogOptions Default { get; }
    public int MaxCatalogChars { get; init; }           // 2_097_152
    public int MaxEntries { get; init; }                // 20_000
    public int MaxPatternChars { get; init; }           // 4_096
    public TimeSpan MatchTimeout { get; init; }         // 2 seconds
}
```

A value `<= 0` for any limit, or a timeout outside the range of §7.2 (not greater than zero, or greater than 2,147,483,646
milliseconds), makes the API method that receives the options throw `ArgumentOutOfRangeException` (naming the property)
before doing any work; so `Parse` never fails half way because the platform refused a timeout. `ExtractTraceOptions.MaxLines` and
`ExtractDriftOptions.MaxEntries` follow the same rule. Passing `null` options to the methods of this section means the defaults.
`StrictTypes`, `Trace` and `Drift` apply to one call, so one compiled template serves both modes.

**Strict admission.** `RequireScreens` builds the screen of every rule while the template is read, instead of the first time a
line is tested against it, and a rule that gets none is the error TX0311. `RejectBacktrackingRisk` runs the check behind
TX0604 on the expanded pattern of every rule and rejects what it finds (TX0312); it also fails closed and rejects a rule whose
pattern the check cannot examine in full, for example a Unicode property, a conditional group, a quantifier inside a look-around
or an atomic group, or a nesting or length beyond what the check reads (each fragment reference adds a group, so a long chain of
fragments reaches that depth). Neither option is a sandbox. The check is a heuristic over the shape of a pattern: for example it
does not catch a repetition with a greatest number around another repetition, or repetitions that follow each other outside a
repeated group. `MatchTimeout` is still what bounds a match. Nothing is built or analysed for an option that is not set.

### 8.5 Templates

Moved to [Public API: templates, template sets, catalog and exceptions](08b-templates-catalog-and-exceptions.md#85-templates).

### 8.6 Template sets

Moved to [Public API: templates, template sets, catalog and exceptions](08b-templates-catalog-and-exceptions.md#86-template-sets).

### 8.7 Catalog and library

Moved to [Public API: templates, template sets, catalog and exceptions](08b-templates-catalog-and-exceptions.md#87-catalog-and-library).

### 8.8 No importer API

Moved to [Public API: templates, template sets, catalog and exceptions](08b-templates-catalog-and-exceptions.md#88-no-importer-api).

### 8.9 Exceptions and cancellation

Moved to [Public API: templates, template sets, catalog and exceptions](08b-templates-catalog-and-exceptions.md#89-exceptions-and-cancellation).
