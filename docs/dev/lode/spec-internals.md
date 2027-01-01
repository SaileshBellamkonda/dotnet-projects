# Lode: specification internals

Contributor notes behind the Lode specification. The guide chapters state the language for users; this page pins the
contracts that the chapters, the library projects and the conformance corpus share. A change to a contract here is made
together with every chapter, type and vector that depends on it.

## Contracts

### Value kinds

A document is read into a tree of values. Every value has exactly one kind.

| Kind | Content | Written as |
|---|---|---|
| Null | no content | `null` |
| Boolean | true or false | `true`, `false` |
| Integer | whole number of any size | `42`, `1_000`, `0xFF`, `0b1010` |
| Number | decimal number with its digits kept | `19.90`, `1e3`, `@decimal("...")` |
| Float | a non-finite binary64 value | `@f64("...")` |
| String | sequence of Unicode scalar values | a string literal |
| Bytes | sequence of octets | `b"..."`, `x"..."`, `@b64("...")`, `@hex("...")` |
| Timestamp | date, time of day and UTC offset | literal, `@datetime("...")` |
| Date | calendar date | literal, `@date("...")` |
| Time | time of day without offset | literal, `@time("...")` |
| Duration | signed length of time | literal, `@duration("...")` |
| Uuid | 128-bit identifier | `@uuid("...")` |
| IpAddress | IPv4 or IPv6 address | `@ip("...")` |
| Uri | URI reference | `@uri("...")` |
| List | ordered values | `[...]` |
| Map | ordered entries with unique string keys | `{...}`, blocks, the root |
| Tagged | tag name and at most one payload value | `@name`, `@name(payload)` |

### Normalization

The reader turns every literal and every standard tag into one of the kinds above while it reads. After that, nothing
records which spelling the document used:

- `b"Cg=="`, `@b64("Cg==")`, `x"0a"` and `@hex("0a")` are the same Bytes value.
- `30s` and `@duration("0.5min")` are the same Duration value.
- `19.90` and `@decimal("19.90")` are the same Number value.

Tag names are case-sensitive. A standard tag name, matched exactly, is reserved: it never produces a Tagged value and a user type cannot register it. A standard tag
takes exactly one string argument. A missing argument, another payload kind or a string outside the format below is a
diagnostic.

Integer literals normalize to base 10 without digit separators or a leading plus sign, and `-0` becomes `0`. A literal
with a fraction or an exponent is a Number. A Number keeps its digits, including trailing zeros. Only digit separators,
a leading plus sign, the case of the exponent marker, a plus sign and leading zeros in the exponent are normalized (`1E+03` becomes
`1e3`). Binding to `double` or `decimal` is decided by the target type, not by the document.

### Equality

Two values are equal when they have the same kind and the same normalized content. Values of different kinds are never
equal, so the Integer `1`, the Number `1.0` and the String `"1"` are three different values. In one layout and entry
order, equal values have the same canonical form.

| Kind | Rule |
|---|---|
| Null, Boolean, Integer | same value |
| Number | same normalized digits and exponent, so `19.9` differs from `19.90` |
| Float | same value; `nan` equals `nan` |
| String | same code points, with no Unicode normalization |
| Bytes | same octets |
| Timestamp | same date, time, fraction and offset; `Z`, `+00:00` and `-00:00` are one offset |
| Date, Time, Duration | same value |
| Uuid, IpAddress | same bits and, for addresses, same family |
| Uri | same text, compared by code point |
| List | equal elements in the same order |
| Map | same keys with equal values, in any order |
| Tagged | same tag name, and both without a payload or both with equal payloads |

A Tagged value without a payload differs from one whose payload is `null`. A map keeps the order of its entries for
writing, although equality ignores it.

### Standard tags

The argument formats are case-sensitive unless the table says otherwise. The canonical column is what a canonical writer
emits for the value.

| Tag | Kind | String format | Canonical form |
|---|---|---|---|
| `duration` | Duration | see [Durations](#durations) | literal, `1h30min` |
| `datetime` | Timestamp | RFC 3339 `date-time`, `T` required, narrower offsets | literal, `2026-12-12T09:30:00Z` |
| `date` | Date | `yyyy-MM-dd`, years 0001 to 9999 | literal, `2026-12-12` |
| `time` | Time | `HH:mm:ss` with an optional fraction | literal, `09:30:00` |
| `decimal` | Number | a decimal integer, fraction or exponent form, written as a number literal | number literal, or `@decimal("...")` without a fraction or exponent |
| `uuid` | Uuid | 8-4-4-4-12 hexadecimal digits, either case | `@uuid("...")`, lower case |
| `ip` | IpAddress | dotted IPv4 or RFC 4291 IPv6 text | `@ip("...")`, RFC 5952 for IPv6 |
| `uri` | Uri | RFC 3986 URI reference | `@uri("...")`, text unchanged |
| `hex` | Bytes | an even number of hexadecimal digits, either case | `b"..."` |
| `b64` | Bytes | RFC 4648 section 4 base64 with padding | `b"..."` |
| `f64` | Float | `nan`, `inf` or `-inf` | `@f64("...")` |

Additional rules for the formats:

- Timestamps and times carry at most 7 fraction digits. More digits are a diagnostic, never rounded. Trailing zeros in
  the fraction are dropped, and a zero fraction is left out.
- A leap second (`60` in the seconds field) is not accepted.
- An offset lies between `-14:00` and `+14:00`, the range of .NET `DateTimeOffset`. RFC 3339 allows hours up to 23.
- A timestamp needs an offset. The canonical form writes `Z` for a zero offset, including `-00:00`, although RFC 3339
  section 4.3 reads that as an unknown local offset.
- An IPv4 field has no leading zeros. An address has no zone identifier and no prefix length.
- Base64 and hexadecimal arguments contain no whitespace.
- A `decimal` argument allows a leading `+` and `_` between digits, as a number literal does, but not `0x` or `0b`.
- Base64 with non-zero unused bits before the padding is accepted.
- A timestamp whose UTC instant falls outside years 0001 to 9999 does not exist and is rejected like other impossible
  values.

The literals `b"..."` and `x"..."` take the same content as `@b64` and `@hex`.

#### Durations

A duration is an optional `-` followed by one or more components, each a number and a unit: `d`, `h`, `min`, `s` or
`ms`. A day is 24 hours. Components appear from the largest unit to the smallest, each unit at most once. A component
may have a fraction, and the total has to be a whole number of 100 nanosecond ticks. `m` alone is not a unit. The same
syntax is used for the literal and for the `@duration` argument.

A duration is a count of 100 nanosecond ticks in a signed 64-bit integer. The canonical form uses the largest units first and leaves out zero components, so `90min` is written `1h30min`. A
remainder below one millisecond stays on the `ms` component as a fraction. Zero is `0s`.

## API names

These public names are fixed before the code is written. A namespace is the root namespace of the package plus one segment
for each folder. In `GoldBull.Lode` the folders are `Diagnostics` (diagnostics and their codes), `Reading` (the reader, its
options and result, the limits), `Model` (the values), `Writing` (the writer), `Canonical` (the compact writer),
`Interop` (conversion from and to JSON) and `Serialization` (binding to .NET types), with `Serialization/Attributes` and
`Serialization/Converters`.

| Name | Package | Role |
|---|---|---|
| `Utf8LodeReader` | `GoldBull.Lode.Reading` | `ref struct` reader over UTF-8 bytes |
| `LodeWriter` | `GoldBull.Lode.Writing` | writer of the pretty form over `IBufferWriter<byte>` |
| `CompactWriter` | `GoldBull.Lode.Canonical` | writer of the compact form over `IBufferWriter<byte>` |
| `sorted` | `GoldBull.Lode.Writing`, `GoldBull.Lode.Canonical` | constructor argument of both writers, `false` by default; writes map keys in code point order |
| `JsonToLode` | `GoldBull.Lode.Interop` | converts I-JSON to Lode data |
| `LodeToJson` | `GoldBull.Lode.Interop` | converts Lode data to UTF-8 JSON |
| `LodeNode` | `GoldBull.Lode.Model` | document model, including tagged values |
| `LodeLimits` | `GoldBull.Lode.Reading` | host-tunable limits of reading, evaluation, validation and resolution |
| `LodeEvaluator` | `GoldBull.Lode.Expressions` | reads and evaluates a document |
| `LodeEvaluationOptions` | `GoldBull.Lode.Expressions` | options of an evaluation |
| `ILodeImportResolver` | `GoldBull.Lode.Expressions` | loads a document named by `import` |
| `LodeImportResult`, `LodeImportStatus` | `GoldBull.Lode.Expressions` | answer of an import resolver |
| `LodeHostFunctions` | `GoldBull.Lode.Expressions` | registry of `host.` functions |
| `LodeHostFunction` | `GoldBull.Lode.Expressions` | delegate of one host function |
| `LodeDiagnostic` | `GoldBull.Lode.Diagnostics` | one diagnostic |
| `LodeSerializer` | `GoldBull.Lode.Serialization` | `Deserialize<T>`, `Serialize<T>` and `SerializeToNode<T>` over a context |
| `LodeDeserializeResult<T>` | `GoldBull.Lode.Serialization` | `Succeeded`, `Value` and `Diagnostics` of a read |
| `LodeSerializerOptions`, `WriterMode` | `GoldBull.Lode.Serialization` | options of a context: `WriterMode`, `Limits`, `RejectUnknownTags`, `Lenient` |
| `LodeMetadata`, `LodeMember<T>`, `LodeMemberValues` | `GoldBull.Lode.Serialization` | factory and member descriptions that generated code calls |
| `LodeTag`, `LodeRegistryEntry`, `LodeTagSwitch` | `GoldBull.Lode.Serialization` | tags and registry entries of generated code |
| `PrimitiveConverters` | `GoldBull.Lode.Serialization.Converters` | metadata of the built-in scalar types |
| `LodeKeyInfo<TKey>`, `KeyConverters` | `GoldBull.Lode.Serialization.Converters` | metadata of dictionary keys |
| `LodeSerializerContext` | `GoldBull.Lode.Serialization` | base class of generated serializer metadata |
| `LodeTypeInfo<T>` | `GoldBull.Lode.Serialization` | serializer metadata of one type |
| `LodeSerializableAttribute` | `GoldBull.Lode.Serialization.Attributes` | marks a type for generation |
| `LodePolymorphicAttribute` | `GoldBull.Lode.Serialization.Attributes` | marks a polymorphic base type |
| `LodeDerivedTypeAttribute` | `GoldBull.Lode.Serialization.Attributes` | registers a derived type under a tag |
| `LodeDefaultTypeAttribute` | `GoldBull.Lode.Serialization.Attributes` | names the default derived type |
| `ILodeSchemaResolver` | `GoldBull.Lode.Schema` | loads a schema named by `%schema` |
| `FileSchemaResolver` | `GoldBull.Lode.Schema` | resolver for local files |
| `HttpSchemaResolver` | `GoldBull.Lode.Schema` | resolver for `https` addresses; disposable |
| `HttpSchemaResolverOptions` | `GoldBull.Lode.Schema` | policy of the address resolver |
| `LodeSchemaResolveResult`, `LodeSchemaResolveStatus` | `GoldBull.Lode.Schema` | answer of a schema resolver |
| `LodeContent<T>` | `GoldBull.Lode.Http` | `HttpContent` for a Lode body |
| `GetFromLodeAsync`, `PostAsLodeAsync` | `GoldBull.Lode.Http` | `HttpClient` extensions |
| `LodeContentSerializer` | `GoldBull.Lode.Http` | Refit `IHttpContentSerializer` |
| `AddLode` | `GoldBull.Lode.Http` | makes an `IHttpClientBuilder` client speak Lode |
| `LodeHttpException` | `GoldBull.Lode.Http` | failed response, with its diagnostics |
| `LodeLimits.Request` | `GoldBull.Lode.Reading` | default limits of request bodies |
| `IsNewtype`, `ReadAliases` | `GoldBull.Lode.Serialization.Attributes` | members of `LodeDerivedTypeAttribute` |
| `LodeRegistry.lode`, `LodeUpdateRegistry` | `GoldBull.Lode.Generators` | registry file and the MSBuild property that rewrites it |
| `LodeBody<T>` | `GoldBull.Lode.AspNetCore` | request body binding for Minimal APIs |
| `LodeResult<T>`, `LodeResults` | `GoldBull.Lode.AspNetCore` | response result and its factory |
| `AddLode` | `GoldBull.Lode.AspNetCore` | registration of options, limits and metadata |
| `LodeInputFormatter`, `LodeOutputFormatter` | `GoldBull.Lode.AspNetCore.Mvc` | MVC formatters |
| `LodeSchemaOptions.TypeName`, `.SchemaResolver` | `GoldBull.Lode.Schema` | the schema type the program chooses, and the resolver |
| `LodeSchema.ValidateReferencedAsync` | `GoldBull.Lode.Schema` | validates a document against the schema that its `%schema` names |
| `HttpSchemaResolverOptions.ResolveHost` | `GoldBull.Lode.Schema` | host name lookup, replaceable; DNS by default |
| `Utf8LodeReader.Version`, `.Profile` | `GoldBull.Lode.Reading` | values of `%lode` and `%profile` |
| `Utf8LodeReader.SchemaReference`, `.SchemaPin` | `GoldBull.Lode.Reading` | values of `%schema` |
| `LodeAspNetCoreOptions.IncludeDiagnosticExcerpts` | `GoldBull.Lode.AspNetCore` | puts excerpts in problem details; off by default |
| `LodeBody<T>.Diagnostics` | `GoldBull.Lode.AspNetCore` | warnings of the read, such as `GBLD0515` |
| `LodeSchema`, `LodeSchemaLoadResult` | `GoldBull.Lode.Schema` | a loaded schema and the answer of loading one |
| `LodeSchemaOptions` | `GoldBull.Lode.Schema` | options of loading a schema |
| `HttpClientLodeExtensions` | `GoldBull.Lode.Http` | holds the `HttpClient` and response extensions |
| `ReadFromLodeAsync`, `ReadLodeResultAsync` | `GoldBull.Lode.Http` | `HttpResponseMessage` extensions |
| `LodeHttpClientBuilderExtensions` | `GoldBull.Lode.Http` | holds `AddLode` |
| `AspNetCoreLodeServiceCollectionExtensions` | `GoldBull.Lode.AspNetCore` | holds `AddLode` and `WithLodeOptions` |
| `LodeAspNetCoreOptions` | `GoldBull.Lode.AspNetCore` | options of request and response handling |
| `LodeProblemDetails` | `GoldBull.Lode.AspNetCore` | problem result from diagnostics |

`LodeMetadata`, `LodeMember<T>`, `LodeMemberValues`, `LodeTag`, `LodeRegistryEntry`, `LodeTagSwitch`,
`LodeKeyInfo<TKey>`, `KeyConverters` and `PrimitiveConverters` exist for generated code. They carry
`EditorBrowsable(Never)`, so an editor does not offer them.

### Expressions

`Utf8LodeReader` reports `GBLD0301` for a construct of the full profile under either profile. `LodeEvaluator` reads and
evaluates such documents.

```csharp
public static ValueTask<LodeReadResult> LodeEvaluator.EvaluateAsync(
    ReadOnlyMemory<byte> utf8, LodeEvaluationOptions? options = null, CancellationToken cancellationToken = default);

public delegate ValueTask<LodeNode> LodeHostFunction(IReadOnlyList<LodeNode> arguments, CancellationToken cancellationToken);

public void LodeHostFunctions.Register(string name, LodeHostFunction function);

ValueTask<LodeImportResult> ILodeImportResolver.ResolveAsync(
    string reference, string? importingSource, int maxBytes, CancellationToken cancellationToken = default);
```

- `LodeEvaluationOptions` has `Lenient`, `RejectUnknownTags`, `Limits`, `SourceName`, `HostFunctions` and `ImportResolver`.
- `LodeImportResult` is `Loaded(ReadOnlyMemory<byte> content, string source)`, `NotFound` or `Blocked`, with `Status`,
  `Content` and `Source`.
- `LodeImportStatus` is `Loaded`, `NotFound` or `Blocked`.
- `maxBytes` is the least of `MaxDocumentBytes`, `MaxSchemaBytes` for a schema's import and what is left of
  `MaxTotalBytes`. The evaluator checks the length of what comes back.

### Schema

```csharp
public static ValueTask<LodeSchemaLoadResult> LodeSchema.LoadAsync(
    ReadOnlyMemory<byte> utf8, LodeSchemaOptions? options = null, CancellationToken cancellationToken = default);

public ValueTask<LodeReadResult> LodeSchema.ValidateAsync(
    ReadOnlyMemory<byte> utf8, string? sourceName = null, CancellationToken cancellationToken = default);

public ValueTask<LodeReadResult> LodeSchema.ValidateAsync(LodeNode value, CancellationToken cancellationToken = default);

public static ValueTask<LodeReadResult> LodeSchema.ValidateReferencedAsync(
    ReadOnlyMemory<byte> utf8, LodeSchemaOptions options, string? sourceName = null,
    CancellationToken cancellationToken = default);

ValueTask<LodeSchemaResolveResult> ILodeSchemaResolver.ResolveAsync(
    string reference, string? documentSource, int maxBytes, CancellationToken cancellationToken = default);

public FileSchemaResolver(IEnumerable<string> allowedRoots);
public HttpSchemaResolver(HttpSchemaResolverOptions options);
```

- `LodeSchema` has `TypeNames`; `LodeSchemaLoadResult` has `Schema` and `Diagnostics`.
- `LodeSchemaOptions` has `TypeName`, `Limits`, `SourceName`, `ImportResolver` and `SchemaResolver`.
- `LodeSchemaResolveResult` is `Loaded(ReadOnlyMemory<byte> content, string source)`, `NotFound`, `Blocked` or `TooLarge`, with
  `Status`, `Content` and `Source`; `LodeSchemaResolveStatus` has the same four values.
- `HttpSchemaResolverOptions` has `AllowedHosts`, `AllowLoopbackHttp` and `ResolveHost`
  (`Func<string, CancellationToken, ValueTask<IPAddress[]>>`). The constructor throws `ArgumentException` for an allowed
  host that is not a host name or an IP address alone.

### HTTP

```csharp
public static Task<T> GetFromLodeAsync<T>(
    this HttpClient client, string? requestUri, LodeSerializerContext context, CancellationToken cancellationToken = default);

public static Task<HttpResponseMessage> PostAsLodeAsync<T>(
    this HttpClient client, string? requestUri, T value, LodeSerializerContext context,
    CancellationToken cancellationToken = default);

public static Task<T> ReadFromLodeAsync<T>(
    this HttpResponseMessage response, LodeSerializerContext context, CancellationToken cancellationToken = default);

public static Task<LodeDeserializeResult<T>> ReadLodeResultAsync<T>(
    this HttpResponseMessage response, LodeSerializerContext context, CancellationToken cancellationToken = default);

public static IHttpClientBuilder AddLode(this IHttpClientBuilder builder, LodeSerializerContext context);

public LodeContent(T value, LodeSerializerContext context);
public LodeContentSerializer(LodeSerializerContext context);
public LodeHttpException(string message, HttpStatusCode? statusCode, IReadOnlyList<LodeDiagnostic> diagnostics);
```

`LodeHttpException` derives from `HttpRequestException`, also has the three standard exception constructors, and has
`Diagnostics`.

### ASP.NET Core

```csharp
public static IServiceCollection AddLode(
    this IServiceCollection services, LodeSerializerContext context, Action<LodeAspNetCoreOptions>? configure = null);

public static TBuilder WithLodeOptions<TBuilder>(this TBuilder builder, Action<LodeAspNetCoreOptions> configure);

public static LodeResult<T> LodeResults.Ok<T>(T value);
public static LodeResult<T> LodeResults.Create<T>(T value, int statusCode);

public static IResult LodeProblemDetails.FromDiagnostics(IReadOnlyList<LodeDiagnostic> diagnostics);
```

- `LodeAspNetCoreOptions` has `Profile`, `Limits` (default `LodeLimits.Request`), `AllowLargerRequests`, `Lenient`,
  `RejectUnknownTags`, `IncludeDiagnosticExcerpts`, `SerializerContexts` and `MediaTypes`.
- `LodeBody<T>` has `Value` and `Diagnostics`; `LodeResult<T>` has `Value`, `StatusCode` and `ContentType`.
- `LodeInputFormatter` and `LodeOutputFormatter` have parameterless constructors.

## Diagnostics

### Code ranges

Codes have the form `GBLDnnnn`. A code keeps its meaning and is never reused. The first two digits give the group.

| Range | Group |
|---|---|
| GBLD00xx | encoding and limits |
| GBLD01xx | lexical |
| GBLD02xx | syntax |
| GBLD03xx | data model |
| GBLD04xx | expressions |
| GBLD05xx | schema and validation |
| GBLD06xx | lint |
| GBLD07xx | source generator |

The guide holds the catalogue of single codes, and the core library holds one constant per code.

### Diagnostic shape

`LodeDiagnostic` is a `readonly record struct` with these members.

| Member | Meaning |
|---|---|
| `Code` | `GBLDnnnn` |
| `Severity` | `Info`, `Warning` or `Error` |
| `Message` | English text from the message template of the code |
| `Line` | 1-based line, `0` when not applicable |
| `Column` | 1-based column in UTF-16 code units, `0` when not applicable |
| `ByteOffset` | 0-based offset into the UTF-8 input, `-1` when not applicable |
| `Excerpt` | at most 80 UTF-16 code units from the position to the end of its line, possibly empty |
| `Path` | data path such as `routes[0].path`, when known |
| `Source` | name of the document or schema, when known |

Only an `Error` makes an operation fail. The excerpt is cut to its bound without splitting a surrogate pair, so a
diagnostic never echoes a large part of an untrusted document. Control characters, bidi controls, U+2028 and U+2029 are
replaced by `?`.

## Versions

The directives are `%lode`, `%profile` and `%schema`, all of version 1.0. A document may start with a header `%lode <major>[.<minor>]`, for example `%lode 1` or `%lode 1.1`.

| Case | Reader behaviour |
|---|---|
| no header | the document is version 1.0, permanently |
| `%lode 1` | the same as `%lode 1.0` |
| same major, minor not above the reader's | parse |
| same major, minor above the reader's | diagnostic; see the lenient option |
| different major | diagnostic, the version is never guessed |
| malformed header | diagnostic |

With the lenient option, a reader parses a document whose minor is above its own and fails at the first construct it
does not know, with the code of that error. The option has no effect on a different major.

Minor versions are additive: they add syntax or standard tags and never change the meaning of a document that was valid
under an earlier minor of the same major. A new major version may break documents. A writer declares the lowest version
that covers the constructs it writes.

Every construct of the specification is marked with the version that introduced it. A minor version may add diagnostic
codes, and every vector of the corpus records the version it needs.

## Corpus

The conformance corpus is a folder of plain files, `docs/dev/lode/corpus/`, read byte for byte: line endings are part of
a vector. One vector is a group of files that share a name.

| File | Content |
|---|---|
| `<name>.case.json` | description of the vector |
| `<name>.input.lode` or `<name>.input.json` | input, as exact bytes |
| `<name>.expected.lode` or `<name>.expected.json` | expected output, for a vector that succeeds |
| `<name>.schema.lode` | schema document of a vector that validates |
| `<name>.ref-<reference>.lode` | content that a resolver returns |

The description is a JSON object.

| Member | Required | Content |
|---|---|---|
| `since` | yes | lowest language version the vector needs, such as `"1.0"` |
| `level` | yes | `core`, `schema` or `expressions` |
| `profile` | no | `data` (default) or `full` |
| `options` | no | reader settings: `lenient`, `rejectUnknownTags` and limit values, a time written `hh:mm:ss[.fffffff]` |
| `diagnostics` | no | list of `code`, `line` and `column` objects, with `source` when outside the input |

`source` is `schema` or the reference of an imported document. The following members say what the program provides. A
vector without them runs with no host function, no resolver and no program type.

| Member | Content |
|---|---|
| `schema` | file with the schema document that the program validates against |
| `type` | the type of that schema, or of the schema that `%schema` names |
| `validate` | `true` when the input is validated and the schema is the one that `%schema` names |
| `schemas` | object for the schema resolver: each allowed reference with the file it returns, or `null` for a resolver that never answers; an empty object is an empty allow-list |
| `imports` | the same for the import resolver |
| `hostFunctions` | object of registered functions: `{"returns": "<Lode value>"}`, `{"byArgument": {"<argument>": "<Lode value>"}}` for a function of one string, `{"fails": true}` or `{"waits": true}` |
| `registry` | the program type the input is bound to: `type`, the base type name, and `derived`, mapping each tag to the members of its record type and their value kinds |
| `requestBody` | `true` when the input is an HTTP request body |
| `convert` | `json` when the input is read and then converted to JSON |

For a successful vector the expected `.lode` file holds the compact canonical form of the data that was read, without a
trailing newline; with `schema` or `validate` it holds the validated value, with its defaults. A vector that converts Lode to JSON has an expected `.json` file, compared by JSON value. A vector
that has a diagnostic of severity `Error` has no expected file. The listed diagnostics are all the diagnostics of the
operation, in order.

## Test cases

Code is written test first, in three steps.

1. The cases are written in `test-cases/<feature>-<5 digits>.md`, one `## TC-<AREA>-<nnn> title` heading per case, with
   its clause, preconditions, input and expected result.
2. The public skeleton is added with failing tests. Each test names its case with `[Trait("Case", "TC-AREA-001")]` and
   carries `[Trait("Category", "Pending")]` until its code exists.
3. The code is written, and `Category=Pending` is removed from each test as it passes.

`LodeTestCaseRuleTests` (`test/architecture`) checks the documents and ties them to the tests under
`test/foundation/Lode`. Every test there names a case. Once one case of an area has a test, every case of that area needs
one.

## Glossary

| Term | Meaning |
|---|---|
| Lode | the language and the library family |
| document | one UTF-8 text in the Lode language |
| data profile | the language without evaluation |
| full profile | the data profile plus expressions, references, imports and types |
| conformance level | Core, Schema or Expressions, the set a reader claims |
| standard tag | a built-in tag that normalizes to a typed value |
| tagged value | a user or unknown tag with its payload |
| closed registry | the tag aliases declared on a polymorphic base type |
| canonical form | the text a writer emits for a value in one layout and entry order; unique per value when sorted |
| corpus | the machine-readable conformance vectors |
| vector | one input with its expected result |

## Rulings

The grammar was run against a list of ambiguity cases. A line ending or an optional `;` as the entry separator showed no
input with two readings that differ in where an entry ends, so neither a narrower newline rule nor a mandatory `;` is
needed. The corners that needed a ruling are these.

| Case | Ruling |
|---|---|
| `-1` in an expression | a `-` that touches a digit is the sign of the literal, not the unary minus |
| `@a.b` | the `.` and name belong to the tag name; access on a tag value is `@a().b` |
| `/-` before `let`, `type`, `import` or a spread | removes that entry, as it does any other |
| `list<int>=[]` | the closing `>` of `list<` and `map<` is a token of its own |
| line ending or comment in a comprehension or around binary `-` | counts as whitespace |
| `[for` in an expression | always a comprehension; such a list cannot begin with the name `for` |
| what can be called | only a function name, identifiers joined by `.`; `$()` and `a[0]()` are syntax errors |
| comment after `let`, `type`, `import` or `as` | allowed if it holds no line ending |
| look-ahead | at most three tokens |
| `%lode 01` | an error; version numbers have no leading zeros |
| what may follow a literal | no identifier character, `-` included |

## Normative keywords

The words MUST, MUST NOT, REQUIRED, SHALL, SHALL NOT, SHOULD, SHOULD NOT, RECOMMENDED, NOT RECOMMENDED, MAY and
OPTIONAL in the specification chapters are to be interpreted as described in BCP 14 (RFC 2119 and RFC 8174) when, and
only when, they appear in all capitals. Examples and notes are non-normative and are labelled as such. The grammar is
written in ABNF (RFC 5234 and RFC 7405).
