# TextExtract — Public API

## 8. Public API

### 8.1 Packaging and constraints

- Project `src/foundation/TextExtract`, package and assembly `GoldBull.TextExtract`, root namespace `GoldBull.TextExtract`.
  A foundation project: **no package references and no project references**. All public types live in the project's root
  folder, hence in the root namespace. The assembly holds the template engine, the catalog and the library, and nothing
  that reads the legacy template format: the importer for that format is internal to the converter application ([converter §3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#3-the-importer)), so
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

```csharp
public sealed class FieldDefinition
{
    public string Name { get; }
    public string Pattern { get; }                      // without the surrounding capture; fragment references expanded
    public bool IsCarry { get; }
    public bool IsBackfill { get; }
    public bool IsCollect { get; }
    public bool IsRequired { get; }
    public bool IsKey { get; }
    public string? Placeholder { get; }                 // null unless a placeholder was declared
    public FieldType Type { get; }                      // Text unless the field declares `as TYPE`
    public string? Default { get; }                     // the text of `default` (version 3), null when not declared
}

public sealed record ColumnDefinition(
    string Name, FieldType Type, bool IsList, bool IsKey, bool IsRequired, int TemplateIndex);

public enum AtEndBehavior { Emit, Discard }

public interface IExtractor
{
    IReadOnlyList<string> FieldNames { get; }
    ExtractResult Extract(string text, ExtractOptions? options = null, CancellationToken cancellationToken = default);
    ExtractResult Extract(ReadOnlySpan<char> text, ExtractOptions? options = null, CancellationToken cancellationToken = default);
    ExtractResult Extract(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default);
    Task<ExtractResult> ExtractAsync(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default);
}

public sealed class TemplateParseResult
{
    public bool Succeeded { get; }                      // no Error diagnostic
    public TextExtractTemplate? Template { get; }       // null when !Succeeded
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}

public sealed class TemplateException : Exception        // thrown by ParseOrThrow
{
    public TemplateException();                                              // empty Diagnostics
    public TemplateException(string message);                                // empty Diagnostics
    public TemplateException(string message, Exception innerException);      // empty Diagnostics
    public TemplateException(IReadOnlyList<Diagnostic> diagnostics);         // message = first error's ToString()
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}

public sealed class TextExtractTemplate : IExtractor
{
    public static TemplateParseResult Parse(string source, TemplateOptions? options = null);
    public static TextExtractTemplate ParseOrThrow(string source, TemplateOptions? options = null);

    public IReadOnlyList<FieldDefinition> Fields { get; }
    public IReadOnlyList<string> FieldNames { get; }        // declaration order
    public IReadOnlyList<ColumnDefinition> Columns { get; } // one for each field, TemplateIndex 0
    public void Prepare(CancellationToken cancellationToken = default);   // build every screen now
    public IReadOnlyList<string> KeyFieldNames { get; }     // declaration order
    public IReadOnlyList<string> StateNames { get; }        // declaration order; first = initial
    public AtEndBehavior AtEnd { get; }
    public int RuleCount { get; }
    public int BacktrackingRuleCount { get; }               // rules reported with TX0310 when the template was read; fixed
    public int FormatVersion { get; }                       // 1, 2 or 3: the version named by the header
    public int ExampleCount { get; }                        // the number of examples; 0 for a template of version 1
    public IReadOnlyList<Diagnostic> CheckExamples(ExtractOptions? options = null, CancellationToken cancellationToken = default);   // §2.5.5

    public ExtractResult Extract(string text, ExtractOptions? options = null, CancellationToken cancellationToken = default);
    public ExtractResult Extract(ReadOnlySpan<char> text, ExtractOptions? options = null, CancellationToken cancellationToken = default);
    public ExtractResult Extract(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default);
    public Task<ExtractResult> ExtractAsync(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default);
}
```

Contracts:

- **`Parse`** never throws for template problems: it returns every diagnostic found (§6.2). `Succeeded` is true exactly when
  there is no error; then `Template` is non-null and the diagnostics are warnings/infos only. It throws
  `ArgumentNullException` for a null `source` and `ArgumentOutOfRangeException` for invalid options.
  A template is read from a string only: `Parse` and `ParseOrThrow` take the text and the options, and there is no
  overload for a `TextReader`. `Parse` never runs an example (§2.5.5).
- **`ParseOrThrow`** returns the template or throws `TemplateException` carrying all diagnostics (its message is the first
  error's `ToString()`).
- **`CheckExamples`** is pure: it reads no file, runs each example's input through the template with the given options (the
  defaults when `null`), and returns the diagnostics of §6.3, one at most per example, in the order of the examples. It does not
  throw for a failing example. It throws `ArgumentOutOfRangeException` for invalid options and `OperationCanceledException` on
  cancellation (§8.9). `FormatVersion` of a template read from a text is the version named by the header that was in force.
- **`TemplateLinter.Lint`** (§6.6) is the static, pure companion of `CheckExamples` for a template that was read: it returns the
  findings TX0601 to TX0609 together with the TX1110 to TX1112 of the examples, ordered by line, then column, then code. It throws
  `ArgumentNullException` for a null template and `OperationCanceledException` on cancellation (§8.9).
- **`TemplateException`**: the three standard exception constructors exist because the repository's analyzers require them;
  they leave `Diagnostics` empty. The diagnostics constructor throws `ArgumentNullException` for null and
  `ArgumentException` when the list holds no error.
- **`Extract(string|span|TextReader)`** implements §3 on the text. It does not throw for problems with the data or the template
  (abort, limits, timeouts all produce a failed `ExtractResult`, §3.10). It throws `ArgumentNullException` (null text or
  reader), `ArgumentOutOfRangeException` (invalid options) and `OperationCanceledException`. (A literal `null` argument is
  ambiguous between the string and `TextReader` overloads in C#; callers and tests cast.)
- **`ExtractAsync(TextReader)`** is `Extract(TextReader)` reading with `ReadAsync(Memory<char>, CancellationToken)`, or, for a
  reader that is read line by line (§3.2), `ReadLineAsync(CancellationToken)`, and `ConfigureAwait(false)`. The token is handed
  to either. The matching work is synchronous. The task is canceled (it completes with `OperationCanceledException`) when the
  token is observed cancelled; it never yields a partial result.
- The reader overloads read the reader to its end or until reading stops (`stop`, `finish`, a failure); they do not dispose
  the reader.
- **`Columns`** describes the records, one entry for each field in the order of `FieldNames`: its name, type, whether it is a
  list (`collect`), a key and required, and `TemplateIndex`. It is a member of `TextExtractTemplate` and of `TemplateSet`, not of
  `IExtractor`.
- **`Prepare`** builds every screen of the template (§4.3) now, so that no later extraction pays for it. It changes no result.
  It is idempotent in effect and safe from several threads, also while the template extracts; threads that need the same screen
  at once may each build it, and one build is kept. The token is checked before each rule, also one whose screen is built, so a
  later call with a cancelled token still throws `OperationCanceledException`, and a template without rules returns even then.
  A rule for which no screen can be built stays without one.

### 8.6 Template sets

```csharp
public sealed class TemplateSetResult
{
    public bool Succeeded { get; }
    public TemplateSet? Set { get; }
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}

public sealed class TemplateSet : IExtractor
{
    public static TemplateSetResult Create(
        string name,
        IReadOnlyList<TextExtractTemplate> templates,
        IReadOnlyList<string>? templateNames = null);   // used as Diagnostic.Source; same length as templates

    public string Name { get; }
    public IReadOnlyList<TextExtractTemplate> Templates { get; }
    public IReadOnlyList<string> FieldNames { get; }    // the joined columns of §3.11
    public IReadOnlyList<ColumnDefinition> Columns { get; }
    public void Prepare(CancellationToken cancellationToken = default);   // every screen of every template
    // Extract overloads: §3.11.
}
```

`Create` applies the validation of §3.11 (TX2001 to TX2004) and returns the diagnostics; it throws `ArgumentNullException`
for a null `name` or `templates`, and `ArgumentException` for an empty or blank `name`, a null template, a null, empty or
blank element of `templateNames`, or a `templateNames` list whose length differs from that of `templates`. An empty `templates` list is TX2001, not an exception. A `null` `templateNames` makes
an *unnamed* set: `Source` is null on every diagnostic, and a message that names a template calls it `#1`, `#2`, ... by its
position in the list, counted from 1. A set of one template needs no key and reports none of TX2002 to TX2004.
`Create` copies the two lists it is given: a change that the caller makes to them afterwards does not change the set.

- **Columns and `Prepare`.** A column of a set is described by the first template that has its name, compared ignoring case,
  which is the template whose field fills it; `TemplateIndex` is the position of that template. `IsRequired` is that template's
  option and applies to its records only. A row without a partner in a later template holds the empty text in that template's
  columns, even in a column that is a list or has a type. `Prepare` of a set does for each template what `Prepare` of a template
  does (§8.5).
- **Strings and spans.** `Extract(string)` and `Extract(ReadOnlySpan<char>)` run every template on the same text, in order,
  and join the results (§3.11). A span is copied to a string once for all templates.
- **Readers.** A set of two or more templates cannot read a `TextReader` twice, so `Extract(TextReader)` and
  `ExtractAsync(TextReader)` first read it, in chunks as a single template does (§3.2, §7.3), counting the length of each line
  plus one, and keep the lines in one buffer in which every line is followed by LF, so that the lines the templates see are
  exactly the lines read, empty ones included. Reading stops at the first line over a limit (the rest of the reader is not
  read). Over `MaxInputChars` the set fails with TX1002 whose `Line` is the number of that line and whose `Source` is null; no
  template has run, so all statistics are zero. Over `MaxLineChars` the templates run over the lines before it and the first one
  that reaches it fails with TX1003. For a reader that is read line by line (§3.2) the lines that `ReadLine` returns are taken to
  hold no line terminator (the standard readers never return one); a custom reader that returns text with an embedded terminator
  is outside the contract: a set of one template examines that text as one line, a set of several templates, which joins the
  lines it read with LF, as several. Otherwise every template runs over the buffer. A set of one template does not buffer: it
  streams the reader and behaves exactly like that template, TX1002 and statistics included. The reader is not disposed. Memory
  for a set of several templates over a reader is therefore `O(input)`.
- **Failure and diagnostics.** A failed template fails the set (a failure of `StrictTypes`, TX1102, included); the templates after it do not
  run. `Diagnostics` then hold, in template order, the diagnostics of every template that ran (the TX1101 and TX1010 warnings of
  earlier templates included, each with its `Source`), ending with the error of the failing one; `Records` is empty.
  `Statistics` are the sums over the templates that ran, the failing one included. On success the diagnostics are the
  run-time warnings (TX1101 and TX1010) of the templates, in template order, with their `Source`.
- **Cancellation** is observed while the reader is read and by each template (§8.9).

### 8.7 Catalog and library

The **catalog** is a small text file in the same lexical family as templates (§2.3, with `.` also a word character):

```ebnf
catalog-file  = { line } ;                                   (* lines as in §2.4 *)
directive     = catalog-header | entry ;
catalog-header = "catalog" , ws , "1" ;                      (* must be the first directive *)
entry         = "entry" , [ ws ] , pattern , [ ws ] , pattern ,
                [ ws ] , "uses" , ws , template-name , { [ ws ] , "," , [ ws ] , template-name } ;
template-name = ( letter | digit | "_" ) , { letter | digit | "_" | "-" | "." } ;
```

The version of the header is that of the catalog language, counted apart from the version of templates; a catalog is read
and refused for its version as §2.8 says (TX2010, TX2011).

An entry is ``entry `PLATFORM` `COMMAND` uses NAME[, NAME ...]``. Example:

```text
catalog 1
entry `cisco_ios` `sh(o(w)?)? mod(u(l(e)?)?)?` uses cisco_ios_show_module, cisco_ios_show_module_status
entry `(hp|aruba)_procurve` `show arp` uses hp_procurve_show_arp
```

Matching rules, which are normative:

1. Entries are tried **in file order; the first entry that matches wins.**
2. **Platform** pattern: matches when it matches the **whole** platform string (`\A(?:pattern)\z`).
3. **Command** pattern: matches when it matches **from the start** of the command string; characters after the match are
   ignored unless the pattern ends in `$` (`\A(?:pattern)`). So `show version` matches `show version brief`.
4. Both are case-sensitive; neither side is trimmed or normalized (callers trim the command first).
5. Both are built with `ExplicitCapture | CultureInvariant` and the catalog timeout, with the ordinary (backtracking)
   engine only: the patterns and the strings they are matched against are short, a catalog is trusted text, and building a
   non-backtracking regex costs about 1 ms, i.e. about 2 seconds for the 1,940 patterns of the index of the whole collection (the nine catalogs of the bundle have 1,088 in all) against about
   20 milliseconds for ordinary regexes. A pattern is
   checked like a rule literal: it must build on its own (TX2013), which is also what keeps an unbalanced pattern from
   escaping the wrapper. A pattern may define named groups and refer to them (`(?<q>a)\k<q>`); there is no counterpart of
   TX0304 for a catalog. A timeout propagates as `RegexMatchTimeoutException`.
6. An entry lists one or more templates (at most 16, TX2012); several templates form a template set (§3.11) in the
   order written. A name may be repeated, within an entry or across entries; the catalog keeps every occurrence.
7. A template name is a word that starts with a letter, a digit or `_` and continues with those and `-` and `.`, at most 128
   characters. A character outside the alphabet of words is the lexical error TX0004; a word that does not start as required
   (`-x`, `.hidden`, `..`) or is longer than 128 characters is TX2012.

```csharp
public sealed class CatalogEntry
{
    public int Position { get; }                        // 0-based index in file order
    public int Line { get; }                            // source line
    public string PlatformPattern { get; }
    public string CommandPattern { get; }
    public IReadOnlyList<string> TemplateNames { get; }
    public bool IsMatch(string platform, string command);
}

public sealed class CatalogParseResult
{
    public bool Succeeded { get; }
    public TemplateCatalog? Catalog { get; }
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}

public sealed class TemplateCatalog
{
    public static CatalogParseResult Parse(string source, CatalogOptions? options = null);
    public IReadOnlyList<CatalogEntry> Entries { get; }
    public CatalogEntry? Find(string platform, string command);   // first matching entry, or null
}

public sealed class LibraryLookup
{
    public bool Succeeded { get; }                      // the set was built
    public CatalogEntry Entry { get; }
    public TemplateSet? Set { get; }                    // null when !Succeeded
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}

public sealed class TemplateLibrary
{
    public TemplateLibrary(TemplateCatalog catalog, Func<string, string?> templateSource, TemplateOptions? options = null);
    public TemplateCatalog Catalog { get; }
    public LibraryLookup? Find(string platform, string command);  // null: no entry matches
    public TemplateParseResult GetTemplate(string name);
}
```

Contracts of the catalog:

- `Parse` never throws for catalog problems (diagnostics, §6.4); it throws `ArgumentNullException` for a null `source`.
  `Catalog` is null when `Succeeded` is false.
- `IsMatch` and `Find` throw `ArgumentNullException` for null arguments. A regex timeout propagates as
  `RegexMatchTimeoutException` and ends `Find` at that entry; the entries seen so far are not returned. `Find` examines at
  most `MaxEntries` entries and takes no cancellation token (§7.5).

`TemplateLibrary` contracts:

- **Source.** The template source maps a template name (no extension) to its text, or `null`. A name outside the
  template-name syntax of the catalog (§8.7, at most 128 characters) is answered with TX2014 and the source is **not called**
  with it (a source that maps names to files is thus never handed a path separator, a colon or a name made of dots).
- **Lazy, cached.** Templates are read **lazily on first use**, and the result of reading a name, the template or its
  diagnostics, is **cached by name, failures included**; sets are cached per entry. A name outside the syntax is not cached
  (it has no key worth keeping). The set of an entry is cached by the position of the entry in the catalog, a failed
  lookup included: asking again for the entry gives the same diagnostics, and the same set when one was built, without
  calling the source again. There is no eviction; a new library refreshes everything.
- **Find.** `Find` returns `null` if the catalog has no matching entry; otherwise it loads the entry's templates (a `null` from
  the source is TX2014; a template with errors is TX2015 followed by that template's own diagnostics with `Source` = the
  name) and builds the set (TX2002 to TX2004). A lookup with errors still returns a `LibraryLookup` (with `Succeeded` false)
  so callers can report why. It loads every template name of the entry in the order written, also after an earlier name
  failed, so that a lookup reports the problems of all of them. `LibraryLookup.Diagnostics` follow §6.4 (the diagnostics
  of the templates that parsed are included, also on success). The set's `Name` is the entry's template names joined with
  `:`. `Find` throws `ArgumentNullException` for a null platform or command.
- **GetTemplate.** `GetTemplate(name)` returns the cached or freshly read `TemplateParseResult`: the template's own diagnostics,
  each with `Source` = the name (a template that does not parse gives no TX2015 here, that code belongs to a lookup). For a
  name the source lacks, or a name outside the syntax (the empty name included), it returns a failed result (`Template`
  null) whose only diagnostic is TX2014 at 0:0 with `Source` = the name; a lookup stamps the line of its entry instead, which
  is why the cached parse result carries no such line. It throws `ArgumentNullException` for a null name; an empty name is
  not an exception, it is outside the syntax (E.LIBRARY-3).
- **Concurrency and re-entrancy.** All members are safe for concurrent use. The source is called while the library holds no
  lock, so it may call back into the library (even for the same name). Two threads that ask for the same uncached name at the
  same moment may both call the source; the first result published is the one kept, and every caller returns that one. In
  a sequence of calls the source is called at most once per name, unless it threw (E.LIBRARY-3, E.LIBRARY-4).
- **Exceptions.** An exception thrown by the source propagates to the caller and caches nothing (the next call asks the
  source again, E.LIBRARY-4). The constructor throws `ArgumentNullException` for a null catalog or source.
  It then validates the options as `Parse` does (§8.4) and throws `ArgumentOutOfRangeException`, naming the property, for a
  limit that is not positive or a timeout outside the range of §7.2; a `null` `options` means the defaults.

### 8.8 No importer API

The package has no importer API. The importer that converts the legacy template format and its index file into
TextExtract text is internal to the converter application (`Apps.Cli.TextExtract`); none of its types, options or
diagnostic codes is public, and `GoldBull.TextExtract` neither contains nor references them. The entry points that the
application itself uses are described in the converter document ([converter §2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#2-the-importers-entry-points)). A host that needs to convert one legacy template of its own runs
`import <template.textfsm> <output.textextract>` ([converter §6](cli.md#6-the-import-command)): it writes no
third-party notice, keeps the file's own comments, and the licence duties of that file stay with its user. The `convert` command
([converter §4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#4-the-converter-application-and-the-bundle)) is for a published template collection
only, whose licence notice it keeps.

### 8.9 Exceptions and cancellation

| Situation | Behaviour |
|---|---|
| Null argument | `ArgumentNullException` (checked first). |
| Option value out of range | `ArgumentOutOfRangeException` naming the property, before any work. |
| Invalid combination of arguments (a null or blank element, lists of different length, a blank set name) | `ArgumentException` naming the parameter or property, before any work. |
| `ParseOrThrow` on an invalid template | `TemplateException`. |
| Cancellation | `OperationCanceledException`, thrown when the token is observed cancelled. The token is observed before the first line is examined and after every 64th line read (lines 64, 128, ...), in a template set also while a reader is buffered; a cancellation requested while line *k* is being read is reported at the next check, after line *m*, where *m* is the smallest multiple of 64 that is at least *k* (an extraction that ends sooner completes normally). `ExtractAsync` also hands the token to `ReadAsync` or `ReadLineAsync`, which may observe it sooner. No partial result. For `ExtractAsync` the returned task completes as canceled. A test cancels from inside a custom reader and expects the exception by that point. |
| Template or data problems during `Extract` | Never an exception: a failed `ExtractResult`. |
| Regex timeout during catalog matching | `RegexMatchTimeoutException`. |
| Exception thrown by a library's template source | Propagates; not cached. |
| Unexpected internal failure | Not caught; the engine must not swallow exceptions (the one exception to this is the `NotSupportedException` of §8.1). |
