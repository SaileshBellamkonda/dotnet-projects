# Lode: .NET binding and native AOT

This chapter defines how a .NET program reads and writes Lode: the reader and writer, the generated serializer
metadata, the binding of values to types, the bridge to `System.Text.Json` and the rules for trimming and native AOT.
The words MUST, MUST NOT, SHOULD and MAY in capitals have the meanings of BCP 14. Examples are non-normative.

## 1. Reader, writer and model

| Type | Role |
|---|---|
| `Utf8LodeReader` | a `ref struct` that reads UTF-8 bytes |
| `LodeWriter` | writes UTF-8 to an `IBufferWriter<byte>` |
| `LodeNode` | the document model, one node per value, including tagged values |
| `LodeLimits` | the [limits](05-profiles-and-safety.md#2-limits) of an operation |
| `LodeDiagnostic` | one [diagnostic](08-diagnostics.md) |

The reader works on bytes and does not turn the document into a `string` first. It bounds its recursion by `MaxDepth`
and `MaxEvaluationDepth` and enforces every limit before it allocates for the value that breaches it. A reader that
reports an error returns no data. The writer writes text that the reader accepts and reads back as equal data.

## 2. Serializer metadata

A program binds documents to its types through metadata that a source generator writes at build time. It declares a
partial class that inherits `LodeSerializerContext` and lists each root type.

```csharp
[LodeSerializable(typeof(Drawing))]
internal sealed partial class DrawingContext : LodeSerializerContext
{
}
```

The context gives one `LodeTypeInfo<T>` for each listed type, and for the types they reach. The generator emits code
that names members and types directly, and a switch over the UTF-8 bytes of each tag. It uses no reflection. A type
without metadata cannot be bound, and a program MUST NOT fall back to reflection for it.

`LodeSerializer`, in the namespace `GoldBull.Lode.Serialization`, reads and writes values with a context. The attributes
are in `GoldBull.Lode.Serialization.Attributes`.

```csharp
Drawing drawing = new("wheel", new Circle(2.5));

byte[] text = LodeSerializer.Serialize(drawing, DrawingContext.Default);

LodeDeserializeResult<Drawing> result = LodeSerializer.Deserialize<Drawing>(text, DrawingContext.Default);
if (result.Succeeded)
{
    Drawing read = result.Value!;
}
```

| Method | Result |
|---|---|
| `Deserialize<T>(ReadOnlySpan<byte> utf8, LodeSerializerContext context, string? sourceName = null)` | `LodeDeserializeResult<T>` with `Succeeded`, `Value` and `Diagnostics` |
| `Serialize<T>(T value, LodeSerializerContext context)` | `byte[]`, the pretty form in UTF-8 |
| `SerializeToNode<T>(T value, LodeSerializerContext context)` | `LodeNode` |

A document that cannot be read or bound gives diagnostics, not an exception. An exception that a constructor or a setter
of a bound type throws is not turned into a diagnostic. All three methods throw `InvalidOperationException` when the
context holds no metadata for `T`. The two writing methods also throw it for a runtime type that no registry holds, a
null member that is not nullable, a value that breaches a limit and a value that cannot be written, such as an enum
value without a name. A `char` that is a lone surrogate is `GBLD0310`.

The generated context has a `Default` instance when the program declares no constructor for it. Options are given to the
constructor:

```csharp
DrawingContext context = new(new LodeSerializerOptions { WriterMode = WriterMode.Minimal });
```

`LodeSerializerOptions` holds `WriterMode`, `Limits`, `RejectUnknownTags`, `Lenient` and `RegexMatchTimeout`.

A member is bound to the key that is its name in camel case, compared exactly.

A writer writes a `decimal`, `double` or `float` member as a Number. When the digits have neither a fraction nor an
exponent it writes `@decimal("…")`, so that the value reads back as a Number. A non-finite value is written as
`@f64("…")`.

| Value kind | .NET types |
|---|---|
| Null | a nullable type |
| Boolean | `bool` |
| Integer | the integer types, `BigInteger` |
| Number | `decimal`, `double`, `float` |
| Float | `double`, `float` |
| String | `string`, `char`, enums, `Version`, `IPEndPoint`, `IPNetwork`, `Regex` |
| Bytes | `byte[]`, `Memory<byte>`, `ReadOnlyMemory<byte>`, `ImmutableArray<byte>` |
| Timestamp | `DateTimeOffset`, `DateTime` |
| Date | `DateOnly` |
| Time | `TimeOnly` |
| Duration | `TimeSpan` |
| Uuid | `Guid` |
| IpAddress | `System.Net.IPAddress` |
| Uri | `System.Uri`, keeping the original text |
| List | arrays, [collections](#21-collections-tuples-and-other-types), tuples, `[Flags]` enums |
| Map | records, classes, [dictionaries](#21-collections-tuples-and-other-types), `KeyValuePair<TKey, TValue>`, `Regex` with options |
| Tagged | a [polymorphic type](#3-polymorphism), `LodeNode` |

A `double`, `float` or `decimal` member also accepts an Integer, such as a hand-written `3`, when the type represents
the value exactly. A value of another kind, or one that the type cannot hold, an Integer it cannot represent exactly
included, is `GBLD0308`.

An enum is a String that holds the name of a member exactly as declared, compared with case. A number, or a String that
names no member, is `GBLD0308`. Writing a value that no declared name has is an error. When two members have one value,
both names are read and the one declared first is written.

A `[Flags]` enum is a List of names. An empty list is zero, and an unknown name is `GBLD0308`. A value that equals a
declared member is written as that one name; any other value is written as its single-bit members in declaration order.
Writing a value with a bit that no member covers is an error.

A `char` is a String of exactly one UTF-16 code unit; any other String is `GBLD0308`.

A `DateTime` is read from a Timestamp with `Kind` `Utc`. Writing one of kind `Utc` uses `Z`, one of kind `Local` is
converted to UTC, and writing one of kind `Unspecified` is an error.

### 2.1 Collections, tuples and other types

The List collections are arrays, list types, sorted, frozen, read-only, observable and immutable collections,
`Queue<T>`, `Stack<T>` and `LinkedList<T>`, and the sets such as `HashSet<T>`, `ISet<T>` and `IReadOnlySet<T>`. A writer
writes the elements in enumeration order, so a `Queue<T>` is written first in, first out and a `Stack<T>` top first. A
set rejects a duplicate element (`GBLD0308`).

The dictionaries include sorted, frozen, immutable, concurrent and read-only ones. A key is a `string`, an enum that is
not `[Flags]`, an integer type, a `char` or a `Guid`. A key of another type than `string` is read only in the form in
which it is written; any other is `GBLD0308`.

A reader builds sorted collections of strings in ordinal order. An element or key of a sorted type must be comparable,
or the generator reports `GBLD0701`. A custom comparer is not kept. Bound sets and dictionaries hash numbers, enums,
`char`, `Guid` and `BigInteger` with a random seed, so that a sender cannot choose keys that collide. Elements of other
types, such as records, use their own hash codes.

A tuple is a List with one element for each item, and its length is fixed. A `KeyValuePair<TKey, TValue>` is a map with
the keys `key` and `value`.

`Version`, `IPEndPoint` and `IPNetwork` are Strings; an `IPEndPoint` needs a port. Writing an address with a zone
identifier, such as `fe80::1%3`, is an error.

A `Regex` is a String that holds its pattern, or, when it has options set, a map with the keys `pattern` and `options`,
a List of `RegexOptions` names. A map without `pattern` is `GBLD0505`, and an unknown option name or another kind of
value is `GBLD0308`. Reading accepts the option name `Compiled` and ignores it, so that a document cannot force code
generation at run time; a compiled `Regex` therefore loses that option in a round trip. A pattern over the
[limits](05-profiles-and-safety.md#2-limits) is `GBLD0022` or `GBLD0026`, too many patterns are `GBLD0027`, and an
invalid one `GBLD0412`; the `Regex` gets a match timeout, the option `RegexMatchTimeout`, one second by default. A
`Regex` from an untrusted document runs a pattern that the sender chose. The program accepts that risk, and the timeout
bounds it.

### 2.2 Maps and members

A map bound to a record or class MUST match its members. A key that no member has is `GBLD0506`. A member that is not
nullable, has no default value and has no key is `GBLD0505`. A missing nullable member without a default is null. A
dictionary with `string` keys accepts any string. Binding reports every `GBLD0505` and `GBLD0506`, not only the first.

## 3. Polymorphism

The attributes declare the [closed registry](12-tags-and-polymorphism.md#3-the-closed-registry) of a base type.

| Attribute | Placed on | Declares |
|---|---|---|
| `LodePolymorphic` | the base type | that the type has a registry |
| `LodeDerivedType` | the base type, once per entry | the derived type, the tag that writers emit and any read aliases |
| `LodeDefaultType` | the base type | the default type, which is one of the derived types |

```csharp
[LodePolymorphic]
[LodeDerivedType(typeof(Circle), "Circle", ReadAliases = ["Disc"])]
[LodeDerivedType(typeof(Rect), "Rect")]
[LodeDefaultType(typeof(Circle))]
internal abstract record Shape;

internal sealed record Circle(double R) : Shape;

internal sealed record Rect(double W, double H) : Shape;

internal sealed record Drawing(string Name, Shape Shape);
```

```lode
name: "wheel"
shape: @Circle({ r: 2.5 })
```

A derived type without members is a unit variant. A derived type whose entry sets `IsNewtype` has exactly one member,
and its payload is the value of that member. Every other derived type takes a map. The reader picks types in the
[resolution order](12-tags-and-polymorphism.md#4-resolution-order), and the
[writer mode](12-tags-and-polymorphism.md#5-writer-modes) is an option of the serializer (`Stable` unless the program
sets `Minimal`). The generator reports a registry that breaks a rule of the registry as a build error.

## 4. The JSON bridge

A program that already has `System.Text.Json` metadata can read a data-profile document through it: the document is
read under the limits, transcoded to UTF-8 JSON and then deserialized with a `JsonTypeInfo<T>`. `Utf8JsonReader` is a
`ref struct` that reads JSON only, so there is no way to hand it Lode text directly.

The bridge binds by the rules of `System.Text.Json`, not by those of sections 2 and 3. The Lode registry does not apply,
and `System.Text.Json` ignores an unknown member unless the program configures it otherwise. The bridge MUST NOT be used
for request bodies or other untrusted input. It refuses a document with a user tag (`GBLD0308`) and never turns a tag
into a type discriminator. The JSON produced for the other values is:

| Kind | JSON |
|---|---|
| Null, Boolean | `null`, `true`, `false` |
| Integer, Number | a number with the same digits |
| Float | the string `NaN`, `Infinity` or `-Infinity`, which binds only when named floating-point literals are allowed |
| String | a string |
| Bytes | a base64 string |
| Timestamp | an ISO 8601 string with a `±HH:mm` offset, `+00:00` for zero, and no trailing zero in the fraction |
| Date | a `yyyy-MM-dd` string |
| Time | an `HH:mm:ss` string, with a fraction without trailing zeros when it has one |
| Duration | a string of the form [`[-][d.]hh:mm:ss[.fffffff]`](https://learn.microsoft.com/dotnet/standard/base-types/standard-timespan-format-strings), with seven fraction digits |
| Uuid, IpAddress, Uri | a string |
| List | an array |
| Map | an object |

`System.Text.Json` does not read a duration written as `1h30min`. It does not write `IPAddress` or `BigInteger` as a
single value without a converter, and it refuses non-finite numbers unless the program allows named floating-point
literals. A program that binds such values through the bridge supplies converters or options for them.

## 5. Trimming and native AOT

- The core library `GoldBull.Lode` references no package, uses no reflection and does not use `System.Text.Json`.
- Generated code MUST NOT use reflection, so that trimming keeps every member it names.
- A Lode package declares `IsAotCompatible` only where a publish with native AOT is free of trim and AOT warnings.
- A program SHOULD publish with native AOT in its build checks when it depends on that claim.

## 6. The registry file

The registry of a project is recorded in a committed **registry file**, so that a change to a tag, a default or a
payload shape is seen in review. The file is `LodeRegistry.lode` in the folder of the project file. A project that
declares no registry has no file.

The file is a data-profile document. It has one entry for each polymorphic base type, keyed by the full type name:

```lode
%lode 1

"Contoso.Shapes.Shape" {
  default: "Circle"
  tags {
    "Circle" {
      type: "Contoso.Shapes.Circle"
      payload: "record"
      aliases: [
        "Disc"
      ]
    }
    "Rect" {
      type: "Contoso.Shapes.Rect"
      payload: "record"
    }
  }
}
```

| Key | Content |
|---|---|
| `default` | the tag of the default type; left out when the registry names none |
| `tags` | one block for each entry, keyed by the tag that writers emit |
| `type` | the full name of the derived type |
| `payload` | `record`, `newtype` or `unit` |
| `aliases` | the read aliases; left out when there are none |

The text is fixed, so that equal registries give equal files: base types and tags in ordinal order, aliases in ordinal
order, keys in the order of the example, two spaces of indentation for each level, one entry or list element per line,
one empty line after the header and between base types, and a line ending after the last line.

The source generator emits this text as part of the compiled code, because a generator can only add sources. A build
target then compares it with the committed file, ignoring the difference between CR LF and LF. The build MUST fail when
the two differ, when the file is missing and a registry exists, or when the file exists and no registry does. The error
names the file. A build with the MSBuild property `LodeUpdateRegistry` set to `true` writes the file instead of
failing. A build server SHOULD NOT set it.

The type names in the file are for the reader of the file. No document and no reader uses them to select a type.
