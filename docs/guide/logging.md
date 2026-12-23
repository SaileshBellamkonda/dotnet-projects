# Logging

`Logging.Abstractions` (`src/foundation/Logging/Abstractions/`, namespace `GoldBull.Logging`) and the `LocalizedLoggerMessage`
source generator in `CodeTools` (`src/foundation/CodeTools/Logging/`) give every project compile-time, high-performance log
messages that can be written in the language of the operator who reads them. The generator is the culture-aware counterpart of
the framework's `[LoggerMessage]` generator and is modeled on it; this page is the single source of truth for how it behaves.

- [1. Overview](#1-overview)
- [2. Quick start](#2-quick-start)
- [3. The attribute](#3-the-attribute)
- [4. Message templates](#4-message-templates)
- [5. Translations and neutral messages](#5-translations-and-neutral-messages)
- [6. Cultures](#6-cultures)
- [7. Structured properties and `{OriginalFormat}`](#7-structured-properties-and-originalformat)
- [8. Supported shapes](#8-supported-shapes)
- [9. Null loggers](#9-null-loggers)
- [10. Redacting classified parameters](#10-redacting-classified-parameters)
- [11. What is generated](#11-what-is-generated)
- [12. Helpers in `Logging.Abstractions`](#12-helpers-in-loggingabstractions)
- [13. Event id ranges](#13-event-id-ranges)
- [14. Diagnostics](#14-diagnostics)
- [15. Limits and requirements](#15-limits-and-requirements)
- [16. Where log methods live](#16-where-log-methods-live)
- [17. Moving from `[LoggerMessage]`](#17-moving-from-loggermessage)
- [18. HTTP client logging](#18-http-client-logging)

## 1. Overview

`[LoggerMessage]` bakes one constant template into the assembly and formats values with the invariant culture, so a log line
can be neither translated nor shown with the numbers and dates of the reader's culture. `[LocalizedLoggerMessage]` keeps what
`[LoggerMessage]` is good at (a source-generated method, a cheap disabled path, structured properties) and adds:

| Capability | How |
|---|---|
| Per-culture messages | Translations live in `.resx` files whose name ends in a culture (`Messages.de.resx`) and are baked into the generated code at compile time. |
| Per-culture values | Numbers, dates and enumerations are formatted with the culture chosen when the log call is made. |
| Redaction | A parameter classified with a `Microsoft.Extensions.Compliance` attribute is redacted before it reaches any provider. |
| Null-tolerant loggers | A generated method does nothing when its logger is `null`. |

The generator never calls `LoggerMessage.Define`; every method gets a private state struct that renders the message lazily and
exposes the structured properties. See [§11](#11-what-is-generated).

## 2. Quick start

Contributor material, moved to `docs/dev/logging.md`.

### Outside this repository

The generator ships as the analyzer package `GoldBull.CodeTools`; the attribute and the runtime helpers the generated code calls are in
`GoldBull.Logging.Abstractions`. A project that is not built from this repository references both, at the same version, instead of
setting `UseLogging`:

```xml
<ItemGroup>
	<PackageReference Include="GoldBull.CodeTools" Version="<version>" PrivateAssets="all" />
	<PackageReference Include="GoldBull.Logging.Abstractions" Version="<version>" />
</ItemGroup>
```

- `GoldBull.CodeTools` is a development dependency: its assembly lives in `analyzers/dotnet/cs`, it has no `lib/` and declares no
  dependencies, and `PrivateAssets="all"` keeps it out of the dependencies of a package the project itself produces. A library
  that is packed must therefore reference `GoldBull.Logging.Abstractions` directly, as above, or its consumers miss the runtime half.
- The package carries the `AddResxFilesAsLogMessageSources` target (`build/GoldBull.CodeTools.targets`), the same one `UseLogging`
  switches on in this repository: it hands the project's embedded `.resx` files to the generator ([§5](#5-translations-and-neutral-messages)).
  Set `<SkipAddResxFilesAsLogMessageSources>true</SkipAddResxFilesAsLogMessageSources>` to opt out and add the files as
  `AdditionalFiles` yourself.
- `GoldBull.Logging.Abstractions` brings `Microsoft.Extensions.Logging`, the `ILogger` alias and `GoldBull.Logging` into the project as
  global usings through its `build/` props, as it does inside this repository, so the snippets of this page compile without `using` lines.

Then declare a `partial` method, whose body the generator writes, and call it:

```csharp
internal static partial class EngineLog
{
	[LocalizedLoggerMessage(1001, LogLevel.Warning, "Pump '{Name}' failed after {Elapsed:N1} ms.", EventName = "PumpFetchFailed")]
	public static partial void PumpFetchFailed(ILogger? logger, string name, double elapsed, Exception exception);
}

// at the call site
EngineLog.PumpFetchFailed(logger, "inbox", 12.5, exception);
```

A translation is an entry named `EngineLog.PumpFetchFailed` in a `.resx` file whose name ends in the culture
(`Messages.de.resx`), see [§5](#5-translations-and-neutral-messages).

## 3. The attribute

`LocalizedLoggerMessageAttribute` has the same constructors and properties as `LoggerMessageAttribute` (so a rename compiles),
plus `ResourceKey`.

| Constructor | Notes |
|---|---|
| `()` | everything through named properties |
| `(int eventId, LogLevel level, string message)` | `message` is the neutral template |
| `(LogLevel level, string message)` | the event id is derived from the event name or the method name |
| `(LogLevel level)` | no message in the attribute: the neutral template is read from a `.resx` file ([§5](#5-translations-and-neutral-messages)) |
| `(string message)` | the level must come from a `LogLevel` parameter |

The message is optional in every form. An attribute that sets none (no `message` argument and no `Message =`) leaves the neutral
template to the `.resx` entry of the method's resource key in a file without a culture; an explicit `""` is a message, an empty one.

| Property | Unset behavior | Meaning |
|---|---|---|
| `EventId` | derived | The numeric id. Derived ids use the same non-randomized FNV-1a hash of the event name (else the method name) as the framework generator, so converting a method keeps its id. Explicit ids are checked for duplicates per type ([GBLOG017](#14-diagnostics)). |
| `EventName` | method name | The name of the `EventId`. |
| `Level` | taken from a `LogLevel` parameter | A fixed level. |
| `Message` | read from a `.resx` file | The neutral template, used when no translation matches the culture. Without it, the entry for the resource key in a `.resx` file without a culture is the neutral template; with neither, the method is a build error ([GBLOG028](#14-diagnostics)). |
| `SkipEnabledCheck` | `false` | Omits the generated `IsEnabled` check. |
| `ResourceKey` | `{TypeChain}.{Method}` | The name of the `.resx` entry that holds the message and its translations. |

Besides the attribute, the **signature** says how the method is wired:

| Parameter | Role |
|---|---|
| first `ILogger` (or a type convertible to it) | the logger; an instance method without one uses the type's single `ILogger` field or primary-constructor parameter |
| first `Exception` | the exception passed to the logger (not a template argument unless the template names it) |
| first `LogLevel` | the level, when the attribute sets none |
| first `CultureInfo` | overrides the log culture for this call, unless a placeholder names it |
| `IRedactorProvider` | supplies the redactors for classified parameters ([§10](#10-redacting-classified-parameters)) |
| any other | a template argument |

The logger, level, exception, culture and redactor-provider parameters are *special*: they are not template arguments unless the
template names them. Naming the culture or the redactor provider is an error ([GBLOG015](#14-diagnostics)). Naming the logger, the
level or the exception is accepted with a warning ([GBLOG016](#14-diagnostics)), as the framework's generator does, so a method moved
over from `[LoggerMessage]` keeps compiling: the parameter is rendered in the message and keeps its role.

## 4. Message templates

A template is text with `{Name[,alignment][:format]}` placeholders, as in a .NET composite format string, but with names:

- `{{` and `}}` write literal braces, also in a message that has no placeholder: the framework logs a message without arguments
  exactly as written, doubled braces and all, and the generated code does not copy that.
- The name is matched to a parameter case-insensitively; a leading `@` or `$` (structured-logging operators) is allowed and kept.
- `,alignment` is an integer, negative to left-align: `{Name,-8}`.
- `:format` is the format string handed to the value; it may contain `:` (`{Time:HH:mm}`) but not braces.
- A placeholder may repeat; positional placeholders (`{0}`) are not supported.

A placeholder without a parameter is an error ([GBLOG013](#14-diagnostics)); a parameter no placeholder uses is a warning
([GBLOG014](#14-diagnostics)). With an empty message neither check applies. A neutral template read from a `.resx` file gets
the same checks (reported at the method; a malformed one at the entry, [GBLOG027](#14-diagnostics)).

Values render as the framework's `LoggerMessage.Define` path does: `null` as `(null)`, a collection as `[a, b, c]` (a `null`
item as `(null)`), everything else with its alignment and format using the **captured culture** ([§6](#6-cultures)).

## 5. Translations and neutral messages

The generator reads **every `.resx` file the project embeds** at build time (`UseLogging` passes the project's `EmbeddedResource`
`.resx` items to the compiler as additional files, through the `AddResxFilesAsLogMessageSources` target of `src/foundation/CodeTools/build/Project.targets`, which also ships in the `GoldBull.CodeTools` package; a file that the project removes from `EmbeddedResource` is not seen). A file's *name* says what it holds, an entry's *name* says
whether it is a log message:

| File name | Kind | Holds |
|---|---|---|
| `Name.<culture>.resx` where `<culture>` is a real culture (`Messages.de.resx`, `Sub/Strings.fr-FR.resx`, `Texts.zh-Hans-CN.resx`) | translations | the text of a method for that culture |
| `Name.<text>.resx` where `<text>` looks like a culture but is not one (`Messages.zz.resx`, `Messages.xx-YY.resx`, `Messages.deu-DE.resx`) | misspelled culture | nothing: it is reported if it holds a log message ([GBLOG024](#14-diagnostics)) |
| anything else (`Messages.resx`, `de.resx`, `Resources.Home.resx`) | neutral | the neutral text of a method that has no `Message` in its attribute |

- **Real culture.** Only the last dotted segment before `.resx` counts, and only when something precedes it. It is a culture when
  the host runtime lists it in `CultureInfo.GetCultures(CultureTypes.AllCultures)`, the list the SDK uses to decide which files
  become satellite assemblies. `CultureInfo.GetCultureInfo("zz")` succeeds on ICU hosts, so it is not used. A host in invariant
  globalization mode lists no cultures: names are then only checked for their shape and [GBLOG029](#14-diagnostics) says so.
- **Short last segments.** A last segment of two or three letters is shaped like a language code, so `Strings.app.resx` or
  `Texts.ui.resx` is a *misspelled culture*, not a neutral file, and holds no neutral text; name such a file `StringsApp.resx`
  or `Texts.Ui.Resources.resx`, or give it a longer last segment. A segment of four letters or more (`Resources.Home.resx`) is
  part of the base name.
- **Entry name = resource key.** The method's *resource key* is `ResourceKey` if set, otherwise the declaring type, any enclosing
  types and the method name, joined by dots and without the namespace (`EngineLog.PumpFetchFailed`, `Outer.Inner.Method`). Keys
  must be unique in a project ([GBLOG025](#14-diagnostics)); set `ResourceKey` for same-named types in different namespaces,
  overloads, or to keep a key stable across a rename. An entry whose name is no method's key is somebody else's resource (a UI
  string, say) and is ignored without a word, so a project can keep its other resources in the same files.
- **Entry value = template.** A translation may reorder placeholders and use its own alignment and format, but must use the same
  set of placeholder names as the neutral message: an unknown name is an error ([GBLOG022](#14-diagnostics)), an omitted one a
  warning ([GBLOG023](#14-diagnostics)). A malformed template is [GBLOG027](#14-diagnostics).
- **Files of one culture merge**, whatever their names and folders; a key defined twice for one culture is
  [GBLOG026](#14-diagnostics) (only for keys that are a method's key). Unreadable XML is [GBLOG020](#14-diagnostics).
- Only plain `<data name><value>` entries count. Embedded files and serialized objects (`type`/`mimetype` attributes) are skipped.

**The neutral message.** The attribute's `Message` wins. A method that sets none takes the entry for its resource key from the
`.resx` files without a culture, and the build fails ([GBLOG028](#14-diagnostics)) when there is no such entry. Files without a
culture are only parsed when some method needs one: with every method carrying a `Message` they are never read.

**Fall back.** A culture without an entry for a method uses the entry of the nearest parent culture that has one (`de-AT` →
`de`, `zh-Hans-CN` → `zh-Hans` → `zh`, found by dropping the last subtag of the name), and finally the neutral message. This is
resolved at compile time; at run time the generated code picks the best culture of the declaring type by the same rule.

**Embedded and baked.** The `.resx` files stay `EmbeddedResource` items: the SDK still builds the satellite assemblies for the
culture files, and application code can still read them with a `ResourceManager`. The generated log code never does. It carries
the texts as string constants, checked at compile time, so replacing or removing a satellite assembly cannot change a log message,
there is nothing to load, and the code stays trim- and AOT-friendly. Changing a message means rebuilding the library.

**Why the generated code does not use a `ResourceManager`.** Reading the satellite assemblies at run time works, and it is
trim- and AOT-safe (measured with real NativeAOT, trimmed and single-file publishes), but it was rejected for two reasons:

1. *The text could change after the build.* A satellite assembly can be replaced on its own. One built later (assembly named
   `<Library>.resources`, resource `<base name>.<culture>.resources`) loads without rebuilding the library: dropped next to a
   framework-dependent or self-contained application, or added through a NuGet translation pack in any deployment (single-file and
   NativeAOT take it at publish time, so the application is republished). .NET 10 does not insist that its version or strong name
   match the library's. Nothing checks that such a replacement keeps the placeholders of the method, so a log message could change
   or break after the compiler validated it. The reverse happens too: `SatelliteResourceLanguages` silently drops
   package-delivered satellites (including the library's own translations in a consumer that sets it to `en`), and
   `NeutralResourcesLanguage` hides a satellite, so the text would depend on how an application is published.
2. *The cost and the exposure at the log call.* A prototype that cached the lookup per culture added no allocation to the hot path
   and cost about 6 to 22 ns per resolve while the culture repeats, but 54 to 111 ns when cultures alternate (the generated
   code: 20 to 40 ns), 5 to 100 µs the first time each method meets each culture (about 470 µs for a culture seen for the first
   time), and a parsed template kept per method and culture; rendering was within noise of the generated code to about 30 %
   slower. The disabled-level path was unchanged. The numbers come from a prototype measured on a loaded machine, so only the
   ratios hold. More important than the averages, the replacement text decides how much work a log call does: it is parsed at run
   time and cannot be trusted. `{Name,1000000000}` pads a value to that width, so a run-time parser has to clamp alignments and cap
   the template length, which constants checked at build time never need.

So the cost is small for well-formed text and the decisive reason is the first one: a log message is fixed, and checked, when the
library is built. A change of text is a rebuild of the library.

**Cost.** Every `.resx` file whose name ends in a (possible) culture is parsed once per change, about 1 ms per 200 entries, even
when it holds no log message.

## 6. Cultures

A generated method resolves two cultures when the log call is made, and stores them in its state, so a provider that renders the
message later, possibly on another thread, produces the same text.

| Culture | Chosen from, in order |
|---|---|
| *message culture* (selects the template) | the method's `CultureInfo` parameter → `LogCulture.Current` → `CultureInfo.CurrentUICulture` |
| *format culture* (formats the values) | the method's `CultureInfo` parameter → `LogCulture.Current` → `CultureInfo.CurrentCulture` |

`LogCulture.Current` is process-wide. It starts from the AppContext switch `GoldBull.Logging.Culture` (for example
`"GoldBull.Logging.Culture": "en-GB"` in `runtimeconfig.json`) and can be set in code. Setting it pins every message to one
language regardless of the request or thread culture, which keeps operator-facing logs readable on a server that serves many
cultures. An invalid name, or a culture the runtime cannot create (invariant globalization), is ignored.

**Which providers show it.** A provider that calls the formatter (the console and debug providers, OpenTelemetry's formatted
message) shows the message exactly as rendered with both captured cultures. A provider that renders from the template
(**Serilog, and so the LogMgmt sink**) takes the *template* from `{OriginalFormat}`, which carries the localized text
([§7](#7-structured-properties-and-originalformat)), but formats the *values* with the format provider **it** is given (LogMgmt
passes `CultureInfo.CurrentCulture` of the sink's thread). Pin the format culture with `LogCulture.Current` when the values must
look the same everywhere.

## 7. Structured properties and `{OriginalFormat}`

The state exposes one property per template argument, named as the **neutral** template spells it, plus `{OriginalFormat}`
last. The property names are the same in every culture, so queries on them keep working; `{OriginalFormat}` is the **localized**
template of the culture selected for the call. A translation that spells a placeholder differently (`{orderid}` for `{OrderId}`)
is rewritten in `{OriginalFormat}` to the neutral spelling, because Serilog matches placeholder names to property names
case-sensitively.

A consequence: queries keyed on the template text differ per language.

## 8. Supported shapes

| Shape | Notes |
|---|---|
| `static` method with an `ILogger` parameter | the common case |
| extension method (`this ILogger? logger`) | `logger.LogX(...)` works on a `null` receiver |
| instance method | uses the single `ILogger` field of the type (a base class contributes its non-private fields) or, if there is no field, the single primary-constructor parameter of that type |
| nested types, generic declaring types | every enclosing type must be `partial` ([GBLOG006](#14-diagnostics)) |
| `class`, `struct`, `record`, `record struct` | interfaces are not supported |
| overloads | allowed; give each its own `ResourceKey` |
| `in`, `ref` and `ref readonly` parameters | allowed; the state stores a copy of the value; `out`, `params`, `scoped`, pointer and ref-struct parameters are not ([GBLOG007](#14-diagnostics)) |

A method must be `partial`, `void` and without a body, non-generic, and its name and parameter names must not start with `_`
([GBLOG001](#14-diagnostics) to [GBLOG005](#14-diagnostics), [GBLOG008](#14-diagnostics)).

A primary-constructor parameter is a logger (or a redactor provider) only if its name still reads that parameter inside the method.
When a field or property of another type, or a parameter of the method, has the same name, the generated code would read that one
instead, so the generator leaves the parameter out and says so ([GBLOG035](#14-diagnostics)); the method then has no logger
([GBLOG009](#14-diagnostics)) until one of the two is renamed. A member of the right type with that name, such as the property a
record makes of a positional parameter, hides nothing.

## 9. Null loggers

A generated method guards its logger: `if (logger != null && logger.IsEnabled(level))`. It accepts `ILogger` and `ILogger?`
parameters, a `this ILogger?` receiver, and fields or primary-constructor parameters that are `null`. Code that holds an optional
logger therefore needs neither `NullLogger.Instance` nor `logger?.`. The arguments are not evaluated beyond being passed.

## 10. Redacting classified parameters

A parameter marked with an attribute derived from `Microsoft.Extensions.Compliance.Classification.DataClassificationAttribute`
(`[PhoneNumberData]`, `[EmailAddressData]`, `[IdentifierData]`, `[WebhookUrlData]` from `Compliance.Abstractions`, or your own) is
redacted when the log call is made, *after* the level check, with the redactor the `IRedactorProvider` holds for its
classification. The redacted string goes into the state, so the message, the structured properties and every provider see only
the redacted value; the raw value is never stored.

```csharp
[LocalizedLoggerMessage(LogLevel.Error, "SMS to {PhoneNumber} failed. Status: {Status}.")]
public static partial void SmsFailed(ILogger logger, IRedactorProvider redactors, [PhoneNumberData] string phoneNumber, string status);
```

- The provider is a parameter of type `IRedactorProvider`, or, in an instance method, the single field or primary-constructor
  parameter of that type ([GBLOG030](#14-diagnostics), [GBLOG031](#14-diagnostics)).
- A `null` value stays `null` and renders as `(null)`. A **`null` provider erases the value** (renders an empty string): the
  generator never falls back to logging the raw value.
- A format on a classified placeholder is ignored ([GBLOG034](#14-diagnostics)); the value is converted to text with the format
  culture and then redacted.
- A classification cannot be applied to the logger, exception, level, culture or provider parameter, or to a collection
  ([GBLOG032](#14-diagnostics)); the attribute must have only constructor arguments that are simple constants
  ([GBLOG033](#14-diagnostics)).
- The feature is off in a project that does not reference `Microsoft.Extensions.Compliance.Abstractions`.

Text that is not an argument of a generated method, an exception message for example, is redacted at the call with
`RedactorProviderExtensions.Redact(provider, classification, value)`, which returns `null` for a `null` value:

```csharp
logger.LogException($"Error sending SMS to {redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", exception);
```

See [the compliance and redaction guide](compliance/index.md) for the taxonomy and the redactors.

## 11. What is generated

One file per declaring type (`obj/.../generated/GoldBull.CodeTools/.../<Namespace>.<Type>.LocalizedLog.g.cs` with
`EmitCompilerGeneratedFiles`), named from the metadata name so that a namespace and a nested type can never collide. C# tells
`Log` and `LOG` apart but Roslyn compares file names without regard to case, so when two declaring types differ only in case the
one that sorts first (ordinally) keeps the plain name and the others get `<Namespace>.<Type>.<n>.LocalizedLog.g.cs`, with `n`
counting from 1: the names do not depend on the order of the compiler's trees. For each method:

- the method body, guarded by the null and `IsEnabled` checks, that captures the cultures, resolves the template slot, redacts
  classified arguments and calls `logger.Log(level, eventId, state, exception, State.Format)`;
- a `private readonly struct __{Method}LocalizedLogState : IReadOnlyList<KeyValuePair<string, object?>>` holding the arguments, whose
  `ToString()` renders the template of the captured culture with a `DefaultInterpolatedStringHandler`. The state holds only what
  the method needs: the template slot exists when the method has more than one text (a translation, or a localized
  `{OriginalFormat}` that differs), and the captured format culture and provider exist when some text has a placeholder or an
  argument is redacted. A method whose message has no placeholder and no translation reads no culture at all;
- a summary comment, `Logs <c>message</c> at Warning level.`, for a method the author did not document; the message is escaped and
  kept on one line. A method with its own documentation keeps that alone, because a second summary on the other half of a partial
  method is a compiler warning;
- once per type that has translations, a culture table and a resolver that walks the culture name by dropping the last subtag,
  comparing ordinally and ignoring case, without allocating;
- once per type, a `static readonly DataClassificationSet` for each distinct classification (`__LocalizedLogClassification{N}`),
  shared by every parameter of the type that carries it, however many methods that is.

Everything the generator writes is marked as generated and as not yours: each generated method, the state struct and the culture
resolver carry `[GeneratedCode]`, `[DebuggerNonUserCode]` and `[ExcludeFromCodeCoverage]`; the fields keep `[GeneratedCode]`
alone, because the other two do not apply to fields. With Just My Code on, F11 on a log call steps over the generated code and
the debugger hides its frames (turn Just My Code off to debug the generated code itself), and the generated branches do not
count against the coverage of the project that declares the log methods. Your own partial declaration is never marked: the
attributes go on the members the generator adds, so the type and its hand-written members stay user code.

A disabled level costs one null check and one `IsEnabled` call and allocates nothing. The generated names do not collide with
the framework generator's, so one type may mix `[LoggerMessage]` and `[LocalizedLoggerMessage]` methods. Output is sorted and
deterministic, whatever order the compiler hands over trees and additional files in.

**Why not `LoggerMessage.Define`.** `LoggerMessage.Define` parses the template once, into a `LogValuesFormatter` that the returned
delegate caches, which is cheap, and the framework generator uses it for up to six arguments. It cannot be used here because every
`Format` overload of that formatter calls `string.Format(CultureInfo.InvariantCulture, ...)`: no overload takes a culture or an
`IFormatProvider`, so numbers and dates are always invariant, whatever the reader's culture. Passing pre-formatted strings would
get around that, but then the structured properties are strings and a `:format` in the template means nothing. `Define` also takes
one template per delegate, so a translation would need one delegate per culture, and it stops at six arguments. The generated state
struct gets the same "parse once" at build time instead: the template is already split into literals and typed
`AppendFormatted<T>(value, alignment, format)` calls, so there is nothing to parse or cache at run time, values stay typed and
unboxed in the state, the culture is the one captured at the call, and there is no limit on the number of arguments.

## 12. Helpers in `Logging.Abstractions`

| Member | Purpose |
|---|---|
| `LogExtensions.LogException(this ILogger?, string message, Exception)` | Logs `Exception : {message}` at `Error`. Implemented with the generator itself, so it tolerates a `null` logger; its event id and name are those the former `[LoggerMessage]` version had. |
| `LogExtensions.LogException(this ILogger?, Exception)` | The same, using the exception type name as `{message}`; the exception's own message is written with the attached exception. |
| `LogExtensions.AuditScope(this ILogger?, IReadOnlyDictionary<string, object>? = null)` | Begins a scope with `Audit = true` plus the given properties. |
| `LogCulture` | The process-wide log culture ([§6](#6-cultures)). |
| `LogValueFormatter` | Formatting helpers called by generated code. |

## 13. Event id ranges

A library that reserves blocks of event ids can list them as `LogEventRange(area, first, last)` values (a non-sealed record, so a
library can derive from it to add facts of its own) and let `LogEventRangeValidator` keep them honest in a unit test:

- `Validate(ranges)` checks that the list is sorted by first id, has no overlap and no repeated area.
- `ValidateEventIds(logTypes, ranges)` reads the `[LoggerMessage]` and `[LocalizedLoggerMessage]` attributes of the given types
  and checks that every id is explicit, unique and inside a range, and that every event has a unique name. It uses reflection, so
  it is for test projects only (`[RequiresUnreferencedCode]`).

Both return the violations as strings, so a test can assert on an empty list without a testing-framework dependency. NetTiller
derives its ranges from `LogEventRange` and keeps its own rules (owner, secret-like parameter names) on top.

**NetTiller's blocks.** [`nettiller/10a-instruments-and-logging.md` section 10.3](nettiller/10a-instruments-and-logging.md#103-logging) owns the table of NetTiller's blocks, their ids
and messages. In short: `NetTiller.Core` keeps some blocks for itself (its governance block, 11000-11999, holds among others
11020 `GovernanceCallTimedOut`) and sets others aside for packages, such as the rows of the SSH and Telnet transport
packages. `NetTiller.Resilience` (14000-14099) and the Fortinet (14100-14199) and Cisco (14200-14299) driver packages have
blocks of their own above them, as have `NetTiller.Inventory` (15000-15099), `NetTiller.Inventory.NetBox` (15100-15199)
and `NetTiller.Inventory.Nautobot` (15200-15299). A package outside `NetTiller.Core` names its block as a `LogEventRange` and its test calls
`LogEventBlocks.Check(owner, block)` (`GoldBull.NetTiller.Core.Telemetry`), which returns an empty list and reserves the
block, or returns why it refuses it, in fixed text: the block overlaps one that `NetTiller.Core` keeps, or one that was
reserved earlier in the same process (only exactly the same block of the same owner is accepted again). By convention,
which `Check` does not enforce, new first-party packages take 14000-18999, test packages 19000-19999 and third parties
20000 and above.

**SSH blocks.** The SSH libraries use 17900 to 19099, one block of a hundred ids for each package or layer. The activity
source and meter `GoldBull.Ssh.Protocol` go with 18000-18199, `GoldBull.Ssh.Client` with 18300-18399 and
`GoldBull.Ssh.Server` with 18200-18299. [SSH telemetry and logs](ssh/telemetry.md) has the table of blocks and the names
of every source, meter, span and instrument. The block of call home, 19000-19099, lies in the range that the convention
above gives to test packages.

## 14. Diagnostics

All diagnostics have the category `GoldBull.Logging`. Severity can be changed in `.editorconfig` as usual; warnings reported in C#
source honor `#pragma warning disable`. Ids are not reused: GBLOG021 (an entry matches no method) was removed before the first
release, because a `.resx` file may hold other resources. Every id links to this table (the help link of the descriptor), and the
description an IDE shows next to it is the row below, without the code formatting.

A problem of the message is reported on the attribute (or on the entry of the `.resx` file that holds the message), a problem of a
parameter on the parameter. Source that does not compile gets no diagnostic of the generator at all ([§15](#15-limits-and-requirements)).

| Id | Severity | Meaning |
|---|---|---|
| GBLOG001 | Error | The logging method is not `partial`. |
| GBLOG002 | Error | The logging method does not return `void`. |
| GBLOG003 | Error | The logging method has a body. |
| GBLOG004 | Error | The method name starts with an underscore. |
| GBLOG005 | Error | The logging method is generic. |
| GBLOG006 | Error | The declaring type, or an enclosing type, is not a `partial` class, struct or record, or is a `file`-local type (a generated file cannot complete it). |
| GBLOG007 | Error | A parameter is `out`, `params`, `scoped`, a pointer (or an array of pointers) or a ref struct. |
| GBLOG008 | Error | A parameter name starts with an underscore. |
| GBLOG009 | Error | There is no logger: no `ILogger` parameter, and no single `ILogger` field or primary-constructor parameter. |
| GBLOG010 | Error | The type has more than one `ILogger` field or primary-constructor parameter. |
| GBLOG011 | Error | No level: the attribute sets none and there is no `LogLevel` parameter. |
| GBLOG012 | Error | The message template is malformed. |
| GBLOG013 | Error | A placeholder has no parameter of that name. |
| GBLOG014 | Warning | A parameter is not used by any placeholder. |
| GBLOG015 | Error | The template names the culture or the redactor-provider parameter, which cannot be template arguments. |
| GBLOG016 | Warning | The template names the logger, level or exception parameter: the message renders it as an argument, and it is still used as the logger, the level or the exception. |
| GBLOG017 | Warning | An explicit event id is used by more than one method of the type. |
| GBLOG018 | Warning | An event name is used by more than one method of the type. |
| GBLOG019 | Error | `System.Runtime.CompilerServices.DefaultInterpolatedStringHandler` is not available in the referenced framework. |
| GBLOG020 | Warning | A `.resx` file that holds translations, or the neutral text of a method with no message, cannot be read (invalid XML). |
| GBLOG022 | Error | A translation uses a placeholder the neutral message does not have. |
| GBLOG023 | Warning | A translation omits a placeholder of the neutral message. |
| GBLOG024 | Warning | An entry that is the message of a logging method sits in a `.resx` file whose name ends in something shaped like a culture that is not one (`Messages.deu-DE.resx`, `Messages.zz.resx`); the entry is ignored. |
| GBLOG025 | Error | Two methods share a resource key. |
| GBLOG026 | Error | A key is defined more than once for one culture. |
| GBLOG027 | Error | A translation, or a neutral text read from a `.resx` file, is not a well-formed template. |
| GBLOG028 | Error | A logging method has no message: the attribute sets none and no `.resx` file without a culture has an entry for its resource key. |
| GBLOG029 | Warning | The runtime knows no cultures (invariant globalization), so file names could only be checked for the shape of a culture name. |
| GBLOG030 | Error | A classified parameter has no `IRedactorProvider`. |
| GBLOG031 | Error | The type has more than one `IRedactorProvider` field or primary-constructor parameter. |
| GBLOG032 | Error | A classification is applied to a parameter that cannot carry one. |
| GBLOG033 | Error | The classification attribute is not supported (several attributes, named arguments, or a non-constant argument). |
| GBLOG034 | Warning | A format is given for a classified placeholder and is ignored. |
| GBLOG035 | Info | A primary constructor parameter of the right type is not used as the logger or the redactor provider, because a member of another type or a parameter of the method has the same name and hides it inside the method. |
| GBLOG036 | Error | A framework type the generated code needs (`ILogger`, `LogLevel`, `Exception`, `CultureInfo`, `IEnumerable`) is not referenced, or is declared in more than one referenced assembly and in none of the project's own source. |
| GBLOG037 | Error | The project is compiled with a C# language version older than the generated code needs (C# 9). |
| GBLOG038 | Warning | The message starts with a level word (`INFO:`, `WARN:`, `ERROR:`, `DEBUG:` and the like), which every provider already records as the level. |
| GBLOG039 | Warning | A template argument has a type that does not override `ToString` (no `IFormattable`, enum, collection or record), so the message shows its type name. |

The framework's own generator has a few diagnostics this one deliberately lacks. `SYSLIB1021` (inconsistent placeholder casing) and
`SYSLIB1023` (more than six arguments) are declared there and never reported, so they were not copied. A method that should be `static`
(`SYSLIB1009`) and a parameter that allows a ref struct (`SYSLIB1011`) belong to features of the framework's generator that this one
does not have: it supports instance methods without a static requirement, and it has no generic logging methods. An empty message with
no arguments is legal here (an exception alone is a fine log entry), so there is no counterpart to the framework's empty-method check.

## 15. Limits and requirements

- ⚠️ **Compiler.** `CodeTools` is compiled against the Roslyn 4.4 API (the same floor as the framework's own logging generator), so
  it loads in any compiler from the .NET 7 SDK (Visual Studio 17.4) on. A generator compiled against a newer Roslyn than the host compiler does not load
  (CS9057) and every generated method then fails with CS8795; this is why `Microsoft.CodeAnalysis.CSharp` has two central
  versions in `Directory.Packages.props`.
- **Framework.** The generated code uses `DefaultInterpolatedStringHandler` (.NET 6 or later). The solution targets .NET 10 only.
- **Language version.** A logging method is a `partial` method with an accessibility modifier and the generated code is written for C# 9 or later; an older language version gets [GBLOG037](#14-diagnostics) on each method instead of errors in the generated file. A type the generated code needs (`ILogger`, `LogLevel`, `Exception`, `CultureInfo`, `IEnumerable`) that is not referenced, or that two references declare, gets [GBLOG036](#14-diagnostics). The framework types are looked up once per compilation.
- ⚠️ **Source that does not compile** is left to the compiler: a parameter without a name, an unresolved type, and an attribute that does not bind (a level that is not a `LogLevel`, no constructor that fits) get no diagnostic of the generator.
- **Package.** `GoldBull.CodeTools` is `netstandard2.0` and runs in the compiler, so a consuming project needs the .NET 7 SDK or later but
  targets .NET 6 or later (for `DefaultInterpolatedStringHandler`) and `GoldBull.Logging.Abstractions`; see [§2](#outside-this-repository).
- ⚠️ **Not supported:** generic logging methods, interface declaring types, `file`-local declaring types, `out`/`params`/`scoped`/pointer/ref-struct parameters,
  positional placeholders, run-time loading of translations.
- **Mixing generators** is fine: `[LoggerMessage]` methods keep working next to `[LocalizedLoggerMessage]` ones. The existing
  `[LoggerMessage]` methods were not migrated; `NetTillerLogHygieneTests` still reflects on `LoggerMessageAttribute`.

## 16. Where log methods live

Contributor material, moved to `docs/dev/logging.md`.

## 17. Moving from `[LoggerMessage]`

1. Add `<UseLogging>true</UseLogging>` to the project (a project that used `UseTelemetry` for its logging helpers replaces it; the property is gone together with the `Telemetry` project). Outside this repository, reference the two packages instead ([above](#outside-this-repository)).
2. Rename the attribute; every constructor and property is the same. Keep explicit event ids; derived ids are unchanged.
3. Optionally make the logger `ILogger?` and drop null-conditional calls at the call sites.
4. Add `.resx` files named for the culture (`Messages.de.resx`) for the languages you need; build, and read the `GBLOG02x` warnings.
   The message may move out of the attribute into a `.resx` file without a culture ([§5](#5-translations-and-neutral-messages)).

## 18. HTTP client logging

The default loggers of `IHttpClientFactory` write the values of request and response headers into the structured state of their
records (at `Trace`), and the path of the address into their message. Redacting a header (`RedactLoggedHeaders`) changes the message
text only, so a sink that reads the state, such as Serilog or OpenTelemetry, still receives a bearer token or an API key. The
`GoldBull.Http` package therefore ships its own logger, and the libraries apply it to the HTTP clients that carry a credential.

### 18.1 What a record holds

`UseCredentialSafeLogging(bool includePath = true)` on an `IHttpClientBuilder` replaces every logger of the client by one that
writes a single record per request (per attempt, when a retry handler is installed):

| Written | Never written |
|---|---|
| the method, the scheme, host and port, the path (only with `includePath`), the status code, the elapsed milliseconds | headers, the query string, the user info of the address, bodies, the message of an exception |

A send that fails (no response) logs at `Warning` with the *type* of the exception only; a completed request logs at `Information`
whatever the status. The category is `System.Net.Http.HttpClient.{name}.Request` (`Default` when the builder has no name, as under
`ConfigureHttpClientDefaults`), so a host filter on `System.Net.Http.HttpClient` still applies. The default `LogicalHandler` and
`ClientHandler` records of these clients no longer exist.

Pass `includePath: false` when a secret can sit in the path: the record then holds the scheme, host and port only.

### 18.2 Which clients use it

| Client | Logging |
|---|---|
| The client registered by `AddJsonHttpClient`, so the JSON HTTP workflow steps and DTFx activities | safe logger, path kept |
| The client of `AddOAuth2TokenHandler` and its token client | safe logger on both |
| The four ServiceNow registrations (`AddServiceNowApiClient`, `AddServiceNowTableApiClient`, `AddServiceNowImportApiClient`, `AddServiceNowAttachmentApiClient`) | safe logger, path kept |
| The clients of `AddUiApiClient` (the signed-in user's token) | safe logger, applied by the first registration of an API |
| The clients of `AddWorkflowApiClient`, `AddWorkflowAdminApiClient` and `AddWorkflowApprovalApiClient` (the caller's bearer token) | no record at all; each registration call removes the loggers again |
| Slack, Teams and Webhook notifications | no record at all: the token sits in the path or the header |

A library applies the logger once per client name. It replaces the loggers a host added to that name earlier, those of
`ConfigureHttpClientDefaults` included; a logger the host adds afterwards stays.

### 18.3 Opting out

Call `AddDefaultLogger()` on the client's builder **after** the library's registration to bring the factory's default records back:

```csharp
services.AddServiceNowTableApiClient("sn", "servicenow")
        .AddHttpClient("servicenow")   // the library's registration is done; now the host's choice
        .AddDefaultLogger();
```

The default records then carry header values in their state at `Trace`, the path in their message and, when `DOTNET_SYSTEM_NET_HTTP_DISABLEURIREDACTION`
is set, the query string. Do it only when no credential travels on that client, or when no sink writes the state. A second registration of the
same client name by the library does not undo the opt-out. To use your own logger instead, add it with `AddLogger` after the library's call.

### 18.4 The OAuth2 token request

The token request of `AddOAuth2TokenHandler` carries the client secret in its body or, with `BasicAuthHeader`, in the `Authorization` header.
Without `OAuth2ClientOptions.HttpClientName` it is sent through a client of its own, named `GoldBull.Http.OAuth2Token`
(`OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME`), which the registration creates with the safe logger. **Breaking:** the request no longer goes through
the unnamed client, so a proxy, certificates or other settings a host put on the unnamed client do not apply; configure the named client
instead. A token client you name in `HttpClientName` is known only at run time: call `UseCredentialSafeLogging()` on it yourself,
or the factory's default records will carry the credentials.

### 18.5 Blazor WebAssembly

`Ui` references `GoldBull.Http` for the logger of the `AddUiApiClient` clients, so a browser application downloads that assembly as well: about 26 KB
more uncompressed in the Workflow WebAssembly app, and no new trim warning. The browser clients log safely too; see
[the Blazor WebAssembly render mode](ui/webassembly.md) for how a browser calls its APIs.

### 18.6 What the library cannot protect

- **Clients your application owns.** Apply the logger to each, or set it host-wide:
  `services.ConfigureHttpClientDefaults(builder => builder.UseCredentialSafeLogging())` (their records use the category `System.Net.Http.HttpClient.Default.Request`).
  The clients of the libraries keep their own logger, whichever is registered later.
- **Twilio.** The application supplies the `ITwilioRestClient`. If it builds it on a factory client, that client logs like any other: apply the
  logger to it.
- **Vonage.** The Vonage SDK has its own logger, silent until an application calls `Vonage.Logger.LogProvider.SetLogFactory`. Once it is set, the SDK
  writes the recipient number and the message text at `Debug` (probed for SMS at least; voice calls are not probed). Do not enable it at
  `Debug` in production, or keep its output out of shared sinks.
- **Other SDK clients** (Plivo, Telnyx, Sinch, Graph, Gmail, Notification Hubs) own their HTTP stack, and the libraries wire no SDK logger.
- **Exceptions.** A Refit `ApiException` holds the request message and so the request headers, the bearer token included. The loggers above never
  write an exception message, but a sink that destructures exception objects (`Destructure` in Serilog, for example), or code that logs the exception
  itself, writes the headers. Log `exception.GetType()` or the status code instead of the object where a credential travels.
