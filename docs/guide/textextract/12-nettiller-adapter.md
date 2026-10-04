# TextExtract — NetTiller adapter

## 12. Using TextExtract in NetTiller: the adapter, consumer templates and the bundle

Sections 1 to 11 and the [converter document](cli.md) specify the engine, the importer, the converter and the
conformance procedure. This section describes how the
repository puts them to use in NetTiller, its network-device automation product: the package that adapts the engine to the
NetTiller parser seam, the ways in which a consumer adds templates, the converted templates that the NetTiller vendor packages
ship as template packs, and the procedure that refreshes them. It is informative; nothing in sections 2 to 11 depends on it.
TextExtract is the only template engine of NetTiller. The registration verb, the
template packs and the behaviour of the parser in a host are specified in
[`nettiller/04b-parsing.md` section 4.4](../nettiller/04b-parsing.md#44-parsing-structured-output); this section summarizes them and links there.

### 12.1 The package and its place in the layering

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#121-the-package-and-its-place-in-the-layering).

### 12.2 Registration and options

```csharp
using GoldBull.NetTiller.Drivers.Cisco;
using GoldBull.NetTiller.Templates.TextExtract;

services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoDrivers())
    .UseTextExtractTemplates(
        static templates => templates.AddCiscoTemplates(),             // the template packs
        static options => options.TemplateDirectory = "my-templates"); // optional: consulted first
```

`UseTextExtractTemplates(configureTemplates, configure)` is an extension method on `INetTillerBuilder` (class
`NetTillerTextExtractBuilderExtensions`, namespace `GoldBull.NetTiller.Templates.TextExtract`, which the global usings of the
project import for the projects that reference it). The first callback is required and receives the `ITemplatesBuilder` that
takes the template packs (`static _ => { }` adds none). The optional second one receives a `TextExtractTemplateOptions`:

| Property | Default | Meaning |
|---|---|---|
| `TemplateDirectory` | `null` | A template directory (§12.5), consulted first. |
| `Providers` | empty | Providers of your own, consulted after the directory. |
| `MatchTimeout` | `null` (the engine's 2 s) | The regex timeout of §7.2 for the templates that the directory and the packs read. |
| `ValidateOnStart` | `false` | With `true` the start of the host reads the catalog of the directory and every template that it names, and fails with `OptionsValidationException` on a missing directory or catalog, an unreadable file or an error; the message names files, diagnostic codes and positions, never template text. It has no effect without a `TemplateDirectory`, does not check `Providers`, packs or files that no entry names, and needs a host that is started. |
| `Limits` | `ExtractLimits.Default` | The size limits of every extraction of the parser; an output over a limit is a `Failed` outcome that names `TX1002`, `TX1003` or `TX1004`. |
| `StrictTypes` | `false` | With `true` the first text that is not valid for the type of its field fails the parse (`TX1102`). |

A `null` `Limits`, a limit that is not positive, a `MatchTimeout` outside the range of §7.2 or a `null` entry of `Providers` is
an `InvalidOperationException` at the call. The parser records neither a trace nor drift signals: the constructor of
`TextExtractCliOutputParser` takes an `ExtractOptions` and throws `ArgumentException` when `Trace` or `Drift` is set.

A `TemplateDirectory` cannot be reloaded while the container runs. A host that has to reload creates a
`DirectoryTemplateProvider` itself, adds it to `Providers` instead of setting `TemplateDirectory`, calls `Reload()` on it before
the host starts (`ValidateOnStart` does not check a provider of your own) and again after the files changed (§12.4). In a
delivery pipeline, `textextract lint --catalog <directory>`
([converter §5](cli.md#5-the-lint-command)) checks every template file of a directory, also those that no
catalog entry uses and that neither `ValidateOnStart` nor `Reload()` reads. It fails for a file that does not read, for an
error of the catalog and for an entry that names a missing file; a file that no entry uses is a warning (`CAT001`) and does not
fail the run by itself.

The engine holds no template: a call that gives it no directory, provider or pack is valid, and every lookup is
then a missing template. A second call replaces the first as a whole (packs, sources and options). In a host with the default
drivers, `templates.AddDefaultTemplates()` adds the packs of eight of the nine vendor packages that embed templates, which offer
511 of the 549 templates of the bundle (§12.6); `AddHuaweiTemplates()` adds the others, those of
the [experimental package](../nettiller/07-driver-catalogue.md#74-experimental-drivers). The parameters, the
exceptions and the other rules of the verb are in
[`nettiller/04b-parsing.md`, template engines and template sources](../nettiller/04b-parsing.md#template-engines-and-template-sources).

**The parser of the container.** The verb registers TextExtract as a template engine under the format `textextract`, and the
`ICliOutputParser` of the container is a router of `NetTiller.Core` that sends each platform to the engine that claims it. A
parser chosen with `UseOutputParser<T>()` of `NetTiller.Core` wins over the router, in either order.

- TextExtract claims the platforms of the packs that it can read, and no other: a directory and providers do not say which
  platforms they serve.
- In a container with one engine, a platform that nobody claims goes to it, so a host with only a directory is served. With
  two or more engines such a platform is `TemplateNotFound`, also for a template that is asked for by name.
- When two engines claim one platform, a pack that was added by itself answers before one that a group verb added
  (`AddDefaultTemplates()` marks its packs with `TemplatePackGroups.Mark`), and two packs added by themselves on two engines
  stop the host from starting.
- A pack that has no variant in a format that the engine reads, for a platform that no pack it reads covers, is a start-up
  problem too.

The full rules are in [`nettiller/04b-parsing.md`, several engines](../nettiller/04b-parsing.md#several-engines-and-writing-an-engine).

No `IStructuredOutputParser` is registered. `NetTiller.Core` adapts the `ICliOutputParser` into its structured chain
(`StructuredOutputParserChain`) itself, so a command run with `ParseOutput` and the chain present the same rows of the same
template ([the structured chain](../nettiller/04b-parsing.md#the-structured-chain-and-comparisons)).

### 12.3 What the parser returns and how failures are reported

`TextExtractCliOutputParser.TryParse(platform, command, rawOutput, hostname, templateName, cancellationToken)` returns a
`ParseOutcome`: a `ParseStatus`, the records and an error text, and the `Failure`, `Warnings`, `Statistics` and `KeyFields`
that [`nettiller/04b-parsing.md`](../nettiller/04b-parsing.md#matching-platform-names-and-results) describes. The token is handed to the engine: a parse
that it stops throws `OperationCanceledException`. Nothing is thrown for a problem of a template, a catalog or a template
source, nor for a catalog match that times out. (A `TemplateDirectory` that does not exist is not such a problem: the provider of the
container cannot be created, so the first parse throws `DirectoryNotFoundException`, §12.4; with `ValidateOnStart` the start of
the host fails before that.) The statuses:

| Status | When |
|---|---|
| `Parsed` | The extraction succeeded and produced at least one record. |
| `Empty` | The extraction succeeded without a record and at least one rule of the first template of the set matched a line that holds more than white space. It is a success without records. |
| `TemplateNotFound` | No catalog entry matches the platform and the command, `templateName` names a template that no source knows, or the container has several engines and none claims the platform (§12.2). |
| `Failed` | A template of the entry is missing or cannot be built, or has errors; the extraction fails (`abort`, a limit, a timeout or strict types, §3.10); the extraction succeeds with no record and does not count as `Empty` (no line, no rule matched a line, or only blank lines matched); the template source is unusable (an unreadable file, a missing or invalid catalog); or matching the catalog timed out. |

**`Empty` and TX1010.** The engine reports TX1010 when no rule matched any line. A run whose rules matched blank lines only has
no TX1010, yet it is still a `Failed` parse here, because a match of a blank line says nothing about what the device printed.
**Known limit of `Empty`:** one matched non-blank line of the first template is enough. A template without an `abort` rule (122
of the 549 shipped ones) can therefore read an unexpected reply that matches one of its rules as a success with no records;
how often real error replies do that has not been measured.

- **Lookup.** The platform is looked up as it is given and the command as the caller trimmed it, by the matching rules of the
  catalog (§8.7). A `templateName` that is not blank skips the catalog: the named template runs as a set of one template.
- **Records.** One `ParsedRecord` per record of the result. The key of an entry is the field name in lower case with the
  invariant culture (the shipped templates declare their fields in upper case, [converter §3.3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#33-converting-a-template), and the records of NetTiller have always had
  lower-case keys). A scalar field goes to `ParsedRecord.Values`, a `collect` field to `ParsedRecord.ListValues`. The kind is
  a property of the value and not of the column: a joined set (§3.11) that has a list in one row and the empty text in another
  puts each in the dictionary that matches its kind.
- **Typed values.** A scalar field that a template of format version 2 or 3 declares with a type (§5) also has an entry in
  `ParsedRecord.TypedValues`, under the same key as in `Values`, in every record: a `ParsedValue` that holds the number (`int`),
  the unsigned number (`uint` and `bytes`), the flag (`bool`) or the canonical text (`ipv4`, `ipv6`, `mac`, `duration`,
  `decimal`, `cidr4` and `cidr6`) of
  §5.1, or `ParsedValue.Absent` when the cell is empty or its text is not valid for the type (§5.2). `Values` keeps the
  captured text in every case. The type of a column of a joined set (§3.11) is the type in the first template of the set that has
  a field of that name (ignoring case); a `collect` field has no typed value; a set of templates of format version 1, and a
  template of a later version without a typed field, give records without typed values. The parser extracts in the default
  mode (§5.2), so the warning TX1101 is not part of the outcome. The shipped templates are in format version 1 and declare no
  type; typed values come from the templates of a consumer (§12.5) and from the suggester (§12.9). How the structured chain
  writes them as JSON, and where they stop, is in [`nettiller/04b-parsing.md` section 4.4](../nettiller/04b-parsing.md#44-parsing-structured-output).
- **A typed column can come and go.** The document of the structured chain has no property for a typed column in a row whose
  cell is empty or not valid for the type, so a property can appear and disappear from row to row and from one read to the
  next. `StructuredDiff` reports it as added or removed (an absent member is unequal to a present one, a JSON `null`
  included), and in a list compared by key a row that lacks a key component is unkeyed and pairs by position
  ([the structured chain and comparisons](../nettiller/04b-parsing.md#the-structured-chain-and-comparisons)).
- **One platform per call.** The platform is looked up as it is written (the whole text must match the platform pattern
  of an entry); the parser knows nothing of fallbacks. The platforms a device type falls back to (`cisco_xe` and
  `cisco_ioswlc` to `cisco_ios`, `huawei_vrpv8` to `huawei_vrp`) are data of the NetTiller driver, and the session, the
  structured chain, the workflow steps and the activities ask the parser for them one after the other
  ([matching, platform names and results](../nettiller/04b-parsing.md#matching-platform-names-and-results)).
- **Error text.** The `Error` text of a failure is fixed wording, template names, diagnostic codes with their names and, for
  a problem in a template or a catalog, a line and a column. It never contains a line of the device output: the messages of
  the diagnostics are not forwarded, because some of them quote the text that was being matched.
- **No hostname filter.** The `hostname` argument is accepted and not used. The catalog format has no hostname column (§8.7,
  and the importer refuses a hostname filter, TX3103).
- **Concurrency.** The parser holds only the provider and the compiled templates are immutable, so one instance is shared by
  every session.

### 12.4 Template providers

`ITextExtractTemplateProvider` has two members, both in terms of engine types: `LibraryLookup? Find(string platform, string
command)`, which returns `null` when the provider has no entry for the pair and otherwise the lookup of §8.7 (which can be a
failed one), and `TemplateParseResult GetTemplate(string name)`. An implementation must be safe for concurrent calls. A source
that cannot be used (an unreadable file, a catalog with errors) is reported by throwing `IOException`,
`UnauthorizedAccessException` or `InvalidOperationException`, which the parser turns into a `Failed` outcome (§12.3).

| Provider | Source | Behaviour |
|---|---|---|
| `LibraryTemplateProvider` | An engine `TemplateLibrary` (§8.7). | Wraps the library; this is how templates come from memory, a database or a resource of your own. |
| `DirectoryTemplateProvider` | A directory with `index.textextract-catalog` and one `<name>.textextract` file per template, UTF-8. | At the first lookup it reads the catalog and the text of every template that the catalog names, parses each template when it is first needed, and keeps what it read; a file that no entry names is read when it is asked for by name. A catalog that is missing or has errors fails every lookup and is not cached, so the next lookup reads a repaired file. A directory that does not exist fails the constructor with `DirectoryNotFoundException`. `Reload()` reads and validates the catalog and every named template and then replaces what the provider holds in one step; on a problem it throws `InvalidOperationException` and keeps the old collection. It does not watch the files. |
| `CompositeTemplateProvider` | Several providers, asked in order. | `Find`: the first provider that returns a lookup decides, also when that lookup failed; a provider that returns `null` lets the next one be asked. `GetTemplate`: the first provider that knows the name decides, whether or not its template parsed. |

**Template packs as sources.** The adapter reads every template pack that has a variant in the format `textextract` through a
provider of its own, which is not public. A pack answers a lookup by platform and command only for a platform that it
declares and that some registered device type lists. That test is a predicate over the public `DeviceDriverRegistry` of the
container and `DeviceDriver.GetTemplatePlatforms`: the pack provider asks it at lookup time, and the platforms of a registry
are collected once for each registry instance, so removing a driver stops the packs of its platform. A template that is asked
for by name is answered by any pack that holds it. How a pack is read is in
[`nettiller/04b-parsing.md`, template packs](../nettiller/04b-parsing.md#template-packs).

**Composition order.** The sources are asked in this order: the `TemplateDirectory`; the `Providers` of the options, in the
order in which they were added; the providers that were added with `AddTemplateProvider` (§12.5), in the order in which they
were added; then the template packs, in the order in which they were added. A single source is used as it is, without a
composite. With no source at all the provider is a library over an empty catalog: it has no entry, and no template name is
known to it.

**A broken override stays visible.** The provider that has an entry for a pair decides, even when its templates are missing or
have errors. If a consumer's catalog takes over a command that a pack also knows and the consumer's template is broken, the
outcome is `Failed`, naming the problem; the parser does not fall back to the template of the pack, because that would hide the
mistake and return records of a different template. Only a provider with no entry for the pair lets the next one answer.

### 12.5 Adding templates as a consumer

There are six ways, from the simplest to the most independent.

**A directory of templates.** Write a catalog (the format of §8.7) and one template file per name in the syntax of §2, in one
directory, and set `TemplateDirectory`. The layout:

```text
my-templates/
  index.textextract-catalog
  acme_module.textextract
```

`index.textextract-catalog`:

```text
catalog 1

entry `cisco_ios` `sh(ow)? module` uses acme_module
```

`acme_module.textextract`:

```textextract
textextract 1

field SLOT  `\d+`
field MODEL `\S+`

at-end discard

state Start
  match `Switch\s+Ports`
  match `\s*{{SLOT}}\s+\d+\s+{{MODEL}}\s+` then emit
```

With `options.TemplateDirectory = "my-templates"` (the second callback of `UseTextExtractTemplates`), the command
`show module` (or `sh module`) of the platform `cisco_ios` is parsed by `acme_module`, and this output:

```text
Switch  Ports    Model                Serial No.
------  -----   ---------             -----------
 1       28     C9200L-24T-4G-E       3YEEQEY2MND
 2       28     C9200L-24T-4G-E       CBC7DQFNB7F
```

gives two records, with the keys in lower case as §12.3 says:

```text
{"slot": "1", "model": "C9200L-24T-4G-E"}
{"slot": "2", "model": "C9200L-24T-4G-E"}
```

The entry above takes over a pair that the Cisco IOS pack also knows, because the directory is consulted first (§12.4). An
entry for a platform or a command that no pack has adds the command instead. Entries of one catalog follow §8.7: file order,
the first match wins; several names after `uses` form a template set (§3.11).

**An in-memory source.** Parse a catalog, give an engine `TemplateLibrary` a function from a template name to its text (or
`null`), and add a `LibraryTemplateProvider` over it. The library reads lazily, caches, and is safe for concurrent use, so one
provider serves every session:

```csharp
CatalogParseResult parsed = TemplateCatalog.Parse(catalogText);
TemplateLibrary library = new(
    parsed.Catalog ?? throw new InvalidOperationException("The catalog has errors."),
    name => templates.GetValueOrDefault(name));

services.AddNetTiller("NetTiller")
    .UseTextExtractTemplates(
        static _ => { },
        options => options.Providers.Add(new LibraryTemplateProvider(library)));
```

**From a plugin or another package.** `AddTemplateProvider(provider)` and `AddTemplateProvider<T>()` (extension methods of
`INetTillerBuilder` in `NetTillerTextExtractBuilderExtensions`) add a provider to the sources of `UseTextExtractTemplates`
without replacing them, so that a plugin, or several, and the host can each contribute templates (a second call of
`UseTextExtractTemplates` replaces the first, so it cannot do this). The providers are asked after the directory and the
`Providers` of the host and before the packs, in the order in which they were added, whatever the order of the calls. A
provider that is added through the default builder is asked in every credential domain; one that is added through a builder
with a service key is asked in that domain only, and that domain then gets its own parser, registered with the key. The same
instance, or the same type, added again to a domain is asked once; two instances of one type are two providers. The verb
requires the engine: without `UseTextExtractTemplates` for the container the host does not start, and resolving a provider
throws an `InvalidOperationException` that has a fixed message. The behaviour and the rules for plugins are in
[`nettiller/04b-parsing.md`, template engines and template sources](../nettiller/04b-parsing.md#template-engines-and-template-sources).

```csharp
services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoDrivers())
    .UseTextExtractTemplates(static templates => templates.AddCiscoTemplates())
    .AddTemplateProvider(new LibraryTemplateProvider(library));
```

**A template pack.** A package that ships templates offers them as a `TemplatePack`: an id, the platforms, and one
`TemplateVariant` for each content format over an `ITemplateSource` (`EmbeddedTemplateSource` reads the resources that an
assembly embeds). The source of a variant of the format `textextract` holds `index.textextract-catalog` and one
`<name>.textextract` file per template at its root, like a template directory. A package normally wraps the pack in verbs on
`ITemplatesBuilder`, as the vendor packages do; a host adds it in the first callback:

```csharp
TemplatePack pack = new(
    "contoso-templates",
    ["cisco_ios"],
    [new TemplateVariant("textextract", 1, new EmbeddedTemplateSource(typeof(ContosoTemplatePacks).Assembly, "templates/"))]);

services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseTextExtractTemplates(templates => templates.AddPack("Contoso.NetTiller.Templates", pack));
```

The `cisco_ios` driver is there because a pack serves a platform only while a registered device type lists it (§12.4). The
types and the rules of reading are in [`nettiller/04b-parsing.md`, template packs](../nettiller/04b-parsing.md#template-packs).

**Changing a shipped template.** `UpdateTemplate` replaces, and `RemoveTemplate` hides, a single template that a pack on the
scope holds; the vendor packages offer them as `Update<Vendor>Template(name, content)` and `Remove<Vendor>Template(name)`
(for Cisco one pair per platform, such as `UpdateCiscoIosTemplate`). The calls reach the templates of the packs only, not
those of a directory or a provider. An update of a template that no pack holds, and an update whose content has errors, are
start-up problems and change nothing. See [`nettiller/04b-parsing.md`, changing single templates](../nettiller/04b-parsing.md#changing-single-templates).

**Its own engine.** A consumer that does not want TextExtract implements the NetTiller parser seam instead. It registers an
`ICliOutputParser` with `UseOutputParser<T>()`, which replaces any other parser of the container, or adds an
`IStructuredOutputParser` to the structured chain with `AddStructuredOutputParser<T>()`; both are extension methods of
`NetTiller.Core`, which needs neither the adapter nor a template pack. An engine of its own format that reads template packs
registers beside TextExtract ([`nettiller/04b-parsing.md`, writing an engine](../nettiller/04b-parsing.md#several-engines-and-writing-an-engine)).

### 12.6 The bundle

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#126-the-bundle).

### 12.7 Refreshing the bundle

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#127-refreshing-the-bundle).

### 12.8 Tests and gates

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#128-tests-and-gates).

### 12.9 Suggesting a template from a sample

`TemplateSuggester` (in `NetTiller.Templates.TextExtract`, namespace `GoldBull.NetTiller.Templates.TextExtract`) writes a starting
template from one or more recorded outputs of a command, by fixed rules and for a person to review. It is a static function of the
samples and the options, with no input or output and no state:

```csharp
public static class TemplateSuggester
{
    public static TemplateSuggestion Suggest(string sample, TemplateSuggestionOptions? options = null);
    public static TemplateSuggestion Suggest(IReadOnlyList<string> samples, TemplateSuggestionOptions? options = null);   // 1 to 16
}

public sealed record TemplateSuggestion
{
    public required string Source { get; init; }                           // the text of the template
    public TextExtractTemplate? Template { get; init; }                    // Source as the engine read it; null when it refused it
    public required IReadOnlyList<Diagnostic> Diagnostics { get; init; }   // reading, then the linter (§6.6), then the extraction of each sample
    public bool ExtractsSample { get; init; }                              // every sample gives its records, value by value (below)
}

public sealed record TemplateSuggestionOptions
{
    public const int DEFAULT_MAX_SAMPLE_CHARS = 262_144;
    public bool InferTypes { get; init; } = true;                          // true: format version 2 with `as TYPE`; false: format version 1
    public int MaxSampleChars { get; init; } = DEFAULT_MAX_SAMPLE_CHARS;   // a longer sample is an ArgumentException
}
```

With `InferTypes` the suggestion is a template of format version 2 whose columns carry the type that every non-empty value of the
sample supports (§5.1; the engine itself judges the values), and without it a template of format version 1 with text columns
only. `ExtractsSample` is true only when each sample yields at least one record, one for each row, block or line of the shape
found, compared value by value, and no line of a table that would be lost or may be data stands in the way; a line above the
header that looks like data, or a borrowed header that may be data, makes it false. It is not proof: text after the last row
of a table, for one, is not judged. The shapes it looks for (a table, read by its words or by fixed column positions, key and
value lines, or one record per non-blank line), the check it makes on its own text and its limits are described, with an example,
in
[`nettiller/04b-parsing.md`, suggesting a template](../nettiller/04b-parsing.md#suggesting-a-template-from-a-sample-templatesuggester).
