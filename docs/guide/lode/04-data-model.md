# Lode: data model

A reader turns a document into a tree of values. This chapter defines those values, how literals and standard tags
normalize into them, and when two values are equal. The syntax is in [the grammar](03-grammar.md). The words MUST,
MUST NOT and MAY in capitals have the meanings of BCP 14. Examples are non-normative.

## 1. Value kinds

Every value has exactly one kind.

| Kind | Content | Written as |
|---|---|---|
| Null | no content | `null` |
| Boolean | true or false | `true`, `false` |
| Integer | whole number of any size | `42`, `0xFF` |
| Number | decimal number with its digits kept | `19.90`, `1e3`, `@decimal("…")` |
| Float | a non-finite binary64 value | `@f64("…")` |
| String | sequence of Unicode scalar values | the string forms |
| Bytes | sequence of octets | `b"…"`, `x"…"`, `@b64("…")`, `@hex("…")` |
| Timestamp | date, time of day and UTC offset | literal, `@datetime("…")` |
| Date | calendar date | literal, `@date("…")` |
| Time | time of day without offset | literal, `@time("…")` |
| Duration | signed length of time | literal, `@duration("…")` |
| Uuid | 128-bit identifier | `@uuid("…")` |
| IpAddress | IPv4 or IPv6 address | `@ip("…")` |
| Uri | URI reference | `@uri("…")` |
| List | ordered values | `[…]` |
| Map | ordered entries with unique string keys | `{…}`, blocks, the root |
| Tagged | tag name and at most one payload value | `@name`, `@name(payload)` |

The root of a document is a value of any kind; a document without entries is an empty map.

## 2. Maps and lists

Keys are strings, compared by code point. A map holds each key once. Writing the same full path twice is a duplicate
key error. Maps that only labels or dotted keys imply merge, so `service "a" {}` and `service "b" {}` give one `service`
map; [the grammar](03-grammar.md#75-desugaring) states the rule. A map keeps the order of its entries, so a writer
emits them as they were read, but the order does not take part in equality. A list keeps its order, and its order takes
part in equality.

## 3. Normalization

A literal and a standard tag produce the same kinds. After reading, nothing records which spelling a document used, so
`b"Cg=="`, `@b64("Cg==")`, `x"0a"` and `@hex("0a")` are one value, and so are `30s` and `@duration("0.5min")`.

| Standard tag | Kind | Canonical form |
|---|---|---|
| `duration` | Duration | literal |
| `datetime` | Timestamp | literal |
| `date` | Date | literal |
| `time` | Time | literal |
| `decimal` | Number | number literal, or `@decimal("…")` without a fraction or exponent |
| `uuid` | Uuid | `@uuid("…")`, lower case |
| `ip` | IpAddress | `@ip("…")`, IPv6 as in RFC 5952 |
| `uri` | Uri | `@uri("…")`, text unchanged |
| `hex` | Bytes | `b"…"` |
| `b64` | Bytes | `b"…"` |
| `f64` | Float | `@f64("…")` |

A standard tag name is reserved and never produces a Tagged value. Tag names are case-sensitive and reserved names are
matched exactly, so `@DateTime` is not the standard tag `@datetime`. A standard tag takes exactly one string argument. A
missing argument, another kind of payload or a string that does not have the format of the tag is an error.

| Standard tag | String format |
|---|---|
| `duration`, `datetime`, `date`, `time` | that of the literal, see [the lexical rules](02-lexical-rules.md) |
| `decimal` | a decimal integer, fraction or exponent form, written as a [number literal](02-lexical-rules.md#7-numbers) |
| `uuid` | 8-4-4-4-12 hexadecimal digits, either case |
| `ip` | dotted IPv4 or RFC 4291 IPv6 text |
| `uri` | an RFC 3986 URI reference |
| `hex` | an even number of hexadecimal digits, either case |
| `b64` | RFC 4648 section 4 base64 with padding |
| `f64` | `nan`, `inf` or `-inf` |

An IPv4 field has no leading zeros. An address has no zone identifier and no prefix length. Base64 and hexadecimal
arguments hold no whitespace. The other formats are case-sensitive.

- A `@decimal` argument follows the number literal, so a leading `+` and `_` between digits are allowed, as in
  `@decimal("+1_000.5")`. The hexadecimal and binary forms are not.
- Base64 whose unused bits before the padding are not zero is accepted, in `@b64` and in `b"…"`. The canonical form
  writes them as zero.
- A timestamp whose instant in UTC falls outside the years 0001 to 9999, such as `0001-01-01T00:00:00+01:00`, does not
  exist. It is rejected like other impossible dates, with `GBLD0116` for a literal and `GBLD0304` for a `@datetime`
  argument.

Canonical spellings:

- A timestamp with a zero offset is written with `Z`, also for `-00:00`.
- Trailing zeros of a fraction of a second are dropped.
- A duration is written with the largest units first and without zero parts, so `90min` is `1h30min`. A remainder below a
  millisecond is a fraction of the `ms` part. Zero is `0s`.
- Bytes are written as `b"…"`.
- A Number with neither a fraction nor an exponent is written as `@decimal("…")`, because the bare digits would read back
  as an Integer.

## 4. Numbers

An integer literal has any size. It normalizes to base 10 without separators or a leading plus sign, and `-0` becomes
`0`.

A literal with a fraction or an exponent is a Number, and it keeps its digits, including trailing zeros. Only separators,
a leading plus sign, the case of the exponent marker, a plus sign in the exponent and leading zeros of the exponent are
normalized, so `1E+03` is `1e3`.
The type that the value is bound to decides whether it becomes a `double` or a `decimal`; the document does not.

A Duration is a count of 100 nanosecond ticks in a signed 64-bit integer; a literal outside that range is `GBLD0113`, and a
`@duration` argument outside it is `GBLD0304`. Order operators of the full profile compare numbers by value, while equality here does not.

Infinity and not-a-number are Float values, written `@f64("inf")`, `@f64("-inf")` and `@f64("nan")`.

## 5. Tagged values

A tag that is not a standard tag produces a Tagged value: its name and, when written, its payload. The payload MAY be
any value, or absent. A reader keeps a tag it does not know, so that writing the data again keeps it, unless it was asked
to reject unknown tags. A tag never selects a program type by itself: the types behind tag names come from a registry
that the program declares.

```lode
shape: @Circle({ r: 2.5 })
unit: @Empty
```

`@Empty` and `@Empty(null)` are different values.

## 6. Equality

Two values are equal when they have the same kind and the same normalized content. Values of different kinds are never
equal: the Integer `1`, the Number `1.0` and the String `"1"` are three values. In one layout and
entry order, equal values have the same canonical form.

| Kind | Equal when |
|---|---|
| Null, Boolean, Integer | the value is the same |
| Number | the normalized digits and exponent are the same |
| Float | the value is the same; `nan` equals `nan` |
| String | the code points are the same, without Unicode normalization |
| Bytes | the octets are the same |
| Timestamp | date, time, fraction and offset are the same; `Z`, `+00:00` and `-00:00` are one offset |
| Date, Time, Duration | the value is the same |
| Uuid, IpAddress | the bits are the same and, for addresses, the family |
| Uri | the text is the same |
| List | the elements are equal, in order |
| Map | the keys and their values are equal, in any order |
| Tagged | the name is the same, and both payloads are absent or equal |

RFC 3339 section 4.3 reads `-00:00` as an unknown local offset. Lode does not keep that distinction: the value and its
canonical form are those of `Z`.

`19.9` and `19.90` are therefore different Number values. An application that compares amounts binds them to `decimal`
first.
