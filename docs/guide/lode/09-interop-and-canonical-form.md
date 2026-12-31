# Lode: interoperability and canonical form

This chapter defines how Lode data converts to and from JSON, what an export to YAML or TOML loses and the one text that
a canonical writer emits for a value. It applies to data, that is to the result of reading a data-profile document or of
evaluating a full one. The words MUST, MUST NOT, SHOULD and MAY in capitals have the meanings of BCP 14. Examples are
non-normative.

## 1. JSON to Lode

A JSON document is not a Lode document, and a Lode reader does not read JSON. A converter turns every I-JSON document
(RFC 7493) into Lode data. It loses nothing, with two exceptions: the integer `-0` becomes `0`, and input that breaches a
[limit](05-profiles-and-safety.md#2-limits) is rejected.

| JSON | Lode kind |
|---|---|
| `null`, `true`, `false` | Null, Boolean |
| number without fraction and exponent | Integer |
| number with a fraction or an exponent | Number, with its digits kept |
| string | String |
| array | List |
| object | Map, with its members in their order |

A converter never guesses a type from a string: `"30s"` stays a String. A number is taken from its text, so no digit of a
number within `MaxNumberChars` is lost.

The input MUST be I-JSON. The converter rejects other input and reports it with the code of the same problem in a Lode
document:

| Problem | Code |
|---|---|
| invalid UTF-8 | `GBLD0001` |
| byte order mark | `GBLD0002` |
| noncharacter, which RFC 7493 excludes | `GBLD0003` |
| escape of an unpaired surrogate or a noncharacter | `GBLD0105` |
| member name that appears twice | `GBLD0302` |
| anything else that is not JSON | `GBLD0309` |

The [limits](05-profiles-and-safety.md#2-limits) apply to JSON input as they do to Lode input.

```json
{ "name": "api", "ratio": 19.90, "port": 8080, "tags": ["a", null] }
```

converts to the data of

```lode
name: "api"
ratio: 19.90
port: 8080
tags: ["a", null]
```

## 2. Lode to JSON

Converting to JSON uses the mapping of [the .NET JSON bridge](11-dotnet-binding-and-aot.md#4-the-json-bridge).

| Kind | JSON |
|---|---|
| Null, Boolean | `null`, `true`, `false` |
| Integer, Number | a number with the same digits |
| Float | the string `NaN`, `Infinity` or `-Infinity` |
| String | a string |
| Bytes | a base64 string |
| Timestamp | an ISO 8601 string, such as `2026-12-12T09:30:00.5+00:00` |
| Date | a `yyyy-MM-dd` string |
| Time | an `HH:mm:ss` string, with a fraction without trailing zeros when it has one |
| Duration | a string `[-][d.]hh:mm:ss[.fffffff]`, with seven digits when it has a fraction |
| Uuid, IpAddress, Uri | a string |
| List | an array |
| Map | an object |

The offset of a timestamp is always written as `±HH:mm`, so a zero offset is `+00:00` and not `Z`, which is the
`System.Text.Json` form. Trailing zeros of the fraction are dropped, and a zero fraction is left out.

A tagged value has no JSON form, and converting a document that holds one is `GBLD0308`. A tag never becomes a type
discriminator. Comments and directives are not part of the data and are not written.

Converting data that came from JSON back to JSON gives the same JSON values, apart from the two exceptions of section 1.
Data from a Lode document does not always come back from JSON as the kind it had:

| Kind in Lode | Read back from JSON as |
|---|---|
| Number without a fraction or exponent, from `@decimal` | Integer |
| Float, Bytes, Timestamp, Date, Time, Duration, Uuid, IpAddress, Uri | String |

Binding to a program type restores such a value, because the type says what to read. Reading the JSON without a type does
not. A tagged value does not convert at all. A .NET program that reads a Float string needs named floating-point literals
allowed. A number outside the range that I-JSON recommends is written with its digits, and the output may then not be
I-JSON.

## 3. YAML and TOML

These notes are non-normative: Lode defines no converter for either format.

- YAML: write strings in quotes, so that a YAML reader cannot take them for a number, a Boolean or a date. Bytes fit the
  binary tag, and a tagged value has no portable equivalent.
- TOML: it has no null, so an export has to leave a null entry out or fail. Timestamps, dates and times have native forms,
  integers are limited to 64 bits, and durations, bytes and tags become strings or tables.

A CBOR mapping is future work and is not part of version 1.0.

## 4. Canonical forms

A canonical writer emits one text for a value in a given layout and entry order. There are two layouts, **pretty** and
**compact**, and a **sorted** option that fixes the order of map entries. Only the sorted form of one layout is one text
per value. Reading canonical output gives a value
[equal](04-data-model.md#6-equality) to the one written, so it keeps both kind and content.

A canonical writer MUST use a literal where a literal gives the same kind and value, and a tag otherwise. It writes no
comment, no dotted key, no block form, no multi-line string and no raw string.

### 4.1 Scalars

| Kind | Canonical text |
|---|---|
| Null, Boolean | `null`, `true`, `false` |
| Integer | decimal digits, with a `-` for a negative value, no `+`, no separator and no leading zero |
| Number | its digits with a fraction or an exponent; see below |
| Float | `@f64("nan")`, `@f64("inf")`, `@f64("-inf")` |
| String | a quoted string; see below |
| Bytes | `b"…"` in base64 with padding |
| Timestamp | `2026-12-12T09:30:00.5Z`, with `Z` for a zero offset and no trailing zero in a fraction |
| Date, Time | `2026-12-12`, `09:30:00`, with no trailing zero in a fraction |
| Duration | largest units first without zero parts, such as `1h30min`, and `0s` for zero |
| Uuid | `@uuid("…")`, lower case |
| IpAddress | `@ip("…")`, IPv4 dotted and IPv6 as in RFC 5952 |
| Uri | `@uri("…")`, text unchanged |

A Number keeps the digits it holds. The exponent marker is `e`, and the exponent has no `+` and no leading zero; a zero exponent is `e0`. A Number that has neither a
fraction nor an exponent, which only `@decimal` creates, is written `@decimal("…")`, so that it is read back as a Number
and not as an Integer.

A String is written between double quotes. `"` and `\` are escaped as `\"` and `\\`. Backspace, form feed, line feed,
carriage return and tab are `\b`, `\f`, `\n`, `\r` and `\t`. Other control characters, U+007F and the
[bidirectional control characters](08-diagnostics.md#8-lint) are `\uXXXX` with lower case digits. Every other character,
`/` included, is written as it is. The string argument of a tag follows the same rules.

A String or key that holds a noncharacter or an unpaired surrogate, which a program can build, has no text in Lode. The
writer MUST fail with `GBLD0310` and write nothing.

### 4.2 Lists, maps and tags

- A key is written bare when it is an identifier and quoted like a String otherwise. `true`, `false`, `null` and the words
  of the full profile are identifiers.
- A map at the root is written as its entries, without braces. An empty root map is `{}`. A root that is not a map is the
  value alone.
- A tagged value is `@name` when it has no payload and `@name(payload)` otherwise, so `@name(null)` keeps its payload.

### 4.3 Compact form

The compact form is one line without spaces: entries are separated by `;`, list elements by `,`, and there is no trailing
separator. It has no line ending at the end. A version header, when one is needed, stands on its own line above it.

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"];shape:@Circle({r:2.5});off:@Off
```

### 4.4 Pretty form

The pretty form has one entry or list element per line and no `;` or `,`. It indents each level by two spaces, puts `: `
after a key, keeps `{` or `[` on the line of its key and the closing character on its own line at the outer indent, and
writes empty maps and lists as `{}` and `[]`. A tag payload follows the tag name in parentheses, with a map or list
opening on that line. Every line ends with LF, the last one too.

```lode
name: "api"
listen: {
  host: "0.0.0.0"
  port: 8080
}
tags: [
  "a"
  "b"
]
shape: @Circle({
  r: 2.5
})
off: @Off
```

### 4.5 Sorted option

With the sorted option, the entries of every map, the root and tag payloads included, are written in the order of the
code points of their keys. Lists keep their order. Equal values then give equal text in one layout, so the compact
sorted form, as UTF-8 bytes, is the one to hash or sign. Without the option a writer keeps the order of the data.

## 5. Directives

A canonical form of 1.0 data has no directive line, because a missing `%lode` header means version 1.0. When the data
needs a later minor version, the writer MUST write the header line of the lowest version that covers it above the body,
in both layouts. No other directive is written.
