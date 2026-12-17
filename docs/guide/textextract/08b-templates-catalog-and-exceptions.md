# TextExtract — Public API: templates, template sets, catalog and exceptions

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
application itself uses are described in the converter document (converter §2, `docs/dev/textextract/converter-spec.md`). A host that needs to convert one legacy template of its own runs
`import <template.textfsm> <output.textextract>` ([converter §6](cli.md#6-the-import-command)): it writes no
third-party notice, keeps the file's own comments, and the licence duties of that file stay with its user. The `convert` command
(converter §4, `docs/dev/textextract/converter-spec.md`) is for a published template collection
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
