# NetTiller — Parsing and detection

### 4.4 Parsing structured output

Two seams turn raw output into structured data, and they are independent of each other:

| Seam | Contract | Used by | Result |
|---|---|---|---|
| `ICliOutputParser` | `TryParse(platform, command, rawOutput, hostname?, templateName?, cancellationToken)` returns a `ParseOutcome` of status `Parsed`, `Empty`, `TemplateNotFound` or `Failed` | `CommandOptions.ParseOutput` (sessions and the client) and the workflow command steps | flat `ParsedRecord`s: scalar values and list values per column, and, for a column that a template of format version 2 or 3 types, a typed value beside the text (**Typed values**, below) |
| `IStructuredOutputParser` | `TryParse(platform, command, rawOutput, hostname?, templateName?, ct)` returns a `StructuredParseOutcome` | `StructuredOutputParserChain`, which a consumer of structured output resolves from the container | one `JsonNode` document |

`SendCommandAsync` and `DeviceSession.SendCommandAsync` call only `ICliOutputParser`. Nothing in the client or a session
calls the chain: it is the entry point for consumers that want documents (state getters, compliance checks, the
comparison of two outputs with `StructuredDiff`, below) and it holds the `ICliOutputParser` of the credential domain as
its last member. The Durable
Task layer (`NetTiller.DTFx.*`) parses the output of its own command activities with the same `ICliOutputParser`; it is
documented in [`dtfx/index.md`](../dtfx/index.md).

**How `ParseOutput` behaves.**

| `CommandOptions` member | Default | Effect |
|---|---|---|
| `ParseOutput` | `false` | Parse the output with the `ICliOutputParser` of the credential domain and fill `CommandResult.Parsed`. |
| `TemplateName` | `null` | Names one template (`cisco_ios_show_version`, the file name without its extension) instead of looking one up by platform and command. A name selects that template alone: the platforms below are not tried one after the other, and a name that is empty or white space names nothing. |
| `ThrowOnParseError` | `false` | Throw a `DeviceReadException` on a parse failure instead of returning the raw output with `ParseError` set. |

The command runs as usual and its output is sanitized; the parser sees that sanitized output (echo and prompt stripped
by default). The platform names passed to the parser are `DeviceDriver.GetTemplatePlatforms(deviceType)` (below), and the
host name passed along is the base prompt of the session (`null` when there is none); the TextExtract parser does not
use it (see Matching below).

- **Structured.** The outcome is `Parsed` with at least one record: `CommandResult.Parsed` holds the records,
  `ParseError` is `null`, and `Output` still holds the raw output.
- **Empty.** The outcome is `Empty`: the template fits the output and found no row. It is a success: `CommandResult.Parsed`
  is an empty list, `ParseError` is `null` and `ThrowOnParseError` throws nothing (**Result shape and outcomes**, below).
- **No parser registered.** `ParseError` says that no output parser is configured, `Parsed` is `null` and `Output`
  holds the raw output. With `ThrowOnParseError` the session throws a `DeviceReadException` that says the same. A parser
  comes from a [template engine](#template-engines-and-template-sources) or from `UseOutputParser<T>()`.
- **Anything else.** `TemplateNotFound`, `Failed`, and `Parsed` with no record are all failures: `Parsed` stays `null`,
  `ParseError` holds the text of the parser (`ParseOutcome.Error`; a fixed text of the status when it has none), and
  `Output` holds the raw output. With `ThrowOnParseError` the session throws a `DeviceReadException` whose message is
  always the fixed text of the status, never the text of the parser, and describes the situation: no template exists
  for the command on the platform (`TemplateNotFound`), the parser failed inside the template engine (`Failed`, which
  includes an output of which only blank lines matched), or a custom parser answered `Parsed` with no record (a template
  matched but extracted nothing). To read the detail, send the command again without `ThrowOnParseError` and read
  `CommandResult.ParseError`. The shell is at a prompt afterwards.
- **Cancellation.** The command's cancellation token is handed to the parser. A parse that is stopped by it is thrown as
  `OperationCanceledException`; the whole reply was read before the parser was asked, so the session stays usable.

**Rule.** Exception messages never quote device output or the command. `CommandResult.ParseError` carries the text of
the parser; the TextExtract parser's failure text is fixed wording, template names and diagnostic codes with their names
and never holds a line of the output, but a custom `ICliOutputParser` may quote a line of it. Treat `ParseError` as
sensitive as the output itself.

```csharp
CommandResult result = await client.SendCommandAsync(
    target, "show ip interface brief", new CommandOptions { ParseOutput = true }, ct);

IReadOnlyList<ParsedRecord>? rows = result.Parsed;   // null: result.ParseError says why, result.Output is the raw text
```

#### Template engines and template sources

A **template engine** is a package that reads one content format and parses command output with it. `NetTiller.Core`
names no engine; the engine of this repository is TextExtract, in the package `NetTiller.Templates.TextExtract` (format
`textextract`), so an application without structured output takes neither the TextExtract library nor a template. The
engine holds **no template of its own**. Templates come from a directory, from template providers and from the
[template packs](#template-packs) that the vendor packages ship, and a host that selects the engine and gives it none
of them gets no parsed record for any device output. A driver does not bring its templates: add the driver and the pack.

```csharp
services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoDrivers())
    .UseTextExtractTemplates(
        static templates => templates.AddCiscoTemplates(),                             // the packs
        static options => options.TemplateDirectory = "/etc/nettiller/templates");      // optional
```

The workflow step library and the Durable Task activities register no parser either: a host that uses them calls
`UseTextExtractTemplates` with the packs it needs (for MikroTik output, `AddDefaultTemplates()` or
`AddMikroTikTemplates()`), or chooses a parser with `UseOutputParser<T>()`, and fails to start with neither.

**`UseTextExtractTemplates(Action<ITemplatesBuilder> configureTemplates, Action<TextExtractTemplateOptions>? configure = null)`.**

- The first callback is required (`static _ => { }` adds no pack). It runs once, immediately, before the second one, and
  the options are read once, right after it. With no directory, no provider and no pack the call is valid, and every
  lookup is a missing template.
- It registers the engine and selects it on the `template-engine` seam under the key `textextract`
  ([the seams](02-projects-and-packages.md#the-seams)). There is one engine for each format for the **whole container**, because parsing holds no
  credentials: a call on a builder with a service key registers the engine for every credential domain. A second call
  replaces the first as a whole (packs, sources and options) and records information; calls from two different builders
  are a problem.
- It registers an `ITextExtractTemplateProvider` with `TryAdd` (a provider that the host registered itself is kept), and
  the container gets one `ICliOutputParser` that routes each platform to its engine
  ([Several engines](#several-engines-and-writing-an-engine)). A parser chosen with `UseOutputParser<T>()` wins over it,
  in either order.
- A `null` first callback or a `null` member of a pack is an `ArgumentNullException`, a pack id or platform that is not a
  valid name is an `ArgumentException`, and a `null` entry of `Providers`, a `null` `Limits`, a limit that is not greater
  than zero or a `MatchTimeout` that TextExtract does not accept is an `InvalidOperationException`. A refused call registers
  nothing and leaves an earlier call as it was. A `TemplateDirectory` that does not exist is a `DirectoryNotFoundException`
  when the provider is first created, that is at the first parse or when the host resolves `ITextExtractTemplateProvider`.
  At that parse it is not a failed parse: `SendCommandAsync` with `ParseOutput` throws the exception as it is, and the
  structured chain reports `ParserThrew`. With `ValidateOnStart` the start of the host fails for it first.

| `TextExtractTemplateOptions` | Default | Meaning |
|---|---|---|
| `TemplateDirectory` | `null` (empty or blank also mean none) | A directory that holds the catalog `index.textextract-catalog` and the template files `NAME.textextract`. It is consulted **first**, so an entry of it overrides a pack and adds templates for devices that no pack covers. A template name reaches the file system only when it is a valid template name (it starts with a letter, a digit or `_`, continues with those and `-` and `.`, and has at most 128 characters, so it holds no directory separator and is never `..`). The catalog and the text of every template that it names are read at the first lookup, or at the start of the host with `ValidateOnStart`, and later changes are not picked up (a missing or invalid catalog is not cached: every parse fails until it is fixed, and the next parse reads it again). A file that no entry names is read when it is asked for by name. A directory given here cannot be reloaded (**Reloading templates**, below). |
| `ValidateOnStart` | `false` | With `true`, the start of the host reads the catalog of `TemplateDirectory` and every template that it names, with `MatchTimeout`. A missing directory or catalog, a file that cannot be read, or an error of the catalog, of a named template or of the set of an entry fails the start with an `OptionsValidationException` whose message names the files, the diagnostic codes and the positions, and no text of a template. What was read is what the directory then serves. It has no effect without a `TemplateDirectory`; `Providers` and packs are not validated, and a file that no entry names is not checked. The check is part of the validation of options on start, which a Generic Host runs before it starts its services, so a container that is only built and not started as a host checks nothing. |
| `Limits` | `ExtractLimits.Default` | The size limits of every extraction of the parser ([`textextract/07-limits.md` section 7.3](../textextract/07-limits.md#73-extraction-limits-extractlimits-part-of-extractoptions)). An output over a limit is a `Failed` outcome whose error names the code (`TX1002`, `TX1003` or `TX1004`) and quotes no output. |
| `StrictTypes` | `false` | With `true`, the first text that is not valid for the type of its field fails the parse (`TX1102`); with `false` it stays in `Values` and its typed value is absent. |
| `MatchTimeout` | `null` (2 s, the default of `TemplateOptions.MatchTimeout`) | The time limit of each regular-expression match of a template that the directory and the packs read; the matching of the catalog patterns keeps the engine's own limit of 2 s. It must be greater than zero and at most 2,147,483,646 milliseconds; `Timeout.InfiniteTimeSpan` is not accepted ([`textextract/07-limits.md` section 7.2](../textextract/07-limits.md#72-regex-timeout-templateoptionsmatchtimeout)). |
| `Providers` | empty | Providers of your own (`ITextExtractTemplateProvider`), consulted after the directory and before the providers added with `AddTemplateProvider` and the packs, in the order they were added: a way to add templates without a directory, for example a `LibraryTemplateProvider` over an engine `TemplateLibrary` built from memory. A provider keeps the match timeout it was built with. |

**Reloading templates.** There is no handle to reload a directory that was given as `TemplateDirectory`. A host that has to
pick up changed files creates the `DirectoryTemplateProvider` itself, adds it to `Providers` instead of setting
`TemplateDirectory`, and calls its `Reload()`:

```csharp
DirectoryTemplateProvider templates = new("/etc/nettiller/templates");
templates.Reload();   // ValidateOnStart does not check a provider of your own: check it before the host starts

services.AddNetTiller("NetTiller")
    .UseTextExtractTemplates(
        static packs => packs.AddCiscoTemplates(),
        options => options.Providers.Add(templates));

// Later, after the files have changed:
templates.Reload();
```

`Reload()` reads the catalog and every template that it names, parses them with the options of the provider and only then
puts the new collection in the place of the old one, in one step: a lookup that runs at the same time gets one of the two,
never a mix. When something is wrong (a missing or unreadable file, or an error of the catalog, of a named template or of the
set of an entry) it throws `InvalidOperationException`, whose message names files, codes and positions and no template text,
and the provider keeps what it held. It does not watch the files and does not lock the directory, so change the files first and
reload afterwards. A file that no entry names is not checked by `Reload()` or by `ValidateOnStart`; run
`textextract lint --catalog <directory>` in your delivery pipeline
([`textextract/cli.md`](../textextract/cli.md#5-the-lint-command)). It reads every template file of the directory and
fails for a file that does not read, for an error of the catalog and for an entry that names a missing file; a file that no
entry names is reported as a warning (`CAT001`), which does not fail the run by itself. The provider keeps the `TemplateOptions` that its
constructor got, so pass a match timeout there; the `MatchTimeout` of `TextExtractTemplateOptions` does not apply to it. The
constructor throws `DirectoryNotFoundException` when the directory does not exist.

**Sources and their order.** The sources are asked in this order:

1. `TemplateDirectory`;
2. the `Providers` of the options;
3. the providers added with `AddTemplateProvider`, in the order they were added;
4. the template packs that TextExtract reads, in the order they were added.

Each directory and pack source is a template library ([`textextract/08-public-api.md` section 8.7](../textextract/08-public-api.md#87-catalog-and-library)):
a catalog plus the templates it names, parsed lazily on first use and cached. A directory source reads the text of every
named template together with the catalog (above); a pack source reads a template when a lookup first needs it. The first source that has an entry for the
platform and command decides, even when its templates are broken, so an override is never replaced silently by a later
source; a source without an entry passes the lookup on. A source that fails (a catalog that is missing or invalid) is
not skipped: the parse fails. A single source is registered as it is, without a wrapper. The directory and pack
libraries belong to the container: its credential domains share them and their caches, and a container built later from
the same service collection reads the files again. A running container picks up edited files only through a provider of your
own (**Reloading templates**, above).

**Adding providers from a package or the host (`AddTemplateProvider`).**
`AddTemplateProvider(ITextExtractTemplateProvider provider)` and `AddTemplateProvider<T>()` (same package and namespace
as `UseTextExtractTemplates`) add a provider without replacing anything, so several packages, or a package and the host,
each keep their templates. The order of the calls relative to `UseTextExtractTemplates` does not matter.

- **Domains.** A provider added through the default builder is asked in every credential domain. A provider added through
  a builder with a service key is asked in that domain only: that domain gets an `ICliOutputParser` and an
  `ITextExtractTemplateProvider` registered under its key, over the same sources plus the providers it sees, and a
  domain without a provider of its own keeps using the shared parser. A parser that the host chose for the default domain
  with `UseOutputParser<T>()` stays the parser of such a domain, and a parser chosen on the keyed builder wins in either
  order. A keyed domain has one keyed parser, so a keyed template engine of another package and a keyed provider of the
  same domain cannot both supply it: the second verb records a problem and the host does not start.
- **Once.** The same instance, or the same type added with `AddTemplateProvider<T>()`, is asked once per domain however
  often it is added. Two instances of one type are two providers.
- **`AddTemplateProvider<T>()`.** The container creates `T` once as a singleton of its own type (a public constructor
  whose parameters are registered); a type it cannot create makes the resolution of the provider fail with the message of
  the container, not the registration (with `ValidateOnBuild` the failure comes when the container is built).
- **A provider you registered yourself.** An `ITextExtractTemplateProvider` that the host registered for the default
  domain is kept, and the providers that were added are then not part of it. A keyed domain that adds providers is
  composed from the sources of `UseTextExtractTemplates` and does not use that provider.
- **The engine is required.** `AddTemplateProvider` registers no parser for the default domain and states that the
  TextExtract engine is required. A host that adds a provider and does not call `UseTextExtractTemplates` fails to start,
  and resolving a provider throws an `InvalidOperationException` ("A template provider was added with
  AddTemplateProvider, but UseTextExtractTemplates was not called for this registration, so there are no template
  sources to add it to. Call UseTextExtractTemplates as well.").
- A provider that was added fails like any other source.

```csharp
services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoDrivers())
    .UseTextExtractTemplates(static templates => templates.AddCiscoTemplates())
    .AddContosoTemplates();      // a verb of a package; its body calls builder.AddTemplateProvider<ContosoTemplates>()
```

#### Template packs

A **template pack** is a set of templates that a package ships for one or more platforms. The types are in
`GoldBull.NetTiller.Core.Parsing`, so a package supplies templates without referencing the engine that reads them:

| Type | Content |
|---|---|
| `TemplatePack(Id, Platforms, Variants)` | The unit that is added and removed. `Id` and each platform are names of one to 64 ASCII letters, digits, dots, hyphens or underscores. |
| `TemplateVariant(Format, FormatVersion, Source)` | The content in one format (`FormatVersion` is 1, 2 or 3, anything else is an `ArgumentOutOfRangeException`). A pack usually carries one variant for each format; an engine takes the first variant in a format it reads. |
| `ITemplateSource` | A read-only reader of named resources: `Names` and `Open(name)`, which returns a new stream each call and throws `FileNotFoundException` for a name it does not hold. It is safe for concurrent calls and knows nothing of the format. |
| `EmbeddedTemplateSource(Assembly, resourcePrefix)` | The source over the resources an assembly embeds below a prefix (exact, with case, not blank). The names are the resource names without the prefix, in ordinal order, read once; `Open` throws `FileNotFoundException` with a fixed text for a name that is not listed or has no stream. Packages use it instead of calling the resource API. |
| `ITemplatesBuilder` | The scope that the callback of the engine verb receives: `ReadableFormats`, `AddPack(owner, pack)`, `RemovePack(owner, packId)`, `UpdateTemplate(owner, platform, name, content)` and `RemoveTemplate(owner, platform, name)`. `owner` is the full assembly name of the package that supplies the verb. The interface fixes the parameters, not the effects; in TextExtract, adding a pack whose id is held replaces it in place and removing a pack that is not held is information. |

**The packs of the vendor packages.** The templates are converted from the community collection ntc-templates, release
`v9.3.0`, and are embedded in the vendor packages ([section 7, Vendor packages](07-driver-catalogue.md#vendor-packages)): 549 templates and
544 catalog entries in nine folders `src/nettiller/Drivers/<Vendor>/templates`, each variant in the format `textextract`,
version 1. `Frr` and `Nokia` have no templates, and `NetTiller.Core` and the engine package ship none.

| Package `NetTiller.Drivers.<Vendor>` | Pack id | Platforms the pack declares | Templates / catalog entries |
|---|---|---|---|
| `Arista` | `arista-templates` | `arista_eos` | 47 / 47 |
| `Cisco` | `cisco-ios-templates`, `cisco-xr-templates`, `cisco-nxos-templates`, `cisco-asa-templates` | `cisco_ios`; `cisco_xr`; `cisco_nxos`; `cisco_asa` (one each) | 332 / 326, in one folder that the four packs share |
| `Fortinet` | `fortinet-templates` | `fortinet` | 20 / 20 |
| `Huawei` (experimental) | `huawei-templates` | `huawei_vrp` | 38 / 39 |
| `Juniper` | `juniper-templates` | `juniper_junos` | 21 / 21 |
| `Linux` | `linux-templates` | `linux` | 20 / 20 |
| `MikroTik` | `mikrotik-templates` | `mikrotik_routeros` | 47 / 47 |
| `PaloAlto` | `paloalto-templates` | `paloalto_panos` | 21 / 21 |
| `Vyos` | `vyos-templates` | `vyos`, `vyatta_vyos`, `brocade_vyos` | 3 / 3 |

Each of these packages has verbs on `ITemplatesBuilder`: `Add<Vendor>Templates()`, `Remove<Vendor>Templates()`,
`Update<Vendor>Template(name, content)` and `Remove<Vendor>Template(name)`. Cisco has the four for each platform
(`CiscoIos`, `CiscoXr`, `CiscoNxos`, `CiscoAsa`, as in `AddCiscoIosTemplates`) and `AddCiscoTemplates` and
`RemoveCiscoTemplates` for all four, added in that order. The umbrella package adds or removes 11 of the 12 packs with
`AddDefaultTemplates()` and `RemoveDefaultTemplates()` ([the umbrella package](02-projects-and-packages.md#the-umbrella-package)):
all but the experimental Huawei pack, which only its own verbs add.

**How a pack is read.**

- The variant that is read is the first one of the pack in the format `textextract`. Its source holds
  `index.textextract-catalog` and one `<name>.textextract` per template as bare names at its root, like a template
  directory. A pack without such a variant is not a source of TextExtract.
- A lookup by platform and command is served only for a platform that the pack declares (compared ignoring case), and
  only while **some registered device type lists that platform**: a name that `DeviceDriver.GetTemplatePlatforms`
  returns for a device type of the container's driver registry, fallback platforms included. For any other platform the
  pack is not touched. Its catalog is parsed once for each container, when the first lookup the pack serves needs it,
  and a template when a lookup first needs it.
- An alias is a device type like any other: it lists the template platform of its driver's description, or its own name
  when the description names none. So `juniper` lists `juniper_junos` and is not listed itself, while `vyatta_vyos` and
  `brocade_vyos` are listed because they name themselves.
- The registry is read at lookup time (once per registry instance), so `RemoveDriver` and `RemoveGroup` stop the packs
  of the removed platforms with no pack verb and in any call order; removing a driver also takes its names out of the
  fallback lists of the other drivers. A platform that only the fallback list of a registered driver names stays served,
  a pack for a platform that no driver lists is never served, and a driver that cannot be created lists nothing.
- The directory and the providers are **not** filtered this way. A template that is asked for **by name** is answered by
  any pack whose source holds it, whatever platforms the pack declares and whether or not a driver lists them; a pack
  that does not hold the name is not read.
- A pack that declares a platform but has no usable catalog fails the parse of that platform ("The template catalog of
  the template pack `<id>` is missing." or "... has errors: `<codes>`."), as a directory without a catalog does. A
  failed source is not skipped, so such a pack shadows the packs after it for every command that no earlier source
  covers. A device type with fallback platforms reports the outcome of the last platform asked, so the failure is not
  seen when a later platform answers or finds no template. A named lookup of a template that the broken pack holds
  fails too.

#### Changing single templates

`UpdateTemplate` replaces the content of a template that a pack holds, and `RemoveTemplate` hides it. The vendor verbs
are `Update<Vendor>Template(name, content)` and `Remove<Vendor>Template(name)`.

```csharp
services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddAristaDriver())
    .UseTextExtractTemplates(static templates => templates
        .AddAristaTemplates()
        .RemoveAristaTemplate("arista_eos_show_version"));   // that command is now a missing template for arista_eos
```

- **What can be changed.** A template of a pack that is held **at the time of the call**, can be read, declares the
  platform (ignoring case), lists `<name>.textextract` and was not removed since. A pack added after the call does not
  get the change (a lookup by name is the exception, below). Templates of a directory or a provider are not overlaid.
- **Scope of a change.** For a lookup by platform and command, a change applies wherever a catalog row of the changed
  pack lists the name. It never introduces a name, and two platforms of one pack share the change.
- **By name.** A lookup by name has no platform, so all the packs that read the same `ITemplateSource` instance answer
  it alike: of the changes of the name that the held packs of that source have, the one of the latest call decides, also
  when the pack that answers has no change of its own. Packs with sources of their own do not share a change; the first
  of them that holds the name answers it. `RemovePack` takes the changes of its pack out of this answer too.
- **Removal.** A removed template is not served: a catalog row that lists it is hidden as a whole (the rows after it in
  that pack's catalog are not tried), so the next source, and then the fallback platform of the device type, is asked.
  A removed name is not known by name in any pack of the source.
- **Updates** are parsed alone, not as members of the template set of their row, so a rejection of the whole set shows
  at the lookup and not at the start.
- **Call order.** The last valid update wins; a removal after an update removes; an update after a removal targets a
  template that is not there. `RemovePack` drops the changes of the pack, `AddPack` of the same id keeps them (if the
  new source lacks the name, the change has no effect and nothing is reported).
- The change stands behind the driver filter of the previous section.

The calls report to the feature log on the `template-engine` seam, with fixed text that never repeats the content:

| Call | Severity | Text |
|---|---|---|
| Update of a template that no held pack holds | problem | "There was no template of this name for this platform in a template pack, so this call changed nothing." |
| Update whose content has errors (not applied) | problem | "The new content of the template has errors, so this call changed nothing." |
| Removal of a template that no held pack holds (one that only a directory holds, for example) | information | "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call." |
| `RemovePack` of a pack that is not held | information | "There was no pack with this id to remove, so this call changed nothing." |

The key of a finding about a template is `platform.name`; a key of more than 64 characters is cut to 55 characters, a
hyphen and the first eight hex characters of the SHA-256 of the whole text. The key of the last row is the pack id.

**The Cisco packs.** The four Cisco packs share one source that lists all 332 names, which has two effects:

- `UpdateCisco<X>Template` and `RemoveCisco<X>Template` accept the name of a template of another Cisco platform without a
  finding, and no lookup by platform and command changes. A name that no Cisco pack lists is reported as in the table.
- A lookup **by name** (`CommandOptions.TemplateName`) sees the latest change of the name made with the verbs of any
  held Cisco pack, whichever pack was added first. That includes a change made with the verbs of another platform: after
  `RemoveCiscoXrTemplate` with the name of an IOS template, `cisco_ios` still parses that command by platform and
  command, and the name is not found.

#### Several engines, and writing an engine

**Routing.** A container with an engine has one `ICliOutputParser`, which sends each call to the engine that serves its
platform (compared ignoring case). The parser of an engine is created lazily, once, when the first of its platforms is
parsed; a creation that fails is tried again by the next call, and the router never disposes the parser. A platform that
no engine claims goes to the engine when the container has **exactly one** (so a host with one engine and only a
directory is served); with two or more engines it is a missing template with no text. The router of a keyed domain that
has engines of its own serves their platforms and asks the default domain's parser for every other one.

**Claims.** TextExtract claims the platforms of the packs it can read, and no other: a directory and providers cannot say
which platforms they serve, so in a container with a second engine their platforms are served only when they are also
the platform of a readable pack. A claim is **explicit** when a pack that the engine reads declares the platform and no
group verb added that pack; otherwise the engine lists the platform as content of its own. When two engines of one
domain list a platform:

- an explicit claim answers before content of the engine's own, whichever engine was registered first;
- of two claims of the same kind, the engine registered later answers;
- two explicit claims are a **problem**, so the host does not start; every other overlap is information
  (`template-engine` seam).

`TemplatePackGroups.Mark(templates, packId)` marks a pack as added by a group verb; `AddDefaultTemplates()` marks each of
its packs. So the umbrella verb on two engines is information, and the umbrella on one engine with the vendor verb of one
pack on the other is information with the explicitly asked pack answering; two vendor verbs for one platform on two
engines are a problem. The mark is by pack id on the scope instance: it stays when the host removes that pack and adds
it again on the same scope, which is then still counted with the group.

**Unreadable packs.** A pack with no variant in a format that the engine reads, for a platform the engine does not list
as content of its own, is a **problem** on the seam `template-pack`: under an engine that reads another format a verb
such as `AddVyosTemplates` is never a silent no-op. Its key is `<pack id>.<engine format>.<platform>`; a key of more
than 64 characters is cut to 55 characters, a hyphen and the first eight hex characters of the SHA-256 of the whole
text. A pack without platforms is not reported.

**Writing an engine.** Core cannot see what an engine does with a pack, so the engine has these duties:

1. Implement `ITemplatesBuilder` (`ReadableFormats` and the four operations) and run the host's callback on it.
2. Once the operations are applied, call
   `new TemplateEngineRegistration(format, platforms, owner, createParser).AddTo(builder, packs)` with **every** pack the
   builder holds, passing the same scope instance that the callback received (the group marks are on it). `platforms`
   are the platforms the engine serves; it may list one that it serves without a pack. `createParser` must not return
   `null` and must not ask for the parser it is creating.
3. Select the format on the `template-engine` seam:
   `FeatureOperations.Select(builder, owner, FeatureSeams.TEMPLATE_ENGINE, format, scope)`. `AddTo` does not do it.

`AddTo` checks every pack before it records or registers anything, so one invalid pack means that nothing was done.

#### Matching, platform names and results

**Matching.** The catalog of a library maps a platform pattern and a command pattern to the template, or the templates,
of an entry. Entries are tried in file order and the first entry that matches wins. The platform pattern must match the
**whole** platform name. The command pattern matches from the **start** of the command, and characters after the match
are ignored unless the pattern ends in `$`, so an entry for `show version` also serves `show version brief`. Both are
case-sensitive, and the command is passed trimmed. The catalog has no host-name column: the converter drops the
host-name field of the original index (it is `.*` in every shipped entry), and the host name that a session passes is
not used. The command completion `abc[[xyz]]` of the original index is expanded by the converter to `abc(x(y(z)?)?)?`,
so abbreviated commands match. An entry that names several templates (4 entries of the shipped catalogs) is a template set: the
templates run over the same output and their records are joined on key fields
([`textextract/03-semantics.md` section 3.11](../textextract/03-semantics.md#311-template-sets)).

**Slow lines.** A rule is matched in two steps
([`textextract/04-regular-expressions.md` section 4.3](../textextract/04-regular-expressions.md#43-matching-a-line-screening-then-extraction)). A screen, the same
pattern built as a linear-time non-backtracking regex the first time a line is tested against the rule, rejects the
lines the rule cannot match, and only a line that the screen accepts reaches the backtracking regex that takes the
captures. A rule whose pattern can backtrack exponentially (a repeated group that holds a quantifier or an alternation,
such as `^(\s*-*)*\s*$`) therefore costs one linear-time call on a line it does
not match. A rule that uses a construct the non-backtracking engine does not support (look-ahead, look-behind, an
atomic group, a conditional group or `\G`) has no screen and runs on the backtracking engine only: 49 of the 8,787
rules of the shipped templates, in 20 templates. A match that exceeds `MatchTimeout` is not retried: the extraction fails with the
diagnostic `TX1005` ([`textextract/04-regular-expressions.md` section 4.5](../textextract/04-regular-expressions.md#45-timeouts)), and the parse is `Failed`.

**The platform names.**

A device type has an ordered list of template platforms: `DeviceDriver.GetTemplatePlatforms(deviceType)`. Its first entry is
`DeviceDriver.GetTemplatePlatform(deviceType)`: the `TemplatePlatform` of the platform description when it sets one (for
example `huawei_vrp` for `huawei`, `juniper_junos` for `juniper`), otherwise the device type itself (a device type carries
no protocol suffix). The entries after it are the fallback platforms of the platform description, in their order, each
name once (names are compared ignoring case). The list is data of the driver: `cisco_xe` and `cisco_ioswlc` (the
IOS-based wireless controller, a Catalyst 9800 on IOS XE) list `cisco_ios` after their own name, `huawei_vrpv8` lists
`huawei_vrp`, and every other device type of NetTiller's drivers lists its template platform alone. A driver of another
package overrides `GetTemplatePlatforms` to name other fallbacks (the first entry should stay `GetTemplatePlatform`).

Every caller asks the parser for the platforms of the list one after the other, with the same command and output, and
stops at the first answer that holds records. When none does, the first `Empty` answer is the outcome, because a template
that fits the output says more than a later platform that has none; without one, the answer of the last attempt is (a missing
template, or the failure of the last template that was tried). The session (`CommandResult.Parsed`), the structured
adapter, the workflow command steps and the Durable Task command activities all follow that rule, so a record set and a
chain document come from the same template. (They differ in form for the typed columns of a template of format version 2 or 3,
see **Typed values** below.) A template named in the call (`CommandOptions.TemplateName`) is the exception: it is looked up
by its name alone and the list is not walked; a name that is empty or white space names nothing. The parser itself
(`TextExtractCliOutputParser`) looks a platform up exactly as written and has no knowledge of fallbacks.

Because the own platform is asked first, in every template source, rows that a consumer adds for it win over the fallback
(all sources, the directory first and the packs last, are asked for `cisco_xe` before any of them is asked for
`cisco_ios`).
A consumer row for the fallback platform answers for the aliases as well: a `cisco_ios` override of `show module` is used
by `cisco_xe` and `cisco_ioswlc` devices. An own-platform row that matches but gives no records does not stop the walk,
as no outcome without records does (an `Empty` one is remembered and reported when no later platform gives records).

The structured chain (`StructuredOutputParserChain`) only receives a platform name. Its adapter finds the fallbacks by
resolving that name in the driver registry of the host as a device type (every template platform that NetTiller's drivers
name is also one of their device types) and asking `GetTemplatePlatforms` of that driver; a platform name that is not a
registered device type, and a custom driver whose `TemplatePlatform` is not itself a registered key, get no fallbacks
through the chain unless the driver overrides `GetTemplatePlatforms` for its own key.

The counts below are the catalog entries of the vendor packs ([Template packs](#template-packs)). A platform has them only
when its driver and its pack are added: `linux` output, for example, parses with `AddLinuxDriver()` and
`AddLinuxTemplates()`.

| Device type keys | Platforms asked, in order | Catalog entries that match them |
|---|---|---|
| `cisco_ios` | `cisco_ios` | 139 |
| `cisco_xe` | `cisco_xe`, `cisco_ios` | none for `cisco_xe`; 139 for `cisco_ios` |
| `cisco_ioswlc` | `cisco_ioswlc`, `cisco_ios` | none for `cisco_ioswlc`; 139 for `cisco_ios` |
| `cisco_nxos` | `cisco_nxos` | 82 |
| `cisco_xr` | `cisco_xr` | 64 |
| `cisco_asa` | `cisco_asa` | 41 (39 for `cisco_asa`, 2 for the pattern `cisco_(asa\|ftd)`) |
| `arista_eos` | `arista_eos` | 47 |
| `juniper`, `juniper_junos` | `juniper_junos` | 21 |
| `paloalto_panos` | `paloalto_panos` | 21 |
| `fortinet` | `fortinet` | 20 |
| `huawei`, `huawei_vrp` | `huawei_vrp` | 39 |
| `huawei_vrpv8` | `huawei_vrpv8`, `huawei_vrp` | none for `huawei_vrpv8`; 39 for `huawei_vrp` |
| `linux` | `linux` | 20 |
| `mikrotik_routeros` | `mikrotik_routeros` | 47 (see below for what they read on RouterOS 7.23.8) |
| `vyos`, `vyatta_vyos`, `brocade_vyos` | the key itself | 3 (the pattern `.*vyos.*`: `show ip bgp summary`, `show interfaces`, `show arp`) |
| `frr`, `nokia_srl`, `generic`, `generic_termserver`, `terminal_server` | the key itself | none: `TemplateNotFound` unless a directory, a provider or a pack of your own has entries |

A platform pattern matches the whole platform name, so a name that only begins with the platform of an entry does not
find it: `cisco_ioswlc` does not reach the entries of `cisco_ios`, and `huawei_vrpv8` does not reach those of
`huawei_vrp`, except through the list above. The AireOS controller (`cisco_wlc` in the collection, where the name carries an SSH
suffix; a different operating system with its own `show wlan summary`) is not in any list: no device type reaches its
entries, so no vendor package carries them, and `show wlan summary` on a `cisco_ioswlc` device is `TemplateNotFound`.

**What the fallbacks cover, and what they do not.** The IOS templates are the templates of the IOS XE command line, which
is also what a Catalyst 9800 runs: `show version`, `show ap summary`, `show ap cdp neighbors` and
`show wireless tag policy summary` have upstream recordings of that output and are replayed by the conformance tests
(`show wlan summary`, `show redundancy`, `show license status` and the other wireless commands of the 9800 are not
covered or are covered only partly). The VRP templates serve VRPv8 for `display version`, `display device` and
`display vlan` (recordings of CloudEngine, NE40E, CX600 and ATN output); `display interface` and `display interface brief`
fail on VRPv8 output (the legend lines and the counters differ from the VRP templates, which end in a rule that fails on
any line they do not know), `display lldp neighbor brief` reaches the template of the detailed command, and the commands
whose recordings look like VRP5 output (`display arp`, `display bgp peer`, `display ip routing-table verbose`,
`display eth-trunk`, `display mac-address`) may fail the same way. A failed parse is reported as always: the raw output
with `ParseError`. The mapping is research: it comes from
the recorded outputs and the vendor documentation, and no device of either type was available to confirm it.

**RouterOS.** The `mikrotik-templates` pack holds 47 templates, which the collection wrote for RouterOS 6 and for 7 up to 7.12, and the
conformance gate runs all the recorded outputs of the collection through them. The output of the RouterOS 7.23.8 Cloud Hosted Router that
the driver tests replay is a different matter: of the commands that have both a template and a capture, `/system identity print` and
`/interface print terse without-paging` parse; the listings without an item of the firewall filter, the firewall NAT and the address
export are empty parses (a rule of the template matches a line that is not blank); the neighbor listing and the read of an interface that the
router does not have hold blank lines only and stay failed parses, as the DHCP lease listing does (no rule matches a line, `TX1010`); and the
others fail with the raw output and a `ParseError`, because 7.23.8 prints the dates as `2026-10-31` where the
templates take `oct/31/2026`, adds a `Columns:` line and a `VRF` column to the tables, writes the legend of the flags in capitals and
with other letters, prints times as `6ms305us` and leaves the item number out of the rows of dynamic items. The catalog matches a command
from its start, so `/system resource print without-paging` reaches the template of `/system resource print`, while `/interface print
without-paging`, `/ip firewall filter print` and `/log print` have no template. The captures taken at 24 x 80 also wrap the long rows, which
a NetTiller session does not see (it asks for 1000 columns at login); each failure above has a cause that does not depend on the width. The
cases are listed with the line that stops each template in `MikroTikCaptureParsingTests`
(`test/nettiller/Integration/Standalone/Fixtures`). The standalone lab tier checks the same classification on a live RouterOS 7.23.8 router
(`MikroTikLiveTests`): the same commands, sent in one parsing session, reach the same templates and end the same way, parsed, without a template, as an empty parse, without records or with the same diagnostic code.

**Result shape and outcomes.**

- **Column names are lower-cased.** A scalar field is an entry of `ParsedRecord.Values`. A `collect` field (the `List`
  column of the original template) is an entry of `ParsedRecord.ListValues`; an element whose group did not take part in
  the match is the placeholder text that the template declares for the field (the converted templates declare `None`
  where the original produced an absent element), and is left out when the field declares none. A record is flat: it
  holds no nested group and no nested record.
- **Typed columns.** A scalar column that a template of format version 2 or 3 declares with a type (`as int`) also has an entry
  in `ParsedRecord.TypedValues`, and `Values` keeps its text; **Typed values** below has the details. The shipped
  templates declare no type, so their records have no typed values.
- **`TemplateNotFound`:** no catalog entry matches the platform and command, the named template does not exist, or no
  engine serves the platform (the router then gives no text of its own).
- **`Failed`:** the template or the template set of the entry has errors, the extraction failed (an `abort` rule, a
  limit of the extraction, a match timeout; a failed extraction returns no records), the run succeeded without a record and
  does not count as `Empty` (an output without a line, one of which no rule matched a line (`TX1010`) or one of which only
  blank lines matched), or the template source
  could not be used (a catalog that is missing, unreadable or invalid, or a catalog match that timed out).
- **`Empty`:** the run succeeded without a record and at least one rule of the first template of the set matched a line that
  holds more than white space. A match of an empty line or of a line of white space does not count.
- **`Parsed`:** at least one record.

Besides the status, the records and `Error`, a `ParseOutcome` carries `Failure` (a `ParseFailure`: the diagnostic code, the
template, the input line and the template line of the rule behind it; only for `Failed` with a diagnostic code, so not for an
unusable source, a timed-out lookup, an output without a line or one of which only blank lines matched), `Warnings` (code,
template and input line; empty when no template ran), `Statistics` (the counters of the run, `null` when no template ran) and
`KeyFields` (the key columns of the template in the form of the record keys, filled for `Parsed` and `Empty`). None of them
holds a line of the output.

**Known limit of `Empty`.** One matched line of the first template that is not blank is enough. 122 of the 549 shipped
templates have no `abort` rule, which would fail a line they do not know, so an unexpected reply of a device that matches one
of their rules, for example an error message, can read as a success with no records. How often real error replies do that has
not been measured. A caller for which an empty list must not stand for success checks the reply itself.

The failure text in `ParseOutcome.Error` is built from the diagnostics of the engine: fixed wording, the template name,
the `TX` codes with their names and, for a problem in a template or a catalog, its line and column; at most five errors
are listed and it never holds a line of the input ([`textextract/06-diagnostics.md` section 6](../textextract/06-diagnostics.md#6-diagnostics)).

**Typed values.**

A template of format version 2 or 3 can declare the type of a scalar column with `as TYPE` (``field MTU `\d+` as int``; the
types (eight in version 2, eleven in version 3), the accepted spellings and the canonical forms are in [`textextract/05-typed-values.md` section 5](../textextract/05-typed-values.md#5-typed-values)).
`TextExtractCliOutputParser` then gives the record an entry for that column in `ParsedRecord.TypedValues`, an
`IReadOnlyDictionary<string, ParsedValue>` under the same lower-case key as in `Values`, and `Values` keeps the captured
text as it does for every column. The typed form is an addition: a consumer of strings reads `Values` and loses nothing,
and the record of a template without a typed column carries the shared empty dictionary. A command run with `ParseOutput`
returns the records as the parser made them in `CommandResult.Parsed`, typed values included. `ParsedValue`
(`GoldBull.NetTiller.Core.Parsing`) is a small immutable struct. Its `Kind` is a `ParsedValueKind`; it is made with
`FromInteger`, `FromUnsignedInteger`, `FromBoolean` or `FromText` and read with `TryGetInteger`,
`TryGetUnsignedInteger`, `TryGetBoolean` or `TryGetText`, each of which returns `false` for another kind; `ToString` names
the kind (`Absent` for no value) and never the content.

| Type of the column | `ParsedValueKind` | Read with | In the chain document |
|---|---|---|---|
| `int` | `Integer` (a `long`) | `TryGetInteger` | JSON number |
| `uint`, `bytes` | `UnsignedInteger` (a `ulong`; for `bytes` the number of bytes: `10KB` is 10240) | `TryGetUnsignedInteger` | JSON number |
| `bool` | `Boolean` | `TryGetBoolean` | `true` or `false` |
| `ipv4`, `ipv6`, `mac`, `duration`, and in version 3 `decimal`, `cidr4`, `cidr6` | `Text`: the canonical text of the type | `TryGetText` | JSON string with the canonical text |
| any type, when the cell is empty or its text is not valid for the type | `None`: `ParsedValue.Absent`, which is also the default of the struct | no getter returns `true` | no property |

- **One entry per typed column, in every record.** A key of `TypedValues` is always a key of `Values`. For an empty cell,
  or a text that is not valid for the type, the entry is `ParsedValue.Absent` and `Values` holds the empty text or the text
  the device sent. The parser extracts in the default mode of the engine, where a text that is not valid stays a text; the
  warning that counts such cells is not part of the outcome.
- **A template set** takes the type of a joined column from the first template of the set that has a field of that name
  (ignoring case). A `collect` column is a list and has no typed value. A set made only of templates of format version 1
  gives records without typed values.
- **The structured chain** writes a column that has an entry in the JSON form of the last column of the table. A number
  has exactly the digits of the value, so a number above 2^53 is exact in the text of the document and loses precision in a
  reader that reads JSON numbers as doubles. An absent value is no property at all, so the captured text of an empty or
  invalid cell never appears in the document: a column never changes its JSON type from row to row, but a row can lack a
  property that another row has. A record without typed values gives the document of strings and arrays that records have
  always given.
- **Where the typed form stops.** `TypedValues` is not serialized with a record (`[JsonIgnore]`): a serializer could write
  the kind of a value and none of its content. `DeviceParsedRecordV2` of the workflow steps and of the Durable Task
  activities holds `Values` and `ListValues` only, so their results carry the text. The shipped templates are written in
  format version 1, so typed values come from templates of format version 2 or 3 that a consumer supplies (`TemplateDirectory`,
  `Providers`, `AddTemplateProvider`, a pack of its own or an `Update<Vendor>Template` call) or that `TemplateSuggester`
  writes.

A consumer template of format version 2 for the command `show one`:

```text
textextract 2
field NAME  `\S+`
field VALUE `\S+` as int
state Start
  match `{{NAME}}\s+{{VALUE}}\s*$` then emit
  match `{{NAME}}\s*$` then emit
```

and what it gives for the output line `x +007`:

```csharp
ParsedRecord row = result.Parsed![0];                                     // result: a CommandResult run with ParseOutput
string captured = row.Values["value"];                                    // "+007", the text the device sent
bool isInteger = row.TypedValues["value"].TryGetInteger(out long value);  // true, and value is 7

// The chain document of the same output: [{"name":"x","value":7}]
// For the output line "x 12a": [{"name":"x"}]; Values["value"] is "12a" and TypedValues["value"] is ParsedValue.Absent
```

#### Shipped templates and conformance

**The engine and the shipped templates.**

- **Engine.** TextExtract (`GoldBull.TextExtract`) is a foundation library of this repository with no package or
  project dependency. A template is declarative data in the TextExtract template language: no scripting and no
  callbacks, every template is validated when it is read, and every resource is bounded by a documented limit. The
  language, its semantics, the diagnostics and the limits are specified in [`textextract/index.md`](../textextract/index.md) and are
  not repeated here.
- **Vendor folders.** Each folder `src/nettiller/Drivers/<Vendor>/templates` holds the converted templates of its vendor
  (`NAME.textextract`), the converted index as a catalog (`index.textextract-catalog`), the licence of the collection,
  the version file `NTC_TEMPLATES_VERSION` and its own platform file `bundle-platforms.txt`; the package embeds them
  (below `templates/`). The nine folders hold 549 templates and 544 catalog entries, about 1.1 MB (the whole collection
  is 979 templates and 970 entries; the entries of platforms that no NetTiller driver asks for, and the templates only
  they name, are left out: 430 templates and 426 entries).
- **Platform files.** The platform file of a vendor folder lists the platforms of the vendor; a name that is served
  through a fallback platform is marked `no-templates`. `src/nettiller/Templates/TextExtract/bundle-platforms.txt` lists
  the names of the default driver registry that no vendor templates folder serves (`frr`, `generic`, `generic_termserver`,
  `nokia_srl`, `terminal_server`), all marked `no-templates`, and a test keeps it equal to the template platforms of the
  default drivers whose package has no templates folder. A platform that none of the files lists has no shipped template:
  a host that needs one brings it with `TemplateDirectory`, `Providers` or a pack of its own, or converts templates with
  a platform file of its own ([`textextract/converter-spec.md` section 4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#4-the-converter-application-and-the-bundle)).
- **Notices.** Every converted file starts with a change notice that names the original file and the release
  ([`textextract/spec-internals.md` section 10](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#10-conversion-change-notice)); the notice of a catalog also says that the
  entries of platforms not listed in `bundle-platforms.txt` were removed. Each vendor package with templates packs a
  `THIRD-PARTY-NOTICES.md` (Huawei also packs `THIRD-PARTY-NOTICES.Oxidized.md`, for a configuration rule and not for a
  template); the names and licences are in the repository's
  [`THIRD-PARTY-NOTICES.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/THIRD-PARTY-NOTICES.md).

**Upgrading them.** `pwsh scripts/pwsh/Sync-NtcTemplates.ps1 -Tag <tag>` converts a tag of the collection into the vendor
folders. It stages the upstream templates, index and licence in a temporary directory (the repository keeps no copy of
the upstream files), records the tag there, and runs the converter application once for each vendor of its vendor table,
with a platform file written from the table row. The conversion is all-or-nothing: every run writes into a temporary
root, and only when all have succeeded are the converted files copied into `src/nettiller/Drivers/<Vendor>/templates`;
a copy that is interrupted puts the started folders back from the copies made first. A template of any vendor that cannot
be converted stops the script with the converter's report and leaves every folder as it was. Only the converter's own
files (the templates, the catalog, `LICENSE`, `NTC_TEMPLATES_VERSION`) are replaced. The script refuses content whose
licence is not Apache-2.0 and clones with `core.autocrlf=false` and `core.eol=lf`, so the staged bytes are the upstream
bytes whatever the local git configuration is; with `-SourcePath` it uses a local clone, which must be checked out at
the tag, and warns about local changes or a line-ending conversion. The same run refreshes the curated copy of the
conformance fixtures (byte for byte from the clone's `tests/`): a fixture missing at the tag stops the script before
anything is written unless `-DropMissingFixtures` removes it, `-SkipFixtures` leaves the fixtures alone and
`-SkipConversion` refreshes the fixtures only. For a dry run, `-DestinationPath` (the staging directory, which is kept),
`-FixturesPath` and `-DriversPath` point it at other directories; `-MovedVendors`, `-BundlePath` and `-PlatformsPath`
concern a vendor row that is not yet marked as having its own folder, and every row is. After a tag bump run the full
conformance set (below): every fixture has to pass
([`textextract/spec-internals.md` section 12.7](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#127-refreshing-the-bundle)).

**Conformance.**

The conformance procedure is [`textextract/spec-internals.md` section 11](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#11-conformance). For every recorded device
output of the converted release whose platform a platform file lists (1,168 of the 1,894 fixtures of the collection),
the catalog of the converted templates has to find an entry and the records of the extraction have to equal the recorded
ones: same number, same order, same fields with the same values. A single differing fixture fails the gate, and there is
no list of known exceptions. A curated copy of 112 fixtures over 12 platforms (raw device output plus reference YAML) is
committed and always runs, through the engine (`test/foundation/TextExtract`) and through the adapter over the vendor
packs (`test/nettiller/Templates/TextExtract`); the 1,168 fixtures run when the environment variable
`NTC_TEMPLATES_TESTS_DIR` names the `tests` folder of a checkout of the collection at the tag of the templates (`v9.3.0`)
and are skipped otherwise.

#### Suggesting a template from a sample (`TemplateSuggester`)

`TemplateSuggester.Suggest` (package `NetTiller.Templates.TextExtract`, namespace `GoldBull.NetTiller.Templates.TextExtract`)
writes a starting template from one or more recorded outputs of a command:

```csharp
public static TemplateSuggestion Suggest(string sample, TemplateSuggestionOptions? options = null);
public static TemplateSuggestion Suggest(IReadOnlyList<string> samples, TemplateSuggestionOptions? options = null);   // 1 to 16
```

It is a static, pure function of the samples and the options: it reads no file, opens no connection, uses no clock or random
number and keeps no state (a source scan in the tests keeps it so), so the same samples always give the same suggestion.

- **Three shapes, in this order of preference.** A *table* gives one record per row. It is read as a run of adjacent lines with
  the same number of words, usually under a header line, with or without a separator line between the header and the rows; or,
  when the header shows gaps of two spaces or more and a cell holds several words or nothing, as columns that start at fixed
  positions. *Key and value lines* (`Version: 6.5`, `Mode = fast`) give one record for the whole sample, or one per block when
  the first key opens several blocks. Text with neither shape gives one record per non-blank line, which is a starting point to
  edit and not a parser. A sample with both a table and key and value lines gets the shape that explains more lines. The
  template holds only the header words and the keys, as text that matches itself; no value of a sample is copied into it.
- **Several samples** give one template: the shape is read from all of them, the types from the values of all of them, and each
  sample is extracted on its own by the check, so a record never spans two samples. The first key of a sample opens blocks when
  the sample has it more than once, or, when no sample shows that, when all samples with a key start with the same one and
  there are two or more of them. The table header is taken from another sample when the sample with the most rows has none. The
  template comment says "Suggested from N samples".
- **A table at fixed positions** pins the start of each column with a look-behind, which the non-backtracking engine does not
  support, so its row rule runs on the backtracking engine without a screen (`TX0310` is in `Diagnostics`), and the strict
  screen option of the engine (`TemplateOptions.RequireScreens`) refuses the template.
- **The format version follows `InferTypes`.** With `TemplateSuggestionOptions.InferTypes` (the default, `true`) the
  suggestion is a template of format version 2, and each column whose every non-empty value is valid for one type of the
  format is declared with it (`as bool`, `as int`, `as uint`, `as bytes`, `as ipv4`, `as ipv6`, `as mac`,
  `as duration`; the engine itself judges the values). A column with a value written with leading zeros or a plus sign is
  an identifier or a format, not a quantity, and stays text unless another type fits it. With `InferTypes = false` the
  suggestion is a template of format version 1 with text columns only.
- **The suggestion checks itself.** `TemplateSuggestion.Source` is the text and `TemplateSuggestion.Template` that text
  as the engine read it (`null` when the engine refused it). `Diagnostics` holds the diagnostics of reading the text, then
  the findings of the linter ([`textextract/06-diagnostics.md` section 6.6](../textextract/06-diagnostics.md#66-linter-findings-tx0601-to-tx0609)), then
  the diagnostics of extracting each sample with the template. `ExtractsSample` is `true` when the text was read, every sample
  was extracted and each yielded at least one record, one for each row, block or line that the shape expects, **compared value
  by value**: a record count alone could let a record of another line make up for a lost one (a key line with another sign than
  the first one of its key is not claimed).
- **Lines that make a table fail the check.** A line between the header, or the first row, and the last row that is not a row
  (blank and separator lines aside) makes `ExtractsSample` `false`, instead of being dropped, or taken as a row, without a
  word. So does a line above the header that would be passed over: below a header of the sample's own, a line with the shape of a
  row that looks like data (at least half of its cells repeat a value of their column, or have a digit where every value of the
  column has one), while prose above the header is ignored; below a header borrowed from another sample, which only happens to a
  table of words, every line with the shape of a row, and the line of the header's words as well. A header is borrowed by a
  sample that holds it over none of its runs of rows as wide as the table, when a run as long and as wide as the longest one
  has no header. Every line of the header's words, a repeated or last one too, also has to be shown to be a header in its
  sample, by a row with a digit or a separator below it; with columns at fixed positions this holds when some line is shown
  so. The answer does not depend on the order of the samples.
- **Bounds and failures.** `MaxSampleChars` (default 262,144) refuses a longer sample with an `ArgumentException`
  instead of cutting it, and a value that is not positive is an `ArgumentOutOfRangeException`; a `null` sample is an
  `ArgumentNullException`. A problem of the suggested template is never thrown: it is in `Diagnostics`. An empty sample
  gives the template for lines, which reads without error and extracts nothing (`ExtractsSample` is `false`).
- **Known limits.** `ExtractsSample` is not proof that nothing was left out. It can be `true` although:
  text stands after the last row of a table (it is not judged); a sample of key and value lines also holds other lines (only key
  lines are judged); a sample has more than 256 keys (the later ones get no field); a table at fixed positions has a header
  without digits that no line shows to be a header; or a line of words above rows with digits, which may be data, is read as the
  header. It can be `false` although the template is usable: a real header over rows without digits, or a line shaped like
  `key: value` inside a table of words. A header borrowed from another sample can give wrong field names.
  The shapes have limits of their own. A row with a cell of two words or an empty cell (`administratively down` on IOS) is
  taken only by the reading at fixed positions, which needs: a header without a digit and with a gap of two spaces or more; no
  tab; values that start where their column starts, so no right-aligned values, and not a value that fills its column up to the
  next one; the same positions in every sample; the first line under the header a row; at most 40 columns; and only the first
  8 candidate header lines are tried. A line that reads as a key and a value is not a row. A header with several words per
  column is named only when the columns are separated by gaps of two spaces or more. A table with a line between its rows that
  is no row is never reported as extracted. A suggestion that extracts its own samples can still miss lines of other outputs of
  the same command, so review it before it is kept.

```csharp
TemplateSuggestion suggestion = TemplateSuggester.Suggest("Mode = fast\nLimit = 5\n");
// suggestion.ExtractsSample is true, and suggestion.Source is:
//
//   textextract 2
//
//   # Suggested from a sample: one record per block of key and value lines; keys: 2.
//   field MODE  `.*\S`
//   field LIMIT `.*\S` as int
//
//   state Start
//     match `\s*Mode\s*=(?:\s+{{MODE}})?\s*$`
//     match `\s*Limit\s*=(?:\s+{{LIMIT}})?\s*$`

ExtractResult result = suggestion.Template!.Extract("Mode = fast\nLimit = 5\n");
bool isInteger = result.Records[0]["LIMIT"].TryGetInt64(out long limit);   // true, and limit is 5
```

#### The structured chain and comparisons

**The structured chain.**

`StructuredOutputParserChain` asks the `IStructuredOutputParser`s of a credential domain in order of priority and
returns the first document. It is a singleton per domain, built when it is first resolved: the default domain resolves
`StructuredOutputParserChain`, a keyed domain `[FromKeyedServices("key")] StructuredOutputParserChain`. It holds the
parsers registered for the key and those registered without a key (a parser package is added once and serves every
domain), plus the adapter of the domain's `ICliOutputParser` (the keyed one, otherwise the unkeyed one). With no parser
at all it answers `NotFound`; it never needs a parser package.

| Priority constant | Value | For |
|---|---|---|
| `StructuredParserPriorities.COMMAND_PARSER` | 100 | A parser written for one command (nested documents with fixed keys). |
| `StructuredParserPriorities.TEMPLATE` | 200 | A parser that fits any command to a template (flat records from a catalogue). |
| `StructuredParserPriorities.CLI_ADAPTER` | 1000 | The adapter of the host's `ICliOutputParser`, added by the chain itself after the parsers written for the chain: its records are flat. An `Empty` outcome of the parser becomes an empty JSON array, which is a document, so the chain stops there. Each `ParsedRecord` becomes one JSON object in a JSON array: a scalar is a string and a list an array of strings, except that a scalar column with a typed value is a JSON number, a Boolean or a canonical string, and has no property when the typed value is absent (**Typed values**, above). |

The lowest value is asked first; equal priorities keep their registration order. The chain goes on to the next parser on
`NotFound` and on `Failed`, returns the first `Parsed` outcome, and never throws for a parser failure:

| Outcome | Reason | Fixed message |
|---|---|---|
| `Parsed` | `None` | none; `Node` holds the document |
| `NotFound` | `NoParser` | `No structured output parser is registered.` |
| `NotFound` | `NoMatch` | `No structured output parser covers the platform and command.` |
| `Failed` | `ParserFailed` | `A structured output parser could not process the output.` |
| `Failed` | `ParserThrew` | `A structured output parser failed with an error.` |
| `Failed` | `InputTooLarge` | `The output is larger than the structured output parsers accept.` |
| `Failed` | `TimedOut` | `The structured output parsers used more time than allowed.` |

A parser that throws or returns `null` counts as `ParserThrew`, one that returns `Failed` as `ParserFailed`, and in both
cases the next parser is asked; when no parser produced a document the answer is `Failed` with the reason of the first
failure, or `NotFound` / `NoMatch` when none covered the command. The outcome has no free-text member, so a parser
cannot put a line of the output into it. A caller's cancellation is not a failure: it surfaces as
`OperationCanceledException`.

`StructuredParseLimits` bounds a call and is read from the container when registered: `MaxInputLength` (default 16 Mi
characters, the default of `MaxBufferedOutputLength`; a longer output reaches no parser) and `Timeout` (default one
minute, shared by all parsers of the call; `Timeout.InfiniteTimeSpan` removes the bound). The time bound is cooperative:
the chain cancels the token it hands to the parsers and does not ask the next one, but it cannot interrupt a parser that
ignores the token. The adapter hands that token to the `ICliOutputParser`, and the TextExtract engine observes it while it
extracts, so the time bound reaches the engine.

**A custom parser plugs in** in one of two ways. `UseOutputParser<T>()` registers an `ICliOutputParser`; it replaces the
parser of the credential domain (a keyed builder registers it for its key only) and so changes what `ParseOutput` does.
`AddStructuredOutputParser<T>()` adds an `IStructuredOutputParser` to the chain and replaces nothing: it is registered
once, a keyed builder adds it to that domain only and the default builder to every domain. A parser type is in a chain
once: a verb that is called on the default builder and on a keyed one registers its parser both without a key and for
the key, and the chain of the keyed domain keeps the keyed registration and skips the other. An implementation must be
safe for concurrent calls, must not throw for a command it does not cover, and observes the cancellation token when it
works for long. `RemoveStructuredOutputParser<T>()` takes a parser out again, and
`UpdateStructuredParseLimits(limits => ...)` changes the bounds, which belong to the whole container. The structured
parser verbs record themselves in the feature log; `UseOutputParser<T>()` records nothing, so the catalog's
`output-parser` seam does not show the parser that a host selected.

```csharp
public sealed class RouteLineParser : IStructuredOutputParser
{
    public string Name => "route-lines";

    public int Priority => StructuredParserPriorities.COMMAND_PARSER;

    public StructuredParseOutcome TryParse(
        string platform, string command, string rawOutput, string? hostname = null, string? templateName = null,
        CancellationToken cancellationToken = default)
    {
        if (platform != "cisco_ios" || !command.StartsWith("show ip route summary", StringComparison.OrdinalIgnoreCase))
        {
            return StructuredParseOutcome.NotFound();
        }

        int lines = rawOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        return StructuredParseOutcome.Parsed(new JsonObject { ["lines"] = lines });
    }
}

services.AddNetTiller("NetTiller").AddStructuredOutputParser<RouteLineParser>();

// A consumer resolves the chain of the default domain:
StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();
StructuredParseOutcome outcome = chain.TryParse("cisco_ios", "show ip route summary", output);
JsonNode? document = outcome.Status == StructuredParseStatus.Parsed ? outcome.Node : null;
```

**For parser pack authors: bands and order.** A pack that ships several parsers, or that shares a chain with another
pack, relies on two things: the band of its priorities and the order the chain gives equal ones.

| Priority | Who is asked | Meaning |
|---|---|---|
| below 0 | first | Not for a pack. Negative values are kept for a host that must be asked before every pack, and the contract suite refuses them. |
| 0 to 99 | before the conventional parsers | A parser that must win over every command parser. |
| 100 (`COMMAND_PARSER`) to 199 | command parsers | One command, nested documents with fixed keys. |
| 200 (`TEMPLATE`) to 999 | template parsers | Any command fitted to a template, flat records. |
| 1000 (`CLI_ADAPTER`) | the adapter of the host's `ICliOutputParser` | The slot of the adapter, which the chain adds itself. A pack parser below 1000 is always asked before the adapter, so the host's CLI parser never shadows a pack. A parser at 1000 or above ranks with the adapter, and the contract suite accepts it only when the harness says so (`RanksWithTheCliAdapter`): at 1000 it ties with the adapter and is still asked before it, and above 1000 it is asked after it, which makes the parser a last resort for what the host's CLI parser did not cover. |

The order of the chain follows four rules:

1. **Ascending priority.** The chain reads each `Priority` once, when it is built, and sorts stably. A priority that
   changes between reads has no defined effect, so make it a constant.
2. **Equal priorities keep the order of registration, across packages.** A package registers its parsers when its verb is
   called, so two packs of the same priority are asked in the order their verbs were called; calling them the other way
   round reverses them. A host has no list to reorder parsers (state sources have `UpdateStateSourceOrder`, parsers do not), so
   the order of those calls is the only lever for a tie.
3. **A keyed parser beats an unkeyed one of the same priority.** The chain of a keyed domain lists the parsers registered
   for its key first, then the unkeyed ones, then the CLI adapter, whatever the order they were registered in; priority
   still decides first, so a keyed parser of a higher value is asked after an unkeyed one of a lower value. A parser
   type that is registered both for the key and without one is asked once, in its keyed place. Add a pack on the
   default builder once to serve every domain, and on a keyed builder only to restrict it to that domain.
4. **Priority is not identity.** A parser that must be asked before or after a particular other pack cannot say so; give
   it a priority of its own inside the band (`COMMAND_PARSER + 10`) rather than the constant of the band, so that its place
   does not depend on which package was added first.

The contract suite (`StructuredOutputParserContractTests` in `NetTiller.TestKit`) holds a parser to the first and last
facts through the scenario `Priority_IsInADocumentedBandAndStable`: the priority is the same on every read and after a call,
is not negative, and is below `CLI_ADAPTER` unless the harness declares that the parser ranks with the adapter. It does
not ask for a unique value: equal priorities are legal.

**Comparing and fingerprinting parsed output (`StructuredDiff`, `StructuredSnapshot`).**

Two documents of the chain, or a document and a stored one, are compared with the types of the namespace
`GoldBull.NetTiller.Core.Structured` in `NetTiller.Core` (no package of their own). They are pure functions of their
arguments, the structural counterpart of `ConfigDiff`, which compares two configuration texts line by line
([section 5](05-configuration-utilities.md#5-configuration-utilities)).

```csharp
public static StructuredDiffResult Compare(JsonNode? oldDocument, JsonNode? newDocument, StructuredDiffOptions? options = null);
```

A `null` document is the JSON null. Objects compare by member name (ordinal, in any order); a member that holds the JSON
null is present, so it is never equal to an absent member. Strings compare ordinal. Numbers compare by exact value: the
literals `1`, `1.0` and `1e0` are equal and two integers beyond 2^53 are told apart. A value of another JSON type is a
change, so the string `"1500"` and the number `1500` differ, which is why the typed values above matter. Lists compare by
position, as unordered, or by key, as the options say.

Parsed records of a typed column (above) have no property in a row whose cell is empty or not valid for the type, so such
a property can appear and disappear from one read to the next, and the comparison reports it as added or removed: an
absent member is unequal to a present one, a JSON null included. In a list compared by key, a row that lacks a key
component is unkeyed and pairs by position.

- **Both forms from one result.** `StructuredDiffResult` has `AreEqual`, `IsTruncated`, `AddedCount`, `RemovedCount`,
  `ChangedCount` (the nodes below an added or removed node are not counted separately), the list `Changes` and the method
  `ToJsonPatch()`. A `StructuredChange` has `Kind` (`StructuredChangeKind.Added`, `Removed` or `Changed`), `OldPath` and
  `NewPath` (RFC 6901 JSON Pointers, each valid in its own document; `OldPath` is `null` for an added node and `NewPath`
  for a removed one, and the empty text is the document itself), `RowKey`, and `OldValue` and `NewValue` (clones that share
  no node with the documents; `null` for the missing side and also for the JSON null, so tell them apart with `Kind`). The
  changes come in the order of the new document, and inside each object or list what only the old document has comes
  last. `RowKey` is the key of the innermost keyed row that holds the node, written as `pointer=value` for each key
  component with strings quoted.
- **The patch.** `ToJsonPatch()` returns a new `JsonArray` of RFC 6902 `add`, `remove` and `replace` operations; every
  call returns new nodes. Its paths address the old document, with the exclusions of the options applied, after the
  operations before them were applied: the changes inside the elements of a list come first, at the indexes of the old
  list, then the removals from the highest index down, then the additions from the lowest index up, so every path stays
  valid while the patch is applied. It throws an `InvalidOperationException` for a truncated result. There is no `move`
  operation, which is the documented limit for a list compared by key or as unordered: when rows or elements that matched
  changed their relative order, the additions are appended with the `-` index and the patched list holds the new rows
  but not in the order of the new document, and a list that only changed its order gives an empty patch.
- **Redaction.** Values can hold secrets, and so can a row key, which is made of values. `ToString` of the result and of a
  change prints the kind, the pointers and the counts, never a value or a row key; render values deliberately, after
  redaction, when they have to be shown.

| `StructuredDiffOptions` | Default | Meaning |
|---|---|---|
| `ExcludeKeys` | none | Object member names (ordinal, case matters; the empty name is a name) that are left out wherever they occur, together with everything below them, in both documents, before the comparison starts. Typical use: counters and clocks that change on every read. |
| `ExcludePaths` | none | JSON Pointer globs of the object members that are left out. A token that is exactly `*` matches exactly one token, a token that is exactly `**` matches zero or more tokens, and every other token matches itself (ordinal; `~1` is a slash and `~0` a tilde). `/a/**` therefore also matches `/a`. Only object members can be left out: a glob that matches a list element or the document itself has no effect, because dropping an element would shift the pointers of the elements after it. Write `*` for the position in a list. A member really named `*` or `**` cannot be addressed by a glob. |
| `ListMode` | `Positional` | For a list without a `KeyPaths` entry, at any depth: `StructuredListMode.Positional` pairs the elements by position (a surplus element is added or removed); `Unordered` makes two lists equal when they hold the same elements the same number of times, and the leftovers are added or removed, never changed. |
| `KeyPaths` | none | A map from the pointer glob of a list to the row-relative pointers that make up the key of its rows, in order (the empty text as the glob for a list that is the document itself, the empty text as a key pointer for a list of scalars). The key of a row is the tuple of the scalars (string, number, `true`, `false`) at its key pointers, and the type is part of the key: `"1"` and `1` are two keys. A row is unkeyed when a component is missing, the JSON null, an object or a list; unkeyed rows pair by position with the unkeyed rows of the other side, rows that share a key pair in the order they occur, and nothing throws for an odd row. An entry applies to a list when its glob matches the pointer of the list in either document; when several apply, the one with the most literal tokens wins and equal specificity falls to the glob that sorts first (ordinal). A list that an entry selects is always compared by key, whatever `ListMode` says. |
| `MaxDepth` | 64 | The depth, counted in pointer tokens with the document at 0, from which an object or a list is compared as one unit: equal, or one `Changed` change at its own pointer. |
| `MaxChanges` | 10,000 | The most changes reported; beyond it the comparison stops and `IsTruncated` is `true`. It does not throw. |

An option that is out of range or malformed (a bound that is not positive, a list mode that is not defined, a `null`
entry, a glob that is not a pointer glob, a key entry without key pointers, a key pointer that is not a pointer) is an
`ArgumentException` that names `options`. So is a document that holds a number that is not a valid JSON number and that
the comparison has to read (not a number, infinite, or with an exponent of more than 64 digits unless both numbers are
written with the same literal). A subtree that is compared as a unit or
reported as added, removed or changed and is nested deeper than 1,000 levels is an `InvalidOperationException`, and a
document nested so deeply that the stack cannot hold the walk is an `InsufficientExecutionStackException`.

```csharp
JsonNode? before = JsonNode.Parse("""{"rows":[{"name":"Gi0/1","mtu":1500},{"name":"Gi0/2","mtu":1500}]}""");
JsonNode? after = JsonNode.Parse("""{"rows":[{"name":"Gi0/2","mtu":9000},{"name":"Gi0/1","mtu":1500}]}""");
StructuredDiffOptions options = new()
{
    KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["/name"] },
};

StructuredDiffResult diff = StructuredDiff.Compare(before, after, options);

// The rows are paired by name, so the new order does not matter. diff.AreEqual is false, and diff.Changes holds one change:
//   Kind Changed, OldPath "/rows/1/mtu", NewPath "/rows/0/mtu", RowKey /name="Gi0/2", OldValue 1500, NewValue 9000
string patch = diff.ToJsonPatch().ToJsonString();    // [{"op":"replace","path":"/rows/1/mtu","value":9000}]
```

`StructuredSnapshot` is the canonical, versioned and hashed form of a document, to store and compare later:

```csharp
StructuredSnapshot snapshot = StructuredSnapshot.Create(document, options);              // SHA-256 of the canonical form
StructuredSnapshot keyed = StructuredSnapshot.CreateKeyed(document, key, options);       // HMAC-SHA256; key: ReadOnlySpan<byte>
JsonNode? stored = snapshot.ToNode();                                                    // the canonical document, for StructuredDiff.Compare
bool same = ConfigHash.AreEqual(snapshot.Sha256, StructuredSnapshot.Create(current, options).Sha256);
```

- **What it holds.** `Version` (`StructuredSnapshot.CURRENT_VERSION`, 1; stored beside the hash and not part of it),
  `CanonicalJson`, `Sha256` (64 upper-case hexadecimal characters: the SHA-256 of the UTF-8 bytes of `CanonicalJson`, or
  its HMAC-SHA256 when `IsKeyedHash` is `true`) and `IsKeyedHash`. `Create` and `CreateKeyed` take the same
  `StructuredDiffOptions` as the comparison (`MaxDepth` and `MaxChanges` are ignored but still validated); two documents
  have equal snapshots exactly when their comparison under the same options is empty.
- **The canonical form (version 1).** Object members in ordinal order; no insignificant white space; numbers written from
  their value alone (`1`, `1.0` and `1e0` all become `1`, a negative zero becomes `0`, and a number never passes through a
  floating-point type, so a 64-bit counter keeps every digit); strings escaped by the default JSON encoder (every non-ASCII
  and HTML-sensitive character becomes an upper-case `\uXXXX` escape); the JSON null as `null`; the members that the options
  leave out are not written. Lists keep their order, are sorted by the text of their elements when the options make them
  unordered, or, when a key entry selects them, hold the keyed rows sorted by key (rows with the same key in document
  order) followed by the unkeyed rows in document order.
- **Limits, stated plainly.** The form is not RFC 8785 and cannot be reproduced by an external canonicalizer, only by this
  type. A string with an unpaired surrogate, which only a tree built in code can hold, is written as U+FFFD, so the
  snapshot cannot tell it from that character; the statement about equal snapshots holds for valid UTF-16. The options are
  not stored, so compare only snapshots that have the same `Version`, the same kind of hash (and the same key) and were
  made with the same options. Nesting deeper than 1,000 levels is an `InvalidOperationException`.
- **Secrets.** `CanonicalJson` holds the values of the document, so store it with the care the document needs, or keep the
  hash alone; `ToString` never prints it. A plain hash of a document that holds secrets is an oracle that anyone who sees
  the hash can use to test a guess offline, so use `CreateKeyed` for such a document, as for the configuration hash
  ([section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)): the key is at least `ConfigHash.MINIMUM_KEY_LENGTH` (16) bytes, is only
  read and may be cleared by the caller afterwards, and a shorter key is an `ArgumentException` whose fixed message never
  carries the key.

### 4.5 Device type detection

`INetTillerClient.DetectDeviceTypeAsync(target, options?, ct)` asks a device which platform it is, so that the answer can
be used as `DeviceTarget.DeviceType`. It sends read-only commands only, is bounded in time and output, and returns a
ranked list of candidates. It can name only a platform that is registered, and `AddNetTiller` alone registers `generic`,
which cannot be detected: add the drivers of the vendors you expect first ([vendor packages](07-driver-catalogue.md#vendor-packages)).

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers.AddDefaultDrivers());   // or the drivers of single vendors

DeviceTypeDetectionResult result = await client.DetectDeviceTypeAsync(
    new DeviceTarget("192.0.2.10"), new DeviceTypeDetectionOptions { TotalTimeout = TimeSpan.FromSeconds(30) }, ct);

if (result.BestMatch is { } deviceType && !result.IsTie)
{
    // deviceType (for example "juniper_junos") is a registered key: use it as DeviceTarget.DeviceType
}
```

**How it works.** A signature is data of the platform: `PlatformDescriptor.Detection` lists `DetectionSignature`s, each
with a source (`DetectionSource.Command`, the default, or `LoginText`), a command (none for login text), a .NET regular
expression (case-insensitive by default) and a priority from 1 to 99 (50 by default). The platform a signature names is
always a registered one: a platform added through `ConfigureDrivers` brings its signatures
([section 14](14-adding-a-platform.md#14-adding-a-driver)) and a removed driver takes them with it. `AddDetectionSignature(platform, signature)`
on the drivers scope gives a registered platform a further signature, and `RemoveDetectionSignature` takes such a one
back. The detector builds its plan from the registry once, on first use.

1. The client opens a **generic** session with no assumed prompt: the device type of the session is `generic`, which
   accepts both login styles, so the probe runs over whatever session protocol the credential domain selected (SSH,
   Telnet or another). A domain that selected none is refused for lack of support. The session does not look for a first
   prompt, and the enable mode is not entered.
2. It reads what the device printed at login, until the device is quiet and the text ends like a prompt, and scores the
   `LoginText` signatures. The whole wait is at most five seconds and at most `ProbeTimeout`, so a CLI that starts after a
   pause is still heard. A device that names itself in its banner needs no command.
3. When a hint is given and is a registered platform other than `generic`, the session setup of that platform (paging,
   width) is sent first, so that its replies are complete. Nothing is sent for a device without a hint: a setup command
   of one platform means something else on another. Hint the platform you suspect when the device pages its output.
4. The commands of the signatures are sent one at a time, each distinct command once. `show version`, which most
   command line interfaces answer, goes first when a signature uses it; the others follow by the highest priority among
   their signatures, commands of equal priority in ordinal order of their text. The commands of the hinted platform go
   before all others. With all vendor drivers added the order without a hint is `show version`,
   `/system resource print without-paging`, `display version`, `get system status`, `show system info`, `uname -a`. The order in which drivers
   were added changes neither the plan nor the result. The reply of a command is judged against **all** signatures that
   use it. A reply that reads as an error (`Invalid input`, `Unknown command`, `command not found`, `syntax error`,
   `% Error` and similar) is not judged. A banner signature is also looked for in everything that is read later, because
   a device can print its banner late.
5. A reply is what follows the echo of its command, so late output of an earlier command and a repaint of it are not
   taken for it. A device that echoes nothing is judged by what it prints after the line was written, as long as the
   login and every earlier reply ended at a prompt and before the read ran out of time; otherwise the text cannot be
   attributed and is not judged. An echoed reply is complete when it holds a match or ends at a prompt. Any other is read
   on until the device has been silent for three seconds more, within `ProbeTimeout`, so blank lines and a pause inside
   the output are bridged, and a reply without an echo is judged only then: a notice that precedes a late echo is not
   taken for the reply.
6. The run stops once a platform has reached `EarlyStopAccuracy` (checked after the login text and after each line that
   is sent; a banner that reaches it means that neither the setup nor any command is sent), or when `TotalTimeout` is used
   up.

**The hint.** `DeviceTarget.DeviceType` is only a hint: it decides which probes go first and which setup runs before
them, and the device is still judged against every platform. `AddNetTiller` clients fall back to
`NetTillerOptions.DeviceType` when the target names none. A device type that is not registered is ignored, and so is
`generic`; detection does not fail for a device type it is not asked to trust.

| `DeviceTypeDetectionOptions` | Default | Meaning |
|---|---|---|
| `QuietPeriod` | 500 ms | What a probe has read is judged when the device has been quiet this long. `null` also means 500 ms; negative is refused. |
| `ProbeTimeout` | 10 s | The most time one reply is waited for; what was read by then is judged and the run goes on. `null` or zero means 10 s. |
| `TotalTimeout` | 60 s | The whole run (positive). Probes not yet sent are skipped and the result holds what matched so far. |
| `MaxProbeOutputLength` | 65,536 | The most characters of one reply (at least 1024); a longer reply is cut and judged as far as it goes. |
| `EarlyStopAccuracy` | 90 | From 1 to 99. The run stops once a platform has this accuracy. All signatures that share the reply of a command are still judged first. |

**The result.** `DeviceTypeDetectionResult(Candidates, BestMatch, BestAccuracy)`:

- `Candidates` is the list of `DeviceTypeMatch(DeviceType, Accuracy)` that matched, best first; equal accuracies are
  ordered by device type (ordinal), never by the order of registration. `BestMatch` and `BestAccuracy` are those of the
  first entry, `null` and `0` when nothing matched.
- The accuracy of a platform is the highest priority among its signatures that matched (1 to 99; 90 or more ends the search by default).
- `IsTie` is `true` when the first two candidates have the same accuracy; then `BestMatch` is only the first of them. A
  caller that needs one answer asks for a confirmation (a second command) or takes the device type from its inventory.
- The names are the canonical names of the platforms of the registry, so each is a key you can connect with: an IOS XE
  device is `cisco_ios`, never `cisco_xe`, and a Junos device is `juniper_junos`, never `juniper`. With both Huawei
  drivers added, a VRP v8 device matches both signatures and ranks `huawei_vrpv8` (90) above `huawei` (75), without a
  tie.

**Bounds and failures.** Every read is bounded in time and characters, and so is the run; a probe that runs out of
either is judged as far as it got. A device that stays silent, answers with errors or matches nothing gives an empty
result; detection does not throw for it. A failure to connect, to authenticate or to verify the host key throws the
exceptions of every other operation, and a cancellation surfaces as `OperationCanceledException`. No message holds
device text.

**Detectable platforms.** The signatures are part of the platform descriptions of the vendor packages
(`GoldBull.NetTiller.Drivers.<Package>`), so a row applies only while the driver of its platform is registered.
`AddDefaultDrivers` registers 13 of the 15 platforms of the table, all but the experimental `huawei` and
`huawei_vrpv8`, whose signatures come with their own verbs ([section 7.4](07-driver-catalogue.md#74-experimental-drivers));
`AddNetTiller` alone registers none of them.

| Platform (result name) | Package | Source and command | Signature (letter case never matters; `^` is the start of a line) | Priority |
|---|---|---|---|---|
| `arista_eos` | `Arista` | `show version` | The word `Arista` or the word `vEOS` anywhere in the reply, as a whole word (not continued by a letter, digit or underscore on either side) | 90 |
| `cisco_asa` | `Cisco` | `show version` | The text `Cisco Adaptive Security Appliance`, or `Cisco ASA` as whole words (the name of the virtual appliance continues the word, so its banner does not match) | 90 |
| `cisco_ios` | `Cisco` | `show version` | One of the three software banners of the family: `Cisco Internetwork Operating System Software`, `Cisco IOS Software` or `Cisco IOS XE Software` (the IOS XR banner is not one of them) | 90 |
| `cisco_nxos` | `Cisco` | `show version` | The text `Cisco Nexus Operating System`, or the whole word `NX-OS` | 90 |
| `cisco_xr` | `Cisco` | `show version` | The text `Cisco IOS XR` | 90 |
| `fortinet` | `Fortinet` | `get system status` | The text `FortiGate` or `FortiOS` (the names of the other Fortinet products do not match) | 90 |
| `frr` | `Frr` | login text | `Hello, this is FRRouting` | 90 |
| `frr` | `Frr` | `show version` | `^FRRouting\s+\d` | 90 |
| `huawei` | `Huawei` | `display version` | The text `Huawei Versatile Routing Platform Software` or `VRP (R) software`, which every VRP release prints | 75 |
| `huawei_vrpv8` | `Huawei` | `display version` | The banner `VRP (R) software, Version 8`, where the 8 is not followed by another digit (`8.150` matches, `80` is another release) | 90 |
| `juniper_junos` | `Juniper` | `show version` | Any of: a line that starts with `Junos:` (nothing before it, not even a blank); the package text `JUNOS OS Kernel` or `JUNOS Software Release`; a line on which the word `JUNOS` is followed, after some text, by the word `Software` (the two words next to each other do not match) | 90 |
| `linux` | `Linux` | `uname -a` | the kernel line: it starts with `Linux` (no blank before it), then a host name and a release that begins with a digit | 75 |
| `mikrotik_routeros` | `MikroTik` | `/system resource print without-paging` | A line `version:` whose value starts with `7.` (RouterOS 7), followed within at most 40 lines by a line `platform:` with the whole word `MikroTik`; each field may follow blanks. Neither line alone is evidence (a Linux kernel line and the version line alone do not match), and a version of another series does not match because the pattern asks for `7.` | 90 |
| `nokia_srl` | `Nokia` | login text | `Welcome to the Nokia SR Linux CLI` | 90 |
| `nokia_srl` | `Nokia` | `show version` | `^OS\s*:\s*SR Linux` | 90 |
| `paloalto_panos` | `PaloAlto` | `show system info` | The `model:` row, separated by at least one blank or tab from a model name that starts with `PA` | 90 |
| `vyos` | `Vyos` | login text | The greeting `Welcome to VyOS!` | 90 |
| `vyos` | `Vyos` | `show version` | A line that starts with `Version:`, then at least one blank or tab and the whole word `VyOS` | 90 |

`generic` has no signature and cannot be detected. A platform whose driver is not added gives no candidate: without
the VyOS driver, for example, a VyOS shell that answers `uname -a` is reported as `linux` when the Linux driver is
added.

`linux` and `huawei` score 75 and the other signatures 90: a VyOS shell also answers `uname -a`, and a VRP v8 device
also prints the banner of every VRP release. A run stops at the first 90 by default, so a VyOS router is normally reported as
`vyos` alone: its greeting at login ends the run before any command, and without a greeting `show version` is sent
before `uname -a`. Both candidates, `vyos` (90) above `linux` (75), appear only when both drivers are added, the router
printed no greeting and the run is hinted with `linux`, so that `uname -a` goes first. The patterns are written so that
neither the echo of the command nor the prompt can match.

**The default method and the DI client.** `DetectDeviceTypeAsync` is a **default interface method** of
`INetTillerClient`, so an implementer compiles without a source change, but the default does not detect: it returns a task
that fails with a `NotSupportedException` ("This client does not support device type detection. Use the client that
AddNetTiller registers, or implement DetectDeviceTypeAsync."). The client of `AddNetTiller` implements the method: it opens a
generic session of its credential domain (the device type of the target, else `NetTillerOptions.DeviceType`, becomes the
hint) and runs the `IDeviceTypeDetector` of the domain, which by default is
`SignatureDeviceTypeDetector` built over the driver registry that every credential domain shares, so platforms added with
`ConfigureDrivers` are detectable at once. Detection passes the operation filters and takes a lease
like any other operation (kind `DeviceOperationKind.DetectDeviceType`, no command counted).

**The Enter key of a detection session.** The session is generic and does not know the platform yet, so it writes the Enter
sequence of the first of these that exists: the value of the target (`DeviceTarget.EnterSequence`, which an inventory entry
carries); the value of the domain for the hint (the entry of `NetTillerOptions.EnterSequences` for the hint, else
`NetTillerOptions.EnterSequence`); the Enter sequence of the hinted driver, which includes a setting made with
`UpdateEnterSequence`; otherwise a line feed. With no hint and no setting a router that needs a carriage return is not
detected, because a probe that retried with another sequence would cost a read timeout and send a stray Enter to every
other device: name the device type of the target, or set the Enter sequence of the host or the domain
([Enter sequence](03-options.md#enter-sequence)).

`IDeviceTypeDetector` (`DetectAsync(session, hintedDeviceType, options, ct)`) is the replaceable part: an implementation
must not write a line that changes the configuration, must bound its own time and output, and must not put device text
in an exception message. The detector is an exclusive seam of the credential domain: `AddNetTiller` selects
`SignatureDeviceTypeDetector` for the default domain when the application registered none (a default group of
`NetTiller.Core`, listed in the catalog under the owner `GoldBull.NetTiller.Core`; `RemoveDefaults()` leaves it and no verb
removes it, see [default groups](02-projects-and-packages.md#default-groups)), `UseDeviceTypeDetector<T>()` selects your own for the
domain (the call replaces the one the domain had, and the catalog records the replacement as information), and
`UseSignatureDetector()` selects the built-in one again. A keyed
domain that selected none uses the detector of the default builder. A detector that the application registered in the
service collection before `AddNetTiller`, without a service key, is kept, and the catalog then has no entry for the built-in one.
One that is registered directly in the collection after `AddNetTiller` is the one the container uses (the last registration
wins), but the feature log sees only the builder methods, so the catalog goes on listing the built-in detector; use
`UseDeviceTypeDetector<T>()` when the catalog is to show the detector in force.

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .UseDeviceTypeDetector<InventoryDetector>();   // recognizes devices by other means
```

**Verification status.** The `linux` signature runs against an OpenSSH container in the Docker tier, hinted and
unhinted. The ContainerLab tier ([section 13](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#13-testing)) detects live VyOS, FRR and Nokia SR Linux nodes without a
hint: each is found and no other platform scores (for VyOS there is no `linux` candidate, because the banner ends the
run before `uname -a` is sent). The unit tests of the detector replay the text that those three platforms printed,
captured through a generic session. The `mikrotik_routeros` signature is verified against the listing of
`/system resource print` as captured from RouterOS 7.23.8 (the standard output of an exec request and the listing an
interactive session printed, whose lines are padded with blanks), replayed by the detector tests; the live RouterOS class does
not run detection, so no live node ran it, and the listing was not captured at the login without options that a detection session uses. The probe names `without-paging` because a detection session logs in without the login options of the
platform ([section 7.1](07-driver-catalogue.md#71-platform-notes-and-quirks)), so the default terminal would page the listing at 24 rows.
The signatures of every other platform are verified against scripted devices (an
in-process SSH server that plays the platform); a real device can differ (a banner, a localized reply, a paged
`show version`). Tests in `test/nettiller/Drivers/Detection` pin which candidates appear, and in which order, for subsets
of the Linux, FRRouting, VyOS and Nokia SR Linux drivers, and that the order in which drivers are added changes nothing.
