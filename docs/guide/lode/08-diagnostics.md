# Lode: diagnostics

Every problem that a reader, evaluator or validator finds is a diagnostic with a code. This chapter lists the codes and
the rules for positions, excerpts, ordering and lint warnings. The words MUST, MUST NOT and MAY in capitals have the
meanings of BCP 14. Examples are non-normative.

## 1. The model

| Member | Meaning |
|---|---|
| `Code` | `GBLDnnnn`; a code keeps its meaning and is never reused |
| `Severity` | `Info`, `Warning` or `Error` |
| `Message` | English text from the message template of the code |
| `Line`, `Column` | position, see [positions](#9-positions) |
| `ByteOffset` | offset in the input, see [positions](#9-positions) |
| `Excerpt` | bounded piece of the input, see [excerpts](#10-excerpts) |
| `Path` | data path such as `routes[0].path`, when known |
| `Source` | name of the document or schema, when known |

Only an `Error` makes an operation fail. In the tables, `<name>` in a message stands for a value that replaces it.
Each code has one severity.

| Range | Group |
|---|---|
| `GBLD00xx` | encoding and limits |
| `GBLD01xx` | lexical |
| `GBLD02xx` | syntax and directives |
| `GBLD03xx` | data model |
| `GBLD04xx` | expressions |
| `GBLD05xx` | schema and validation |
| `GBLD06xx` | lint |
| `GBLD07xx` | source generator, reported by the build |

## 2. Encoding and limits

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0001` | Error | invalid UTF-8 | the first invalid byte |
| `GBLD0002` | Error | byte order mark is not allowed | the mark |
| `GBLD0003` | Error | noncharacter `<code point>` | the character |
| `GBLD0004` | Error | control character `<code point>` is not allowed | the character |
| `GBLD0005` | Error | carriage return without line feed | the carriage return |
| `GBLD0010` | Error | document is larger than `<limit>` bytes | no position |
| `GBLD0011` | Error | nesting is deeper than `<limit>` | the token that opens the level |
| `GBLD0012` | Error | more than `<limit>` values | the first value over the limit |
| `GBLD0013` | Error | string or bytes value is longer than `<limit>` bytes | the literal or the operator that creates it |
| `GBLD0014` | Error | key, label or tag name is longer than `<limit>` bytes | the start of the key |
| `GBLD0015` | Error | number or duration is longer than `<limit>` characters | the literal, the tag argument or the operator that creates it |
| `GBLD0016` | Error | evaluation took more than `<limit>` steps | the expression being evaluated |
| `GBLD0017` | Error | more than `<limit>` imports | the `import` entry or `%schema` |
| `GBLD0018` | Error | imports are nested deeper than `<limit>` | the `import` entry |
| `GBLD0019` | Error | inputs are larger than `<limit>` bytes together | the `import` entry or `%schema` |
| `GBLD0020` | Error | expression or type has more than `<limit>` operators | the operator over the limit |
| `GBLD0021` | Error | evaluation creates more than `<limit>` bytes of strings | the operator or function |
| `GBLD0022` | Error | pattern is longer than `<limit>` bytes | the pattern |
| `GBLD0023` | Error | validation took more than `<limit>` steps | the value being checked |
| `GBLD0024` | Warning | more than `<limit>` diagnostics; the rest are dropped | no position |
| `GBLD0025` | Error | resolving took longer than `<limit>` | the reference |
| `GBLD0026` | Error | pattern size is larger than `<limit>` | the pattern |
| `GBLD0027` | Error | more than `<limit>` patterns | the pattern over the limit |
| `GBLD0028` | Error | evaluation is nested deeper than `<limit>` | the expression or type that exceeds it |
| `GBLD0029` | Error | host functions took longer than `<limit>` | the function name |

The limits are defined in [profiles and safety](05-profiles-and-safety.md#2-limits).

## 3. Lexical

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0101` | Error | unexpected character `<character>` | the character |
| `GBLD0102` | Error | string is not terminated | the opening quote |
| `GBLD0103` | Error | tab in a quoted string | the tab |
| `GBLD0104` | Error | invalid escape `<escape>` | the backslash |
| `GBLD0105` | Error | escape yields an unpaired surrogate or a noncharacter | the backslash |
| `GBLD0106` | Error | raw string is not terminated | the `r` |
| `GBLD0107` | Error | block comment is not terminated | the opening `/*` |
| `GBLD0108` | Error | `"""` must be followed by a line ending | the character after `"""` |
| `GBLD0109` | Error | line does not start with the margin | the first character of the line |
| `GBLD0110` | Error | multi-line string is not terminated | the opening `"""` |
| `GBLD0111` | Error | `"""` after other text does not close the string | the quotes |
| `GBLD0112` | Error | invalid number | the start of the literal |
| `GBLD0113` | Error | invalid duration | the start of the literal |
| `GBLD0114` | Error | duration is not a whole number of 100 nanosecond ticks | the start of the literal |
| `GBLD0115` | Error | invalid date, time or timestamp form | the start of the literal |
| `GBLD0116` | Error | date or time does not exist | the start of the literal |
| `GBLD0117` | Error | invalid base64 | the start of the literal |
| `GBLD0118` | Error | invalid hexadecimal bytes | the start of the literal |

A token that starts with a digit, after an optional sign, is read as the first of these that fits, and a malformed one
gets that code:

1. four digits, `-` and a digit start a date or timestamp (`GBLD0115`, as for `2026-1-2`);
2. two digits, `:` and a digit start a time (`GBLD0115`, as for `09:30`);
3. a decimal number followed directly by `d`, `h`, `m` or `s` is a duration (`GBLD0113`, as for `1s1h` and `1m`);
4. anything else is a number (`GBLD0112`, as for `1abc`).

`GBLD0104` includes a `\u{…}` escape above U+10FFFF. `GBLD0112` includes a number that is followed directly by an identifier
character, such as `1abc`, and a leading zero. `GBLD0115` includes more than 7 fraction digits and an offset outside
`-14:00` to `+14:00`, a narrower range than that of RFC 3339. `GBLD0116` includes a second of 60.
`GBLD0113` includes a duration outside the range of 100 nanosecond ticks in 64 bits and a leading zero in a duration
component, as in `01s`.

## 4. Syntax and directives

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0201` | Error | expected `<expected>` | the unexpected token |
| `GBLD0202` | Error | unexpected end of input, expected `<expected>` | the end of the input |
| `GBLD0203` | Error | missing separator | the token that follows without one |
| `GBLD0204` | Error | empty entry or element | the surplus `;` or `,` |
| `GBLD0205` | Error | whitespace is not allowed around `.` in a key | the whitespace |
| `GBLD0206` | Error | raw and multi-line strings cannot be keys or labels | the string |
| `GBLD0207` | Error | a tag takes at most one payload | the `,` |
| `GBLD0208` | Error | binary `-` needs whitespace, a line ending or a comment on each side | the `-` |
| `GBLD0220` | Error | unknown directive `<name>` | the `%` |
| `GBLD0221` | Error | directive `<name>` appears twice | the second `%` |
| `GBLD0222` | Error | directive after the first entry | the `%` |
| `GBLD0223` | Error | `%lode` must be the first directive | the `%` |
| `GBLD0224` | Error | invalid argument of `<name>` | the argument |
| `GBLD0225` | Error | version `<version>` is newer than the reader's `<version>` | the version |
| `GBLD0226` | Error | version `<version>` has another major version | the version |

`GBLD0225` is not reported when the lenient option is set; the reader reports `GBLD0602` instead.

After a complete entry or element, anything on the same line other than a separator or a closing character is `GBLD0203`,
so `v: 1 + 2` in the full profile is `GBLD0203` at the `+`. A line that starts with something that is no key, such as
`+ 1`, is `GBLD0201`.

## 5. Data model

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0301` | Error | `<construct>` is not allowed in the data profile | the first token of the construct |
| `GBLD0302` | Error | duplicate key `<key>` | the second key |
| `GBLD0303` | Error | `@<tag>` takes one string argument | the tag |
| `GBLD0304` | Error | invalid argument of `@<tag>` | the argument |
| `GBLD0305` | Error | unknown tag `@<tag>` | the tag |
| `GBLD0306` | Error | tag `@<tag>` is not registered for `<type>` | the tag |
| `GBLD0307` | Error | `<type>` needs a tag | the value |
| `GBLD0308` | Error | value does not fit `<type>` | the value |
| `GBLD0309` | Error | invalid JSON: `<reason>` | the first character that is wrong |
| `GBLD0310` | Error | string cannot be written: `<code point>` | no position |

`GBLD0302` points at the start of the later key path or label chain, also when the conflict is in a later segment of it.
`GBLD0309` points at the first character at which the input stops being the start of any JSON text, or at the end of an
input that is cut short. `GBLD0011` on a tag points at the `(` of the payload, and on a dotted key or label chain at the
segment or label that creates the level over the limit. `GBLD0014` on a tag name points at the `@`, and on a key path at
the segment that is too long.

`GBLD0302` covers every conflict of [desugaring](03-grammar.md#75-desugaring): the same full path written twice, adding to
a complete key and giving a value to a map that labels or dotted keys imply.

`GBLD0305` is reported only when the program rejects unknown tags, and then also in place of `GBLD0306` for an unknown
tag when a document is bound to a program type. `GBLD0306` to `GBLD0308` come from binding a document to a program
type, as do `GBLD0505` and `GBLD0506` for a missing or unknown field. `GBLD0308` is also a value that has no JSON form,
and `GBLD0309` is JSON input that [a converter](09-interop-and-canonical-form.md#1-json-to-lode) cannot read.

## 6. Expressions

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0401` | Error | unknown name `<name>` | the reference |
| `GBLD0402` | Error | reference cycle: `<names>` | the reference that closes the cycle |
| `GBLD0403` | Error | operator `<operator>` does not apply to `<kinds>` | the operator |
| `GBLD0404` | Error | unknown function `<name>` | the function name |
| `GBLD0405` | Error | function `<name>` is not allowed by this program | the function name |
| `GBLD0406` | Error | invalid arguments of `<name>` | the function name |
| `GBLD0407` | Error | arithmetic error: `<reason>` | the operator |
| `GBLD0408` | Error | no member or element `<name>` | the access |
| `GBLD0409` | Error | `...` does not apply to `<kind>` | the `...` |
| `GBLD0410` | Error | import `<reference>` cannot be resolved | the reference |
| `GBLD0411` | Error | import cycle: `<references>` | the reference that closes the cycle |
| `GBLD0412` | Error | invalid pattern `<pattern>` | the pattern |
| `GBLD0413` | Error | import `<reference>` is blocked by policy | the reference |
| `GBLD0414` | Error | name `<name>` is declared twice | the second name |
| `GBLD0415` | Error | function `<name>` failed or returned an invalid value | the function name |

`GBLD0412` covers patterns in expressions and in types. `GBLD0414` covers the
[scope rule](03-grammar.md#8-the-full-profile): a `let` name, `import` alias or `type` name declared twice in one map, a
`let` name or alias that equals a key of its map, a `type` declaration that uses a built-in name, and a field declared
twice in a record type.

## 7. Schema and validation

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0501` | Error | expected `<type>`, found `<kind>` | the value |
| `GBLD0502` | Error | `<value>` is outside `<range>` | the value |
| `GBLD0503` | Error | `<value>` does not match `<pattern>` | the value |
| `GBLD0504` | Error | length `<length>` is outside `<range>` | the value |
| `GBLD0505` | Error | field `<name>` is required | the map that lacks it |
| `GBLD0506` | Error | unknown field `<name>` | the key |
| `GBLD0507` | Error | rule failed: `<rule>` | the map the rule applies to |
| `GBLD0508` | Error | value matches none of `<alternatives>` | the value |
| `GBLD0509` | Error | tag `@<tag>` is not one of `<tags>` | the tag |
| `GBLD0510` | Error | type `<name>` is not found | the name |
| `GBLD0511` | Error | schema `<reference>` cannot be resolved | the `%schema` argument |
| `GBLD0512` | Error | schema `<reference>` is blocked by policy | the `%schema` argument |
| `GBLD0513` | Error | schema content does not match its `sha256` pin | the `%schema` argument |
| `GBLD0514` | Error | schema is larger than `<limit>` bytes | the `%schema` argument |
| `GBLD0515` | Warning | `%schema` is ignored here | the `%` |
| `GBLD0516` | Error | type `<name>` refers to itself without passing through data | the name |
| `GBLD0517` | Error | range `<range>` is empty | the range |
| `GBLD0518` | Error | invalid type term: `<reason>` | the term |
| `GBLD0519` | Error | default of `<name>` completes itself without end | the default |
| `GBLD0520` | Error | `<value>` must not equal `<literal>` | the value |

`GBLD0516` points at the reference that closes the cycle, taking the declarations in document order.

A program reports `GBLD0515` for a request body, which never chooses its schema.

## 8. Lint

Lint diagnostics are warnings and never change the data.

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0601` | Warning | bidirectional control character `<code point>` | the character |
| `GBLD0602` | Warning | version `<version>` is newer than the reader's; parsed leniently | the version |

The bidi controls that `GBLD0601` reports are U+061C, U+200E, U+200F, U+202A to U+202E and U+2066 to U+2069, in any
place of the document, comments and strings included. Each occurrence is one diagnostic.

## 9. Positions

- `Line` is 1-based. A line ends with LF or CR LF.
- `Column` is 1-based and counts UTF-16 code units, so a character outside the basic plane counts two and a tab counts
  one.
- `ByteOffset` is the 0-based offset in the UTF-8 input.
- A diagnostic without a position has `Line` 0, `Column` 0 and `ByteOffset` -1.
- At the end of input the position is one column after the last character.
- For `GBLD0001` the column counts the characters before the invalid byte on its line. An encoded surrogate, such as the
  bytes `ED A0 80`, is invalid from its first byte, so `ByteOffset` is that of `ED`.
- A diagnostic on an evaluated or validated value points at the text that produced it, in the document that holds it.

In the following data-profile document the diagnostic is `GBLD0301` at line 2, column 10:

```text
name: "api"
retries: (1 + 2)
```

## 10. Excerpts

The excerpt is the input from the reported position to the end of that line. It is at most 80 UTF-16 code units, cut so
that no surrogate pair is split. Control characters, bidi controls, U+2028 and U+2029 in it are replaced by `?`. The excerpt is empty for
a diagnostic without a position, at the end of input and for `GBLD0001`.

Every placeholder that a message fills from the document, such as a key, a tag name, a pattern, a rule or the list of
names of a cycle, is cut to 64 code units and followed by `...` when it was longer, with the same replacements.

## 11. Order and recovery

A reader stops at the first error of groups `00` to `04`, so it reports at most one of them, plus the warnings found
before it. A validator reports every violation of the data, up to `MaxDiagnostics`, not only the
first. A breached limit stops any operation, except
`MaxDiagnostics`.

Diagnostics are returned sorted by line, then column, then code, except `GBLD0024`, which comes last. Diagnostics equal in
all three keep the order in which they were found.

At most `MaxDiagnostics` diagnostics are returned, followed by `GBLD0024` when more were found. `GBLD0024` is always
last, although it has no position. An error takes the place
of a warning that is already kept when the list is full. An operation that found an error fails even if the error was
dropped, and a validator MAY stop once the list holds `MaxDiagnostics` errors.

## 12. Source generator

These are build diagnostics of the [source generator](11-dotnet-binding-and-aot.md#2-serializer-metadata). A reader never
reports them.

| Code | Severity | Message | Points at |
|---|---|---|---|
| `GBLD0701` | Error | type `<type>` is not supported | the member |
| `GBLD0702` | Error | invalid registry: `<reason>` | the attribute |
| `GBLD0703` | Error | registry file `<path>` is missing, out of date or not needed | the file |
