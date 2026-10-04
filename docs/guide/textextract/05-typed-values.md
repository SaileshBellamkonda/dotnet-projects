# TextExtract — Typed values

## 5. Typed values

**Decision: typing exists only in format versions 2 and 3 and only where a field asks for it. Format version 1 yields strings and
lists of strings, and so does every field of a later version that has no `as` option.**

### 5.1 The types

A field declared ``as T`` (§2.5.1) converts the text that its pattern captured, with the spellings of the template's format
version: version 3 has three more types and accepts more spellings of `mac`, `duration` and `bytes`. Only a scalar field can be typed. A text is
accepted when it matches the column "Accepted text" **in full**: the text is not trimmed (§11.3, rule 4), letters are ASCII
letters (the column says in which case they are written), digits are ASCII digits only, and no culture or environment is
consulted (§4.6). The captured text is kept as it is; the typed value and its canonical text are an addition.

| Type | Accepted text | Typed value | Canonical text |
|---|---|---|---|
| `int` | an optional `+` or `-`, then one or more ASCII digits (leading zeros allowed); the value fits a signed 64-bit integer | signed integer | decimal digits, with `-` only for a negative value (`007` and `+7` are `7`, `-0` is `0`) |
| `uint` | one or more ASCII digits (leading zeros allowed), no sign; the value fits an unsigned 64-bit integer | unsigned integer | decimal digits |
| `bool` | `true`, `false`, `yes`, `no`, `on`, `off`, `enabled` or `disabled`, ASCII letters in either case | Boolean | `true` for `true`, `yes`, `on`, `enabled`; `false` for the others |
| `ipv4` | four decimal octets, each 0 to 255, separated by `.`; no octet has a leading zero unless it is the single digit `0` | IPv4 address | the text |
| `ipv6` | an address in a form of RFC 4291 section 2.2: eight groups of one to four hexadecimal digits, `::` for a run of one or more zero groups (once), or an IPv4 tail in place of the last two groups, which follows the rule of `ipv4`; hexadecimal digits in either case; no zone and no prefix length | IPv6 address | the form of RFC 5952 (lower case, no leading zero in a group, the first longest run of two or more zero groups as `::`), with one exception: an address of the block `::ffff:0:0/96` keeps a dotted tail whatever way it was written (`::ffff:192.0.2.1`); every other address is written in groups only (`64:ff9b::192.0.2.33` is `64:ff9b::c000:221`) |
| `mac` | 48 bits as six pairs of hexadecimal digits separated by `:` or by `-`, or as three groups of four hexadecimal digits separated by `.`, in version 3 also by `-`; one kind of separator in a text; either case | 6 bytes | `aa:bb:cc:dd:ee:ff` (lower case, colons) |
| `duration` | the clock form `H:MM:SS` (hours: one or more digits; minutes and seconds: two digits, 00 to 59), or one or more `<digits><unit>` pairs with the units `w`, `d`, `h`, `m`, `s`, `ms`, in lower case only, each at most once and in that order, without spaces (`1w2d`, `3d04h`, `5m30s`, `250ms`); no sign; the total fits a .NET time span. Version 3 also accepts words: one or more `<digits> <word>` parts joined by `, `, the words `week`, `day`, `hour`, `minute` and `second`, singular or plural whatever the number, in lower case, each at most once and in that order (`1 week, 2 days, 3 hours`, `90 minutes`); no `year`, no `and`, no `(s)`, no millisecond word and no mixing with the other forms | time span | the invariant standard "c" form `[d.]hh:mm:ss[.fffffff]` (`1w2d` is `9.00:00:00`, `250ms` is `00:00:00.2500000`) |
| `bytes` | one or more ASCII digits, optionally followed by one unit, which may be separated from the digits by one space: `B`, `K`, `KB`, `KiB`, `M`, `MB`, `MiB`, `G`, `GB`, `GiB`, `T`, `TB` or `TiB`, written in exactly this case; every unit other than `B` multiplies by a power of 1024 (`K` is 1,024, `M` is 1,048,576); no fraction, except that version 3 accepts a point and one to three digits before a unit that multiplies (`1.5G`; not with `B` or without a unit), the result rounded down; the product fits an unsigned 64-bit integer | byte count | decimal digits (`10 KB` is `10240`, `1.5G` is `1610612736`) |
| `decimal` (version 3) | an optional `+` or `-`, one or more ASCII digits (leading zeros allowed), and optionally `.` with one or more digits; after leading zeros of the integer part and trailing zeros of the fraction are dropped, at most 28 fraction digits remain and the digits read as one integer are at most 2^96 - 1; no exponent, group separator, decimal comma or percent sign, never rounded | .NET `decimal` | no `+`, no leading zeros (one `0` before the point), no trailing zeros and no bare point; zero is `0`, never `-0` (`007.500` is `7.5`, `1.50` is `1.5`) |
| `cidr4` (version 3) | an `ipv4` text, `/` and a prefix length from `0` to `32` without a leading zero or a sign; no netmask form and no bare address | IPv4 address and prefix length | the canonical address, `/` and the length; host bits are kept (`192.0.2.17/24` stays) |
| `cidr6` (version 3) | an `ipv6` text, `/` and a prefix length from `0` to `128` without a leading zero or a sign; no zone and no brackets | IPv6 address and prefix length | the canonical address, `/` and the length; host bits are kept |

The tables of valid and invalid samples of every type are test vectors (D.42 in Appendix D).

### 5.2 Conversion and failure

The conversion is made when the result of an extraction is built (§3.10), on the final text of each cell of a typed field,
after back-filling has finished (§3.7). A typed value is therefore a function of the text of its cell alone, and the options
decide on the text, not on the type: content and emptiness (§3.5), `required`, `carry`, `backfill` and the key of a template set
(§3.11) are unchanged by typing. The empty text is not converted and is never reported (it is not content, §3.5).

A text that is not valid for the type **stays a text**: its cell keeps the captured text and has no typed value, and the
extraction goes on. When the result is built, one warning per field reports it (TX1101: the number of cells whose text is not
valid, and the number of the first record that holds one); it has no input line, because rows are final only when the
extraction ends. With `ExtractOptions.StrictTypes` the first such cell fails the extraction instead (TX1102, no records,
§3.10). A record can therefore mix typed and untyped cells in one column, in the default mode only. In a template set each template
converts its own result before the join (§3.11).

### 5.3 Representation and equality

`FieldValue.Text` is always the captured text; the typed value is available beside it (§8.3): the type of the cell, its
canonical text (`Canonical`) and a value of the matching .NET type. Comparing typed values compares canonical texts, so the
decimals `1.50` and `1.5` are equal; a prefix keeps its host bits and its length, so `192.0.2.17/24` and `192.0.2.0/24` differ. Equality of `FieldValue` and `ExtractRecord` (§8.3) and
the equality of §11.3 are unchanged and compare texts, so a typed cell and a text cell with the same text are equal. Only the
comparison of an example (§2.5.5) compares typed fields by their typed value. In a vector (Appendix D) a typed value is written
as a JSON number or Boolean, or as its canonical text in a JSON string; an empty cell, and a cell whose text is not valid,
are written as the text that they hold. The engine returns .NET values and writes no JSON.

### 5.4 Why opt-in

- Every recorded output that the engine must reproduce is made of strings; the converted collection is in format version 1 and
  declares no type, so typing is covered by vectors of its own and cannot change a record that an existing template produces.
- A type needs a failure policy (§5.2), a string representation for round trips (the canonical text and, unchanged, the
  captured text) and a place in the equality definition (§5.3); each is stated once, here.
- Consumers that already post-process strings keep working: the text of a cell is always there.
- What a type accepts is part of the format (§2.8): a type name or a spelling added later is a new format version, so the
  tables of §5.1 are closed.

### 5.5 What typing does not have

No typed list (`as` with `collect` is TX0108), no enumeration, no user-defined type, no locale-dependent parsing, no signed
durations, and no setting of the type from the command or the device. Version 2 has in addition no fractions in `bytes` and no
textual durations; version 3 has both in the forms of §5.1. A template that needs one of the missing things captures the text and
converts it in the application.
