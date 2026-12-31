# Lode: grammar

This chapter is the syntax of Lode in ABNF (RFC 5234, with the case-sensitive strings of RFC 7405), followed by the
rules that ABNF cannot express. The tokens are explained in [the lexical rules](02-lexical-rules.md). The blocks of this
chapter are also kept as one file, `docs/guide/lode/lode.abnf`. The words MUST, MUST NOT and MAY in capitals have the
meanings of BCP 14. Examples are non-normative. Every construct of this chapter and of
[the lexical rules](02-lexical-rules.md) exists since version 1.0; a construct that a later minor version adds is marked
with that version where it is defined.

## 1. Documents and directives

A document holds optional directives and then either one value or a list of entries without braces. The entries form the
root map. A document with neither is an empty map. A file that holds a document has the extension `.lode`.

```abnf
; ---- documents and directives ----
document          = gap *directive-line [root gap]
root              = entries / value
entries           = entry *(entry-sep entry) [entry-sep]

directive-line    = directive s line-end gap
directive         = version-directive / profile-directive / schema-directive
version-directive = %s"%lode" 1*ws version-number
version-number    = version-part ["." version-part]
version-part      = "0" / (%x31-39 *DIGIT)
profile-directive = %s"%profile" 1*ws (%s"data" / %s"full")
schema-directive  = %s"%schema" 1*ws quoted-string [1*ws %s"sha256:" 64HEXDIG]
```

Each directive stands on a line of its own, before the first entry, and appears at most once. `%lode`, when present, MUST
be the first directive. A directive that the reader does not know is an error.

```lode
%lode 1
%schema "orders.schema.lode#Config"

name: "orders-api"
```

To tell a single value from a list of entries, a reader looks at what follows the first token: `:`, `{`, `.` or a string
label make it an entry. In the full profile, a dotted name such as `a.b` with no `:`, `{` or label after it is a
reference value.

## 2. Separators

```abnf
; ---- whitespace, comments and separators ----
ws                = SP / HTAB
newline           = LF / CR LF
line-comment      = "//" *comment-char
comment-char      = HTAB / %x20-7E / %x80-10FFFF
; A block comment ends at its first "*/" that does not close a nested comment. A spanning comment
; holds a line ending between its outer delimiters, a nested comment's included.
block-comment     = inline-comment / spanning-comment
inline-comment    = "/*" *inline-item 1*"*" "/"
inline-item       = inline-other / inline-comment / 1*"*" inline-other
inline-item       =/ 1*"/" (inline-other / inline-comment)
inline-other      = HTAB / %x20-29 / %x2B-2E / %x30-7E / %x80-10FFFF
spanning-comment  = "/*" *inline-item line-break *(inline-item / line-break) 1*"*" "/"
line-break        = newline / spanning-comment / 1*"*" newline
line-break        =/ 1*"/" (newline / spanning-comment)

; The end of input counts as a line ending wherever line-end or newline is required.
s                 = *(ws / inline-comment)
space             = 1*(ws / block-comment / [line-comment] newline)
blank             = 1*(ws / inline-comment)
gap               = *(ws / block-comment / [line-comment] newline)
line-end          = ([line-comment] newline) / spanning-comment

entry-sep         = (s ";" gap) / (s line-end gap [";" gap])
list-sep          = (s "," gap) / (s line-end gap ["," gap])
```

Entries are separated by a line ending or a `;`. The semicolon is optional when each entry has its own line. A `;`
together with the line endings around it is one separator, and a `;` MAY follow the last entry. Two `;` with no entry
between them, and a `;` before the first entry, are errors. A block comment counts as a line ending only when a line ending stands between its delimiters, nested comments
included. Entries on one line MUST be separated by `;`, also after a
`}` or `]`.

A line ending separates entries only after a complete entry. Before that it is whitespace: after `:`, between a key or a
label and its `{`, between `key` and `:`, after an operator, and inside parentheses. Inside brackets and braces it
separates elements or entries, again only after a complete one.

```lode
timeout:
  30s
service "billing"
{
  port: 8080
}
```

A value does not continue on the next line unless something is open. In the following document the second line is a new
entry, which is not valid; the intended sum is written `port: (8080 + 1)` in the full profile.

```text
port: 8080
  + 1
```

The pretty form has one entry per line and no `;`. The compact form is one line, separates entries with `;` and list
elements with `,`, and needs no line endings.

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"]
```

## 3. Entries, blocks and keys

```abnf
; ---- entries ----
entry             = ["/-" gap] (pair / block)
pair              = key-path gap ":" gap value
block             = key-path *(space label) gap map
key-path          = key *("." key)
key               = identifier / quoted-string
label             = quoted-string
identifier        = (ALPHA / "_") *(ALPHA / DIGIT / "_" / "-")
```

No whitespace stands around the `.` of a key path. A label is preceded by whitespace or a comment, so `b"x" { }` is not a
block.

```lode
listen { host: "0.0.0.0"; port: 8080 }
log.level: "info"
"content type": "text/plain"
```

## 4. Values

```abnf
; ---- values ----
value             = scalar / list / map / tag
scalar            = null / boolean / timestamp / date / time / duration
scalar            =/ float-number / integer / string / bytes
null              = %s"null"
boolean           = %s"true" / %s"false"

map               = "{" gap [entry *(entry-sep entry) [entry-sep]] s "}"
list              = "[" gap [value *(list-sep value) [list-sep]] s "]"

tag               = "@" tag-name ["(" gap [payload gap] ")"]
tag-name          = identifier *("." identifier)
payload           = value
```

List elements are separated by a line ending or a `,`, and a `,` MAY follow the last one.

A tag takes at most one payload, and `@name()` is the same as `@name`. The `(` MUST touch the tag name: `@Empty (1)` is not a tag with a payload.

```lode
route: @Get({
  path: "/orders"
  handler: "List"
})
allowed-ips: [
  @ip("10.0.0.1")
  @ip("10.0.0.2"),
]
```

## 5. Strings and bytes

```abnf
; ---- strings and bytes ----
string            = quoted-string / raw-string / multiline-string
quoted-string     = DQUOTE *(quoted-char / escape) DQUOTE
quoted-char       = %x20-21 / %x23-5B / %x5D-7E / %x80-10FFFF
escape            = "\" (DQUOTE / "\" / "/" / %s"b" / %s"f" / %s"n" / %s"r" / %s"t")
escape            =/ "\" %s"u" 4HEXDIG
escape            =/ "\" %s"u{" 1*6HEXDIG "}"
; Bounded by prose: both runs of "#" have the same length, and the body ends at the first
; quote that is followed by that many.
raw-string        = %s"r" 1*"#" DQUOTE *(comment-char / newline) DQUOTE 1*"#"
multiline-string  = 3DQUOTE newline *(multiline-line newline) *ws 3DQUOTE
; A line never holds three quotes in a row.
multiline-line    = *([DQUOTE [DQUOTE]] (multiline-char / escape)) [DQUOTE [DQUOTE]]
multiline-char    = HTAB / %x20-21 / %x23-5B / %x5D-7E / %x80-10FFFF

bytes             = base64-bytes / hex-bytes
base64-bytes      = %s"b" DQUOTE *(ALPHA / DIGIT / "+" / "/" / "=") DQUOTE
hex-bytes         = %s"x" DQUOTE *(2HEXDIG) DQUOTE
```

## 6. Numbers, durations and timestamps

```abnf
; ---- numbers ----
sign              = "+" / "-"
digits            = DIGIT *(["_"] DIGIT)
decimal-integer   = "0" / (%x31-39 *(["_"] DIGIT))
integer           = [sign] (%s"0x" hex-digits / %s"0b" binary-digits / decimal-integer)
hex-digits        = HEXDIG *(["_"] HEXDIG)
binary-digits     = BIT *(["_"] BIT)
float-number      = [sign] decimal-integer (fraction [exponent] / exponent)
fraction          = "." digits
exponent          = ("e" / "E") [sign] digits

; ---- durations, dates and times ----
duration          = ["-"] 1*(duration-number unit)
duration-number   = decimal-integer ["." digits]
unit              = %s"min" / %s"ms" / %s"d" / %s"h" / %s"s"

date              = 4DIGIT "-" 2DIGIT "-" 2DIGIT
time              = 2DIGIT ":" 2DIGIT ":" 2DIGIT ["." 1*7DIGIT]
timestamp         = date %s"T" time offset
offset            = %s"Z" / (sign 2DIGIT ":" 2DIGIT)
```

## 7. Rules outside the ABNF

### 7.1 Tokens

The longest token wins. A literal or a reserved word MUST NOT be followed directly by an identifier character;
[the lexical codes](08-diagnostics.md#3-lexical) say which code a number that breaks this rule gets. A block
comment nests: each `/*` inside it needs its own `*/`.

A string prefix, the `(` of a tag and the `?` of an optional field are glued: no whitespace or comment stands between
them and their neighbour.

A `-` that touches a digit is the sign of a number or duration literal. It is the unary minus only before anything else,
so `(-1)` holds the integer `-1`.

`/-` is always [the removal marker](02-lexical-rules.md#3-comments), never `/` followed by `-`, although the ABNF of
`multiplicative` admits that. So `(10 / -2)` divides and `(10/-2)` is an error.

A `.` that follows a tag name and precedes a name belongs to the tag name: `@a.b` is one tag. Access on a tag value
needs the parentheses, as in `@a().b`.

The `>` that closes `list<` or `map<` is a token of its own, so `>=` there is `>` followed by `=`.

### 7.2 Strings

A raw string ends at the first quote that is followed by as many `#` as opened it; ABNF cannot count, so this rule bounds
`raw-string`. The content of a multi-line string does not contain `"""`, and its margin is removed as described in
[the lexical rules](02-lexical-rules.md#63-multi-line-strings) (indentation stripping). In an interpolated
string, `${` always starts an interpolation.

### 7.3 Look-ahead

A reader decides each of these with a look-ahead of at most three tokens, skipping whitespace and comments. Where a line
ending separates entries needs one.


- After a key or a label, `:`, `{` or a further label continues the entry, also on a later line.
- After a type declaration, a line that starts with `where` followed by `(` continues the declaration. `where:` is a new
  entry.
- In a type, `|`, `&` and `=` stand on the same line as what precedes them; the line may end after them. A line that
  starts with one of them does not continue the line before.
- `let` followed by an identifier, `type` followed by an identifier and `import` followed by a string and `as` start the
  keyword forms. Otherwise the word is a key.
- `[` followed by `for` starts a comprehension inside an expression. A list inside an expression MUST NOT begin with the
  name `for`.
- `null`, `true` and `false` are always values: never a reference and never a type name. ABNF cannot exclude words, so
  this rule bounds `reference`, the first `identifier` of `call` and the `identifier` of `type-term`.

### 7.4 Ranges of values

The ABNF admits more than the language. A reader also checks:

- that there is no byte order mark, no forbidden control character and no noncharacter
  ([encoding](02-lexical-rules.md#1-encoding-and-characters));
- that no escape yields an unpaired surrogate or a noncharacter;
- the calendar, the order of duration units and the limits of offsets;
- the base64 padding and the format of standard tag arguments;
- that `%lode` is the first directive and no directive appears twice.

The end of input counts as a line ending wherever the grammar requires one, so a last line without LF is valid.

### 7.5 Desugaring

Block forms and dotted keys are shorthand. A reader rewrites them (desugaring) before it builds the data.

| Written | Means |
|---|---|
| entries without braces | the root map |
| `k { … }` | `k: { … }` |
| `k "a" "b" { … }` | `k: { a: { b: { … } } }` |
| `a.b: v` | `a: { b: v }` |

A quoted key such as `"a.b"` is one key and is never split.

A map that exists only because a label or a dotted segment implies it is open: further labels and dotted keys add to it.
`service "a" {}` and `service "b" {}` give one `service` map with two keys, and `log.level: "info"` with
`log.file: "a.log"` give one `log` map. The merged map keeps the order in which its keys first appear.

A key given a value with `:`, and the key that names a block's body (the last label, or the key of a block without
labels), is complete. Writing the same full path twice is a duplicate key error, as in two `service "a" {}` blocks.
So is adding to a complete key through a label or a dotted key, and giving an open map a value: `log.level: "info"`
followed by `log: { file: "a.log" }` is an error.

```lode
service "billing" { port: 8080 }
service "shipping" { port: 8081 }
log.level: "info"
log.file: "a.log"
```

The canonical writers of the library write `k: { … }` in place of all the shorthand forms.

## 8. The full profile

The full profile adds to the productions above; it removes none. Every document of the data profile therefore parses the
same way under it. Under the data profile, every production that appears only in this section is an error.
The scope of a `let` name, an `import` alias and a `type` name is the map that holds its entry. In one map, each `let`
name and alias is declared once and equals no key of that map, and each `type` name is declared once. A record type
declares each field once.

Expressions stand only inside `( … )`, inside `${ … }` of an interpolated string, as a tag payload and inside
`where ( … )`. Elsewhere a full-profile value is a literal, a list, a map, a tag, an interpolated string, a reference or
a parenthesized expression.

```abnf
; ---- full profile: values and entries ----
value             =/ template-string / paren-expression / reference
payload           =/ expression
entry             =/ ["/-" gap] (let-entry / type-declaration / import-entry / spread)
list              =/ "[" gap list-item *(list-sep list-item) [list-sep] s "]"
list-item         = value / spread

let-entry         = %s"let" blank identifier gap ":" gap value
import-entry      = %s"import" blank quoted-string blank %s"as" blank identifier
spread            = "..." (reference / paren-expression)
paren-expression  = "(" gap expression gap ")"

template-string   = %s"t" DQUOTE *template-part *"$" DQUOTE
template-part     = template-char / escape / "\$" / *"$" interpolation
template-part     =/ 1*"$" (template-other / escape / "\$")
template-char     = %x20-21 / %x23 / %x25-5B / %x5D-7E / %x80-10FFFF
template-other    = %x20-21 / %x23 / %x25-5B / %x5D-7A / %x7C-7E / %x80-10FFFF
interpolation     = "${" gap expression gap "}"

; null, true and false are values, never the start of a reference.
reference         = (identifier / "$") *reference-step
reference-step    = "." identifier / "[" (integer / quoted-string) "]"
```

Operators, from the loosest binding to the tightest:

```abnf
; ---- full profile: expressions ----
expression        = coalesce [gap "?" gap expression gap ":" gap expression]
coalesce          = or *(gap "??" gap or)
or                = and *(gap "||" gap and)
and               = equality *(gap "&&" gap equality)
equality          = relational *(gap ("==" / "!=") gap relational)
relational        = additive *(gap ("<=" / ">=" / "<" / ">" / "=~") gap additive)
; A binary minus has whitespace, a line ending or a comment on each side.
additive          = multiplicative *(gap "+" gap multiplicative / space "-" space multiplicative)
multiplicative    = unary *(gap ("*" / "/" / "%") gap unary)
unary             = ["!" / "-"] postfix
postfix           = (call / primary) *access
call              = identifier *("." identifier) arguments
access            = "." identifier / "[" gap expression gap "]"
arguments         = "(" gap [expression *(gap "," gap expression)] gap ")"
primary           = value / comprehension
comprehension     = "[" gap %s"for" space identifier space %s"in" space expression
                    [space %s"if" space expression] gap ":" gap expression gap "]"
```

The minus sign follows [the identifier rule](02-lexical-rules.md#41-the-minus-sign-in-identifiers). The language has no
user functions and no recursion; a call names a function of the standard library or one that the host allows.

Type declarations have their own productions:

```abnf
; ---- full profile: types ----
type-declaration  = %s"type" blank identifier gap ":" gap type *(gap where-clause)
where-clause      = %s"where" gap paren-expression
type              = type-choice
type-choice       = type-all *(s "|" gap type-all)
type-all          = type-term *(s "&" gap type-term)
type-term         = record-type / list-type / map-type / tag-type / range / bound
; identifier here is never null, true or false.
type-term         =/ length / pattern / identifier / scalar
record-type       = "{" gap [field *(entry-sep field) [entry-sep]] s "}"
field             = key ["?"] gap ":" gap type [s "=" gap value]
list-type         = %s"list<" gap type gap ">"
map-type          = %s"map<" gap type gap "," gap type gap ">"
tag-type          = "@" tag-name ["(" gap type gap ")"]
range             = scalar ".." scalar
bound             = ("<=" / ">=" / "!=" / "<" / ">") gap scalar
length            = %s"len(" gap (range / bound / integer) gap ")"
pattern           = "=~" gap quoted-string
```

`&` binds tighter than `|`. A default after `=` belongs to the whole field type. Record fields are separated like
entries.

```lode
%lode 1
%profile full

let base-port: 8000
type Listen: {
  host: string = "127.0.0.1"
  port: int & 1..65535
  tls?: bool
}
listen { port: (base-port + 3) }
```
