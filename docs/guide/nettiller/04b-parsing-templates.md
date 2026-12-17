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
  ([the seams](02b-seams-and-a-host.md#the-seams)). There is one engine for each format for the **whole container**, because parsing holds no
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

Each directory and pack source is a template library ([`textextract/08-public-api.md` section 8.7](../textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)):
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
`v9.3.0`, and are embedded in the vendor packages ([section 7, Vendor packages](07a-driver-catalogue.md#vendor-packages)): 549 templates and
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
`AddDefaultTemplates()` and `RemoveDefaultTemplates()` ([the umbrella package](02a-layering-and-feature-model.md#the-umbrella-package)):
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

Moved to [Parsing and detection: matching, shipped templates and suggestions](04c-parsing-matching-and-results.md#matching-platform-names-and-results).

#### Shipped templates and conformance

Moved to [Parsing and detection: matching, shipped templates and suggestions](04c-parsing-matching-and-results.md#shipped-templates-and-conformance).

#### Suggesting a template from a sample (`TemplateSuggester`)

Moved to [Parsing and detection: matching, shipped templates and suggestions](04c-parsing-matching-and-results.md#suggesting-a-template-from-a-sample-templatesuggester).

#### The structured chain and comparisons

Moved to [Parsing and detection: the structured chain, comparisons and device type detection](04d-structured-chain-and-detection.md#the-structured-chain-and-comparisons).

### 4.5 Device type detection

Moved to [Parsing and detection: the structured chain, comparisons and device type detection](04d-structured-chain-and-detection.md#45-device-type-detection).
