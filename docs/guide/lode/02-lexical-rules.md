# Lode: lexical rules

This chapter defines the characters of a Lode document and the tokens they form. The syntax that combines the tokens is in
[the grammar](03-grammar.md), and the values they produce are in [the data model](04-data-model.md). The words MUST,
MUST NOT, SHOULD and MAY in capitals have the meanings of BCP 14 (RFC 2119 and RFC 8174). Examples are non-normative.

## 1. Encoding and characters

A document MUST be UTF-8 without a byte order mark. A reader MUST reject:

- bytes that are not valid UTF-8, including encoded surrogates;
- Unicode noncharacters;
- the control characters U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F and U+007F, written literally.

Bidirectional control characters are accepted. A reader SHOULD report them as a lint warning, because they can make text
display in an order that differs from the order it is read in.

## 2. Whitespace and line endings

Whitespace is the space and the horizontal tab. A line ends with LF or CR LF; a CR that is not followed by LF is an
error. A reader treats the input as if it ended with a line ending.

Indentation carries no meaning, except in front of the closing delimiter of a
[multi-line string](#63-multi-line-strings). Where a line ending separates entries and where it is plain whitespace is
described in [the grammar](03-grammar.md#2-separators).

## 3. Comments

| Form | Meaning |
|---|---|
| `// text` | comment to the end of the line |
| `/* text */` | block comment, which may be nested |
| `/// text` | documentation comment for the entry that follows |
| `/-` | removes the whole entry that follows |

A documentation comment is kept in the syntax tree and has no effect on the data. A line that starts with four or more
slashes is an ordinary comment. A block comment that spans lines counts as a line ending.

`/-` stands where an entry can start. The entry after it MUST be syntactically valid; it is read and then dropped,
together with its separator.

The characters `/-` are always the removal marker, also inside an expression, where no entry can start and they are
therefore an error. A division by a negative number is written with a space: `10 / -2`, not `10/-2`.

```lode
/// Where the service listens.
listen {
  host: "0.0.0.0"      // all interfaces
  /- port: 8080
  port: 9090
}
```

## 4. Names and keys

An identifier starts with an ASCII letter or `_` and continues with ASCII letters, digits, `_` and `-`. A key that does
not have this form is written as a quoted string, as in `"content type": "text"`.

A tag name is one identifier or several joined by `.`, such as `@acme.shapes.Circle`. Tag names are case-sensitive.

### 4.1 The minus sign in identifiers

`-` is an identifier character, so `build-id` and `a-b` are single names. Configuration keys and HTTP-style names use
the hyphen often, and they need no quotes.

The consequence applies to expressions of the full profile: the binary minus MUST have whitespace, a line ending or a
comment on each side.
`(a - b)` subtracts, `(a-b)` reads the name `a-b`, and `(a -b)` is an error. A `-` directly before an operand, where an
operator cannot stand, is the sign of a literal when it touches a digit and the unary minus otherwise.

## 5. Reserved words

`null`, `true` and `false` are values where a value is expected. Where a key is expected they are ordinary keys, so
`true: 1` is an entry with the key `true`.

The full profile uses `let`, `type`, `import`, `as`, `where`, `for`, `in` and `if`. They are keywords only in the
positions the grammar gives them, and stay usable as keys everywhere. A document of the data profile therefore means the
same under the full profile.

```lode
type: "queue"
where: "eu-west"
let: 3
```

## 6. Strings

### 6.1 Quoted strings

A quoted string stands between double quotes on one line. A literal control character, including a tab, MUST NOT appear
in it.

| Escape | Character |
|---|---|
| `\"`, `\\`, `\/` | the character itself |
| `\b`, `\f`, `\n`, `\r`, `\t` | backspace, form feed, line feed, carriage return, tab |
| `\uXXXX` | a UTF-16 code unit |
| `\u{X}` | a scalar value, 1 to 6 hexadecimal digits |

A `\uXXXX` escape of a high surrogate followed at once by a `\uXXXX` escape of a low surrogate is one scalar value. Any other
escape is an error, as is an escape that yields an unpaired surrogate or a noncharacter. There are no strings without
quotes.

### 6.2 Raw strings

A raw string starts with `r`, one or more `#` and a quote, and ends with a quote and the same number of `#`. It has no
escapes and may span lines; a line ending inside it becomes LF.

```lode
pattern: r#"^\d+\s"quoted"$"#
```

### 6.3 Multi-line strings

A multi-line string opens with `"""` followed by a line ending, and closes with `"""` preceded on its line only by
whitespace, which is the margin. What may follow a value, such as `;` or `,`, may follow the closing delimiter on the
same line.

- Each content line MUST start with exactly the margin, which is removed. A line that holds only whitespace and does not
  start with the margin is an empty line.
- The line ending after the opening delimiter and the one before the closing delimiter are not part of the value. The
  other line endings become LF.
- The escapes of quoted strings apply. Three quotes in a row in the content need an escape.

```lode
motd: """
    Hello,
      world
    """
```

The value of `motd` is `Hello,` then a line feed, two spaces and `world`.

A multi-line string is a value only. It is not a key or a block label, and neither is a raw string.

### 6.4 Interpolated strings

In the full profile, a string prefixed with `t` may contain `${ … }`, which holds an expression. The expression is read
with the expression rules, so it may contain strings of its own. `\$` writes a literal dollar sign, and a `$` that is not
followed by `{` is literal. The text of an
interpolated string stays on one line; inside `${ … }` a line ending is whitespace, as in parentheses. Plain strings
never interpolate.

```lode
url: t"https://${listen.host}:${listen.port}/"
```

### 6.5 Prefixes

The prefixes `b`, `x`, `t` and `r` are part of the string only when no character separates them from what follows.
`b"AA=="` is a byte value, while `b "x" { }` is a block with the key `b` and the label `x`.

## 7. Numbers

| Form | Example | Kind |
|---|---|---|
| decimal integer | `42`, `-7`, `1_000` | Integer |
| hexadecimal integer | `0xFF` | Integer |
| binary integer | `0b1010` | Integer |
| with a fraction | `19.90` | Number |
| with an exponent | `6.02e23` | Number |

A number MAY start with `+` or `-`. A decimal integer part has no leading zeros. `_` MAY separate two digits. A fraction
has digits on both sides of the point, so `1..5` is read as `1`, `..` and `5`. The prefixes `0x` and `0b` are lower case.

There is no literal for infinity or not-a-number; see [the data model](04-data-model.md#4-numbers).

A literal MUST NOT be followed directly by an identifier character (a letter, a digit, `_` or `-`): `1abc` is an error,
not two tokens.

## 8. Durations

A duration literal is one or more pairs of a number and a unit with nothing between them, with an optional leading `-`.

| Unit | Meaning |
|---|---|
| `d` | 24 hours |
| `h` | hour |
| `min` | minute |
| `s` | second |
| `ms` | millisecond |

The units appear from the largest to the smallest, each at most once. Each number is written as a decimal
[number](#7-numbers): it has no leading zeros, and `_` MAY separate two digits, as in `1_000ms`. It MAY have a fraction.
The total MUST be a whole number of 100 nanosecond ticks. `m` is not a unit.

```lode
timeout: 1h30min
poll: 250ms
half: 0.5min
```

## 9. Dates, times and timestamps

| Literal | Form | Example |
|---|---|---|
| date | `yyyy-MM-dd` | `2026-12-12` |
| time | `HH:mm:ss`, optional fraction | `09:30:00` |
| timestamp | date, `T`, time, then `Z` or `±HH:mm` | `2026-12-12T09:30:00Z` |

The fields are those of RFC 3339. `T` and `Z` are upper case, seconds are required, a fraction has at most 7 digits and
the second `60` is not accepted. A year is 0001 to 9999, and an offset lies between `-14:00` and `+14:00`,
which is narrower than RFC 3339 allows. A literal that names a date or time that does not exist is an
error.

The longest literal wins: `2026-12-12` is a date, also inside an expression, where a subtraction needs spaces around
the minus. In `(open ? 10:00:00 : 12:00:00)` the colons inside a time belong to the time.

## 10. Bytes

`b"…"` holds base64 as in RFC 4648 section 4, with padding. `x"…"` holds an even number of hexadecimal digits. Neither
form allows escapes or whitespace.

```lode
token: b"SGVsbG8="
magic: x"cafe01"
```

## 11. References

In the full profile, a reference is a name, or `$` for the root of the document, followed by any number of `.name` and
`[index]` steps written without spaces. `port: $.listen.port` takes the value of another entry. The data profile has no
references.

## 12. Punctuation

| Characters | Use |
|---|---|
| `:` | between a key and its value |
| `;` | separates entries |
| `,` | separates list elements and function arguments |
| `{ }` | maps and blocks |
| `[ ]` | lists and index steps |
| `( )` | tag payloads and expressions |
| `.` | dotted keys, tag names, references |
| `@` | starts a tag |
| `%` | starts a directive |

The operators of expressions and type declarations are listed with their productions in
[the grammar](03-grammar.md#8-the-full-profile).
