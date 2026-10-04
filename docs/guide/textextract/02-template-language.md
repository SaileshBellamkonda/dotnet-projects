# TextExtract — Template language

## 2. The template language

### 2.1 A first look

This template turns a two-column interface table into records. It is *verified*: run over the input below, it yields the two
records shown.

```textextract
textextract 1

field IFACE  `\S+`
field STATUS `up|down`
field VLAN   `\d+`

state Start
  match `Interface\s+Status`
  match `{{IFACE}}\s+{{STATUS}}\s+{{VLAN}}\s*$` then emit
```

```text
Interface  Status  VLAN
Gi0/1      up      10
Gi0/2      down    20
```

```text
{"IFACE": "Gi0/1", "STATUS": "up", "VLAN": "10"}
{"IFACE": "Gi0/2", "STATUS": "down", "VLAN": "20"}
```

Reading it: `field` declares a column and the regular expression fragment that recognizes its value; `state` opens a group of
rules; each `match` line gives a pattern that must match **from the first character of the line** (there is no implicit
search later in the line), and `{{NAME}}` inside a pattern inserts a field's fragment as a capture. `then emit` closes the
record. The first rule matches the header line and does nothing else, which simply consumes it.

### 2.2 File layout

A template is one text file (conventional extension `.textextract`). Its content is a sequence of lines. Every line is
blank, a comment, or one directive (optionally followed by a comment).

1. **Header**: the first directive must be `textextract 1`, `textextract 2` or `textextract 3`. The number is the format
   version; this document specifies versions 1, 2 and 3. Which versions a reader accepts, and when the number changes, is in
   §2.8. Comments and blank lines may precede it.
2. **Fields**: one `field` directive per output column. Fields must precede the first `state`. At least one is required. In
   version 3, `fragment` directives (§2.5.1) may stand anywhere after the header and before the first `state`, among the
   fields.
3. **End-of-input policy**: an optional `at-end` directive (default `emit`). It may appear anywhere after the header and
   at most once.
4. **States**: one `state` directive per state, each followed by its `match` lines. At least one state is required. The
   **first state declared is the initial state**.
5. **Examples** (versions 2 and 3): any number of `example` blocks (§2.5.5), after the last field, state and rule. An example
   takes no part in extraction.

A `match` line belongs to the closest preceding `state` line. Indentation and blank lines carry no meaning; by convention
`match` lines are indented two spaces and states and fields start at column 1.

### 2.3 Lexical rules

#### 2.3.1 Encoding and line terminators

The API takes already-decoded text (`string`), so encoding is the caller's concern; files should be UTF-8 without a byte-order
mark. A leading U+FEFF of a template, catalog or legacy text is ignored (positions count from the character after it, §6.1);
the text of an extraction is never altered (§3.2). A **line terminator** is LF, CR LF, or a lone CR. No other
character (form feed, vertical tab, NEL, U+2028, U+2029) ends a line. A final line without terminator is a line. The
terminator is not part of the line.

#### 2.3.2 Whitespace

Space and tab are whitespace. Whitespace separates tokens and is otherwise insignificant outside
pattern and string literals. It is required only between two adjacent words (for example `field` and its name). Any other
character that is not part of a token (including non-ASCII letters, `=`, `;`, `:`) is an error (TX0004).

#### 2.3.3 Comments

`#` outside a literal starts a comment that runs to the end of the line. A comment may follow a directive on the same line.
Comments are ignored by the engine; the importer copies the comments of the source file ([converter §3.3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#33-converting-a-template)).
A comment may hold any character except CR and LF, control characters included: nothing in it is examined, so an
unbalanced backtick, quote or brace there is harmless.

#### 2.3.4 Words and names

A **word** is a maximal run of `A-Z a-z 0-9 _ -`. Keywords are words (§2.3.8). Names are words that satisfy:

- **Field name**: `[A-Za-z_][A-Za-z0-9_]*`, at most 64 characters (the default; §7). Made unique
  **ignoring case** (so `Vlan` and `VLAN` cannot both be declared), because consumers commonly lower-case record keys.
  The name appears unchanged in the output. A *reference* to a field (§2.6) must nevertheless spell the name exactly as it
  was declared: `{{VLAN}}` does not refer to a field declared `Vlan` (TX0306).
- **State name**: `[A-Za-z0-9_]+`, at most 64 characters, case-sensitive. A digit may come first (E.NAMES-1).
- Neither may equal a reserved word (§2.3.8). Reserved words are matched case-sensitively, so a field named `KEY` is fine and
  a field named `key` is not.

#### 2.3.5 Pattern literals

A pattern literal is delimited by backticks and contains a regular expression with optional field references (§2.6):

- Everything between the delimiters is taken **literally**, including backslashes, spaces, tabs, `#` and `"`. Leading and
  trailing spaces inside the literal are part of the pattern.
- A backtick inside a literal is written as two backticks. The literal ends at the first single backtick.
- A literal must close on the line it starts on (TX0006). It may not contain control characters other than tab (TX0005).
- It may be empty only where a directive allows it; an empty **field** pattern is an error (TX0113) and an empty **rule**
  pattern is valid (it matches every line, even an empty one).
- The **length** of a literal, for the limits of §7, is the number of characters of its decoded text (a doubled backtick
  counts one).

#### 2.3.6 String literals

A string literal is delimited by double quotes. Inside, `\"` is a double quote and `\\` is a backslash; any other backslash
sequence is an error (TX0008). It must close on its line (TX0007) and may not contain control characters other than tab
(TX0005). Strings are used by `placeholder` and `abort` and, in a template of version 2 or 3, by `example` (its name) and `expect`
(its values).

#### 2.3.7 Punctuation

The only punctuation tokens are the comma (between actions and, in a template of version 2 or 3, between the cells of an `expect`
line) and `#`.

#### 2.3.8 Reserved words

| Group | Words |
|---|---|
| Directive keywords | `textextract`, `field`, `at-end`, `state`, `match` |
| Clause keywords | `then`, `emit`, `discard` |
| Actions | `emit`, `reset`, `reset-all`, `fall-through`, `goto`, `stop`, `finish`, `abort` |
| Field options | `carry`, `backfill`, `collect`, `required`, `key`, `placeholder` |
| Reserved for later versions | `type`, `as`, `include`, `default`, `import`, `catalog`, `entry`, `uses` |

Of the last group, `catalog`, `entry` and `uses` are the keywords of the catalog language (§8.7). `as` has a meaning in a
template of version 2 or 3 (§2.5.1) and none in version 1; `default` has a meaning in version 3 only (§2.5.1); `type`,
`include` and `import` have no meaning in any version. What reserving a word promises to later versions of the format is in
§2.8.

**Words of version 2.** In a template whose header is `textextract 2` or `textextract 3`, `as` is the word of the type
annotation, which follows a field pattern (§2.5.1), and `example`, `input` and `expect` are keywords at the start of a line
(§2.5.5). The names of the types (`int`, `uint`, `bool`, `ipv4`, `ipv6`, `mac`, `duration`, `bytes`, and in version 3
`decimal`, `cidr4`, `cidr6`) are read only as the word after `as`; they are not keywords. `example`, `input` and `expect` are **not reserved**: they are keywords of the files of versions 2 and 3 only. In a
file of version 1 they are ordinary words, `example`, `input` or `expect` at the start of a line is an unknown keyword
(TX0011) as before, and each of them is a valid field name or state name in every version, since a name is never read at the
start of a line. The keywords that TX0010 lists stay the five directive keywords in every version (§6.2). `as` stays reserved in every version, so it is no name in version 2 or 3 either (TX0111). `type` stays reserved and
has no meaning in any version: after a field pattern it is an unknown option (TX0105) under every header, and at the start of
a line an unknown keyword (TX0011).

**Words of version 3.** Version 3 reads the words of version 2 and two more. `fragment` is a keyword at the start of a line
(§2.5.1). It is **not reserved**: a field or a state may be named `fragment` in any version, and in a file of version 1 or 2 the
word at the start of a line is an unknown keyword (TX0011). `default` is the field option that gives a value to an empty cell
(§2.5.1); it was already reserved, so it is no name in any version (TX0111).

### 2.4 Grammar

The grammar is line oriented. `ws` is one or more spaces or tabs and may be omitted between two tokens unless both are
words (the lexical rules above decide). Each rule below describes one line; a line may carry a trailing `comment` and
may be blank. The notation is ISO 14977 EBNF with `(* ... *)` comments.

```ebnf
file          = { line } ;
line          = [ ws ] , [ directive ] , [ ws ] , [ comment ] , EOL ;

directive     = header | field | fragment | at-end | state | match
              | example | input | expect ;                    (* fragment: version 3; the last three: versions 2 and 3 *)

header        = "textextract" , ws , ( "1" | "2" | "3" ) ;

field         = "field" , ws , field-name , [ ws ] , pattern , { [ ws ] , option } ;
option        = "carry" | "backfill" | "collect" | "required" | "key"
              | "placeholder" , [ ws ] , string
              | "as" , ws , type-name                        (* versions 2 and 3 *)
              | "default" , [ ws ] , string ;                (* version 3 only *)
type-name     = "int" | "uint" | "bool" | "ipv4" | "ipv6" | "mac" | "duration" | "bytes"
              | "decimal" | "cidr4" | "cidr6" ;              (* the last three: version 3 only *)

fragment      = "fragment" , ws , fragment-name , [ ws ] , pattern ;   (* version 3 only; a fragment name follows the field name rule *)

at-end        = "at-end" , ws , ( "emit" | "discard" ) ;

state         = "state" , ws , state-name ;

match         = "match" , [ ws ] , pattern ,
                [ [ ws ] , "then" , ws , action , { [ ws ] , "," , [ ws ] , action } ] ;
action        = "emit" | "reset" | "reset-all"                  (* record actions *)
              | "fall-through" | "stop" | "finish"              (* flow actions *)
              | "goto" , ws , state-name
              | "abort" , [ [ ws ] , string ] ;

example       = "example" , [ ws ] , string ;                   (* versions 2 and 3 *)
input         = "input" , [ ws ] , pattern ;                    (* versions 2 and 3; the pattern is text, not a regular expression *)
expect        = "expect" , ws , cell , { [ ws ] , "," , [ ws ] , cell } ;   (* versions 2 and 3 *)
cell          = field-name , [ ws ] , value ;                   (* ws is required when the value is a word *)
value         = integer | boolean | string ;                    (* a bare word that is neither is TX0505 *)
integer       = [ "-" ] , digit , { digit } ;                   (* a word *)
boolean       = "true" | "false" ;                              (* a word *)

field-name    = word ;     (* must satisfy §2.3.4, else TX0103 *)
state-name    = word ;     (* must satisfy §2.3.4, else TX0202; a goto target must also be a declared state, TX0220 *)
word          = ( letter | digit | "_" | "-" ) , { letter | digit | "_" | "-" } ;

pattern       = "`" , { pattern-char | "``" } , "`" ;
pattern-char  = ? any character except "`", CR, LF and control characters other than TAB ? ;
string        = '"' , { string-char | '\"' | '\\' } , '"' ;
string-char   = ? any character except '"', "\", CR, LF and control characters other than TAB ? ;

comment       = "#" , { ? any character except CR and LF ? } ;
ws            = ( " " | TAB ) , { " " | TAB } ;
letter        = "A".."Z" | "a".."z" ;
digit         = "0".."9" ;
EOL           = LF | CR , LF | CR | ? end of input ? ;
```

Context constraints that the grammar does not express (each is a diagnostic in §6.2):

1. The first directive is `header`, and it occurs once (TX0002, TX0003, TX0009).
2. Every `field` precedes the first `state` (TX0101); there is at least one field (TX0109) and one state (TX0204).
3. A `match` line follows a `state` line (TX0210).
4. `at-end` occurs at most once (TX0115).
5. A rule has at most one **record action** (`emit`, `reset`, `reset-all`) and at most one **flow action**
   (`fall-through`, `goto`, `stop`, `finish`, `abort`); `abort` stands alone (TX0216, TX0217).
6. A `goto` target is a declared state (TX0220).
7. Field and state names are unique (TX0104, TX0203), valid (TX0103, TX0202) and not reserved (TX0111).
8. Field options obey §2.5.1 (TX0105 to TX0108, TX0401, TX0402).
9. The version in force decides how the words of versions 2 and 3 are read (§2.8). In a file of version 1, `as` after a field
   pattern is an unknown option (TX0105) and `example`, `input` and `expect` at the start of a line are unknown keywords
   (TX0011); in a file of version 1 or 2, `default` is an unknown option and `fragment` an unknown keyword, and `{{@` outside a
   character class is no reference (TX0305, TX0308). Items 10 to 12 apply to files of versions 2 and 3, items 13 and 14 to
   files of version 3. `type` is an unknown option in every version.
10. An `input` or `expect` line belongs to the closest `example` line before it (TX0503 when there is none); a comment, a
    blank line or an `at-end` line between them does not end the example.
11. The examples form a trailing section: after the first `example` line, a `field`, `state` or `match` line is an error
    (TX0510). `at-end` may still appear.
12. An `expect` line is made of cells, a field name and a value, separated by single commas (TX0505, TX0506). A value is an
    integer, `true`, `false` or a string (TX0505). The name is a declared field, spelled as declared (TX0507), given once per
    line unless the field is a `collect` field (TX0508), and the value is valid for the type of the field (TX0509).
13. A `fragment` line precedes the first `state` (TX0702) and stands before every line that references it (TX0708). Fragment
    names are unique ignoring case (TX0704), valid (TX0703) and not reserved (TX0111); they are a namespace of their own, so a
    fragment and a field may share a name.
14. The option `default` obeys §2.5.1 (TX0108, TX0711, TX0712).

### 2.5 Directives

#### 2.5.1 ``field NAME `pattern` [options]``

Declares a field. `pattern` is a regular expression fragment (§4) that recognizes the field's value; it is inserted as a
capture wherever a rule references `{{NAME}}`. The pattern must not reference other fields (TX0308), define named groups
(TX0304) or be empty (TX0113). In version 3 it may reference fragments (§2.6). Fields appear in each record **in declaration
order**.

| Option | Effect (precise rules in §3.7) |
|---|---|
| `carry` | The cell survives `emit` and `reset`, so later records start with it. Cleared only by `reset-all`. |
| `backfill` | Whenever the field receives a non-empty text, rows that were already emitted and have an empty cell for it receive that text. |
| `collect` | The field is a list: every capture appends an item instead of replacing the text. |
| `required` | A record in which the field is empty is not emitted. |
| `key` | The field takes part in the join of a template set (§3.11). No effect in a single template. |
| `placeholder "TEXT"` | Only with `collect`. When a rule matches but the field's group took no part, an item with this text is appended. |
| `as TYPE` | (Versions 2 and 3.) The text that the field captures is also converted to a typed value of type `TYPE` (§5): one of `int`, `uint`, `bool`, `ipv4`, `ipv6`, `mac`, `duration`, `bytes`, and in version 3 also `decimal`, `cidr4`, `cidr6`. |
| `default "TEXT"` | (Version 3.) A cell of the field that is still empty when the result is built receives `TEXT` (§3.7). |

The text of `placeholder` may be empty (`placeholder ""`): the appended item is then the empty text, which is not content
(§3.5). Options are a set: order does not matter, each may appear once (TX0106; a repeated option is ignored, and so is the
string after a repeated `placeholder`, and the word after a repeated `as`). Only an option that was recorded can be
repeated: a `placeholder` that is ignored because no string follows it (TX0107) is not recorded, so a second `placeholder`
after it is the first one (E.TX0107.b); the same holds for an `as` that is ignored because of its operand (TX0401, TX0402).
Combinations: `placeholder` requires `collect` (TX0108); `backfill` cannot be combined with `collect`, `required`, `carry` or
`key` (TX0108); `key` cannot be combined with `collect` (TX0108); `as` cannot be combined with `collect` (TX0108);
`default` cannot be combined with `collect`, `key` or `required` (TX0108, checked after the other pairs, in that order, at
`default`). `default` combines with `carry`, `backfill` and `as`.
Unknown words are TX0105; a `placeholder` without a string is TX0107. A repeated option is reported at each repetition, not
only at the second (TX0106).

**Default (version 3).** `default` is followed by a double-quoted string (§2.3.6). A `default` with no string is TX0711; the
option is then ignored and not recorded, as for `placeholder`. A repeated `default` is TX0106 and its string is ignored with
it. A non-empty text that is not valid for the type of the field, in the spellings of version 3 (§5.1), is TX0712, an error
that rejects the template, at the string. `default ""` is accepted, changes nothing and is reported by no diagnostic;
`FieldDefinition.Default` is then the empty text. A field that no rule references and that has a non-empty default is reported
by TX0112 with a message that says so (§6.2).

**Type (versions 2 and 3).** `as` is followed by the name of a type, in lower case. The word right after `as` is its operand: a
word that is not a type name is TX0401, reported at that word, and it is consumed even when it is an option word (in
``field N `\d+` as carry`` the word `carry` is the rejected operand, not the option `carry`); an `as` with no word after it
is TX0402, reported at `as`, and a pattern, a string or a comma that follows it ends the scan of the options (TX0012), as
after `placeholder`. In both cases the option is ignored and the field is accepted. `as` applies to a scalar field and is
not combined with `collect` (TX0108, the pair `as` and `collect` is checked last, at `as`); a typed list does not exist.
It combines freely with `carry`, `backfill`, `required` and `key`: those decide on the captured text and ignore the type
(§3.5, §3.7, §3.11). A field without `as` is a text field, as in version 1. In a file of version 1 the word `as`, and the
word after it, are unknown options (TX0105), as before; the word `type` is an unknown option in every version, since it has
no meaning; the message of TX0105 in a file of version 2 ends "..., key, placeholder and as.", and in a file of version 3
"..., key, placeholder, as and default." (§6.2).

**Fragments (version 3).** A line ``fragment NAME `pattern` `` declares a named piece of pattern text. It stands anywhere
after the header and before the first `state`, among the fields and `at-end`; a fragment after a `state` line is TX0702, one
after an `example` is TX0510, and a line that is not a name followed by a pattern is TX0701. `NAME` follows the rule of field
names with `MaxNameChars` (TX0703), is not reserved (TX0111) and is unique among fragments ignoring case (TX0704); fragment
names are separate from field names. The pattern is not empty (TX0705), is at most `MaxPatternChars` (TX0302), compiles on its
own and as a group (TX0706), defines no named group (TX0304) and references no field (TX0707). A line with extra tokens is
TX0012 and the fragment is still declared. A fragment that no field, rule or fragment references is reported by TX0710, a
warning. Fragments are not part of the public API: `FieldDefinition.Pattern` is the pattern with the fragments expanded.

#### 2.5.2 `at-end emit` / `at-end discard`

Sets what happens when the input ends (or a rule says `finish`, §3.6): `emit` (default) performs an `emit` action on the
pending record; `discard` leaves it unemitted. Use `discard` when every record is emitted explicitly and a trailing
carried or partial record would be spurious.

#### 2.5.3 `state NAME`

Opens a state. Rules are tried in declaration order. A state may have no rules; lines read in such a state are dropped and
reading continues (§3.9). The first declared state is the initial state.

#### 2.5.4 ``match `pattern` [then action, ...]``

Declares a rule in the current state. Without `then`, the rule only captures: the line is consumed. Actions (§3.5, §3.6):

| Action | Kind | Meaning in one line |
|---|---|---|
| `emit` | record | Close the pending record: add it to the output if it qualifies, then clear non-carried cells. |
| `reset` | record | Clear the non-carried cells without emitting. |
| `reset-all` | record | Clear every cell, carried ones included. |
| `fall-through` | flow | Offer the same line to the next rule of the state instead of consuming it. |
| `goto NAME` | flow | Make `NAME` the current state; the line is consumed. |
| `stop` | flow | Stop reading now. The pending record is discarded; end-of-input handling is skipped. |
| `finish` | flow | Stop reading now and perform the end-of-input handling (`at-end`). |
| `abort` / `abort "text"` | flow | Fail the extraction with a diagnostic (optionally carrying `text`). |

When both kinds are present, the record action happens first (§3.3). Actions are separated by commas; a trailing comma is
an error (TX0215).

#### 2.5.5 ``example "NAME"`` (version 2)

An example pairs an input with the records that a template must produce from it. Examples exist from version 2. It documents the template and can be
checked on request (`TextExtractTemplate.CheckExamples`, §8.5). It has no effect on extraction, and neither `Parse` nor
`Extract` runs it: a template with a failing example is a valid template.

For a template with the fields `IFACE`, `STATUS` and `MTU` (an integer):

```textextract
example "two interfaces"
  input `Interface  Status  MTU`
  input `Gi0/1      up      1500`
  input `Gi0/2      down    9000`
  expect IFACE "Gi0/1", STATUS "up", MTU 1500
  expect IFACE "Gi0/2", STATUS "down", MTU 9000
```

- ``example "NAME"`` opens an example; the `input` and `expect` lines that follow belong to it, and it ends at the next
  `example` line or at the end of the file. A comment, a blank line or an `at-end` line does not end it. `NAME` is any string, used in messages;
  names need not be unique and may be empty. Examples are a trailing section: no `field`, `state` or `match` line may follow
  the first `example` line (TX0510). `at-end` may.
- `input` ``TEXT`` is one line of the input. `TEXT` is a pattern literal taken literally: it is not a regular expression, it is
  not scanned for references (`{{` means nothing in it), it is not compiled, and `MaxPatternChars` does not apply to it (the
  text of the whole template is bounded by `MaxTemplateChars`, which the examples count toward). The input of the example is its
  `input` lines in order, each followed by LF; with no `input` line the input is the empty text, and an empty literal is an
  empty line. A literal cannot hold a control character other than tab (§2.3.5), so an example cannot contain CR or ESC; such
  inputs are tested by calling `Extract`.
- `expect NAME VALUE, NAME VALUE, ...` is one expected record; the cells are separated by single commas, and the line does not
  start or end with a comma (TX0506). `VALUE` is an integer, a Boolean or a string. An integer is written bare: an optional
  `-` and one or more digits (`1500`, `007`, `-5`). A Boolean is written bare as `true` or `false`, in lower case. Every other
  text is written as a string in double quotes (`"up"`, `"10.0.0.1"`, `"+5"`, `"True"`, `"yes"`), and a bare word that is
  neither an integer nor a Boolean is an error (TX0505). A bare integer or Boolean is its own text (the field `N` of a
  template without types is expected to hold the text `007` by `N 007`) and, for a typed field, is converted with the type
  of the field like a string. The empty string `""` is a valid value of every scalar field, typed or not: it expects the empty
  text, as if the field were not named; in a `collect` field it is an item that is the empty text. A scalar field is given at
  most once in a line (TX0508); a `collect` field is given once per item, and the items are in the order written. A field that
  is not named is expected empty (the empty text, or the empty list). The expected records are, in order, the `expect` lines;
  an example with no `expect` line expects no record. A reference to a field in an `expect` line is not a use of it
  (TX0112).

An example **passes** when the extraction of its input succeeds, with the options given to `CheckExamples` (the defaults when
none are given), and the records equal the expected ones: the same number of records, in the same order, and in each record the same value in each field. A field that
has a type is compared by typed value, which is the comparison of canonical texts (§5.1), so `007` and `7` are the same
integer and `AABB.CCDD.EEFF` and `aa:bb:cc:dd:ee:ff` are the same address; the expected string is converted with the type of
its field when the template is read, and a value that is not valid for it is an error (TX0509). A captured text that was not
valid for the type stays a text (§5.2) and is never equal to an expected typed value. Every other field is compared by text,
ordinally, as the rules 3 to 5 of §11.3 compare values. An example **fails** otherwise, and `CheckExamples` reports one
diagnostic for it (§6.3): the number of records (TX1110), the first cell that differs (TX1111), or the failure of the
extraction itself (TX1112). Each is a warning: a template with a failing example is a valid template.

The checks made when the template is read are: a malformed `example` line (TX0501), a clause outside an example (TX0503), a
malformed `input` line (TX0504), a malformed `expect` line or value (TX0505), a comma that is missing, doubled, leading or
trailing in an `expect` line (TX0506), a field that is not declared (TX0507), a scalar field given twice (TX0508), an expected
value that is not valid for its type (TX0509), and a directive that follows an example (TX0510). Like every error, they
reject the template.

### 2.6 Field references and escaping inside patterns

A pattern is a .NET regular expression (§4.1) in which `{{NAME}}` stands for "the capture of field NAME". The reference
syntax is recognized by this scan, left to right, over the literal's text:

1. A backslash and the character after it form an escape pair and are copied unchanged. (A pattern ending in a single
   backslash is passed to the regex parser, which rejects it, TX0301.)
2. Outside a character class, `[` opens a class: an optional `^` and then a `]` that comes first are members; the class
   ends at the next unescaped `]`. Inside a class the scan changes nothing, so `{{` is an ordinary pair of characters
   there (E.SCAN-1, E.SCAN-2).
3. Outside a class, `{{` starts a reference. It must read `{{NAME}}` exactly, with `NAME` a run of letters, digits and
   underscores that does not start with a digit, of any length, and no spaces, or, in version 3, `{{@NAME}}` for a fragment;
   anything else is TX0305. A well-formed field name that is not declared is TX0306 (also one too long for any field). A field
   used twice in one pattern is TX0307. A fragment may be used any number of times: it captures nothing.
4. All other characters are copied.

**Fragment references (version 3).** `{{@NAME}}` may stand in the pattern of a fragment, a field or a rule and becomes the
group `(?:BODY)`, `BODY` being the pattern of the fragment with its own references expanded the same way. A quantifier after
the reference applies to the group, and an alternation or inline option inside a fragment stays inside it. Only a fragment
declared on an **earlier line** can be referenced, spelled as declared (TX0708), so there is no cycle. Fragment references are
not read inside a character class, in the strings of `abort`, `placeholder` and `default`, or in the `input` lines of an
example. A fragment may not reference a field (TX0707), and a field pattern may reference fragments but no field (TX0308). When
a referenced fragment was itself rejected, the pattern that references it is rejected too, without a diagnostic of its own. In a
file of version 3 a malformed `{{` in a field pattern is TX0305; in versions 1 and 2 it stays TX0308, and `{{@` is an error as
before.

**Names are matched exactly.** `NAME` is compared with the declared field names character for character, case included. A
reference to a name that is not declared in exactly that spelling is TX0306, whatever the reason (a typo, a different
case).

**Reference problems.** The scan reports at most one problem per literal: the first malformed `{{` (TX0305), unknown field name
(TX0306), repeated field (TX0307) or undeclared fragment (TX0708), in left to right order. It goes on after a problem, so that every well-formed reference
to a declared field is still found; the references found count as uses of the field (TX0112, §6.1.1).

**Quantifiers.** A reference stands for the group `(?<NAME>BODY)`; a quantifier written after it applies to that group.
`{{NAME}}?` and `{{NAME}}*` may match zero times, in which case the group did not take part and the capture is *absent*
(§3.4); with several iterations the last one counts (as for a reference inside a repeated group).

A literal brace that would otherwise touch a reference or another brace is written `\{` (a regex escape, with the same
meaning). Examples: ``flags=\{{{FLAGS}}}`` means the text `flags={`, then the capture of `FLAGS`, then `}` (the first brace is escaped because it touches the reference; the last one is an ordinary character); `a{2}` is a regex quantifier.

A pattern also must not contain control characters other than tab (TX0005). It should not begin with `^`: patterns are anchored at the
line start implicitly (§4.2); a leading `^` is harmless and means the same.

### 2.7 What is checked when a template is read

| Check | Diagnostic |
|---|---|
| Lexical errors, malformed directives, unknown keywords | TX0004 to TX0012, TX0102, TX0114, TX0201, TX0211 to TX0215, TX0701 |
| Names, uniqueness, reserved words, option combinations and values | TX0103 to TX0108, TX0111, TX0202, TX0203, TX0401, TX0402, TX0703, TX0704, TX0711, TX0712 |
| Structure (header, fields and fragments before states, rules inside states, examples last) | TX0002, TX0003, TX0009, TX0101, TX0109, TX0204, TX0210, TX0503, TX0510, TX0702 |
| Examples (versions 2 and 3): shape, field names, expected values | TX0501, TX0504 to TX0509 |
| Action conflicts and unknown targets | TX0216, TX0217, TX0220 |
| Every fragment and field pattern compiles on its own, every rule literal compiles on its own and expands to a valid regex; no author-written captures; references resolve | TX0301 to TX0309, TX0705 to TX0708 |
| Resource limits | TX0001, TX0110, TX0205, TX0218, TX0219, TX0302, TX0303 |
| Quality warnings | TX0112 (unused field), TX0206 (unreachable state), TX0710 (unused fragment) |
| Engine report | TX0310 (rule uses the backtracking engine) |
| Strict admission, only when asked for (§8.4) | TX0311, TX0312 |

A template with any **error** diagnostic is rejected as a whole; warnings and infos accompany a valid template. What the
reader still examines after an error is defined in §6.1.1.

The expanded length of a fragment, of a field pattern that references a fragment and of a rule is computed as a number
**before** any string is built, so a chain of fragments that would expand without bound is refused (TX0303) without
allocating it. The lengths are checked against the same limit, `MaxExpandedPatternChars` (§7.1).

### 2.8 Format versioning

A template says which version of the language it is written in by its header, `textextract 1`, `textextract 2` or
`textextract 3`; a catalog does the same with `catalog 1` (§8.7). The two numbers are counted apart: a change of the catalog
language moves the number of catalogs and not that of templates, and the other way round. This document specifies **versions 1,
2 and 3 of templates and version 1 of catalogs**. The bundle (§12.6) is written in version 1 of both: every template of the
bundle carries the header `textextract 1` and every catalog `catalog 1`. Versions 2 and 3 are opt-in, and nothing in the bundle
uses them. Version 2 adds typed values (§5) and embedded examples (§2.5.5). Version 3 contains version 2 and adds the types
`decimal`, `cidr4` and `cidr6`, wider spellings of `mac`, `duration` and `bytes`, the `fragment` directive with `{{@NAME}}`
references, and the field option `default`. A file of an earlier version means in a later reader exactly what it means in its
own, apart from the header messages and the optional suggestion sentence of some messages (§6.1).

The name of the format and the extensions of its files do not change from one version to the next. A template is
`NAME.textextract` and the catalog of a bundle folder is `index.textextract-catalog` (§12.5), whichever version they are
written in; the version is read from the header and from nowhere else.

Two kinds of statement follow. What is **specified** holds for the versions named above and is checked by tests of the engine:
a reader that does otherwise is wrong. What is **policy** is the rule by which later versions are to be made. It binds whoever
changes the language, and a reader cannot test it, because there is no later version to compare with.

**What a reader does (specified).**

- A template reader accepts the words `1`, `2` and `3`, and nothing else, as the version of a header; a catalog reader accepts
  the word `1` and nothing else. `0`, `4`, `01`, `03`, `10`, `1a`, `one`, `-1`, a pattern literal (`` `1` ``, `` `3` ``) and a
  string literal (`"1"`, `"3"`) are not versions, and neither is `1.0` in a catalog, where `.` is a word character (in a
  template, `3.0` is a lexical error at the dot, TX0004). A header without a version is refused too.
- A refused version is TX0003 in a template and TX2011 in a catalog. It is reported at the version token, or at the first
  column after the keyword when there is none, and its message names the versions that the reader reads. The line still counts
  as the header: TX0002 does not accompany it, and a second header line is a duplicate (TX0009).
- A text whose first directive is not the header is TX0002 in a template and TX2010 in a catalog, at the first token of that
  directive, or at 1:1 when the text holds no directive. A header written in another case (`Textextract 1`) or glued to its
  number (`textextract1`) is not a header, and its line is also reported for what it is (TX0011, an unknown keyword). A line
  dropped for a lexical error is not a directive: `textextract = 1` is TX0004, and TX0002 then points at the next directive.
- **The version in force.** A template is read by the rules of the version that its header names. That version is in force
  from the line after the first header line that is accepted; the lines before it, and every line after a refused header, are
  read by the rules of version 1. A second header line is a duplicate (TX0009), whatever its version, and changes nothing.
- **A file of version 1 means the same in every reader.** A template written in version 1 gives, in a later reader, the same
  records and the same diagnostics (code, severity and position) as in a reader of version 1; the only messages that differ are
  those of the header, which name the versions of the reader (below), and the suggestion sentence that some messages about an
  unknown name or word may end with (§6.1). What only version 2 reads (`as`, `example`, `input`, `expect`) is, in version 1, an
  unknown option or an unknown keyword (TX0105, TX0011), so no valid text of version 1 uses these words as an option or as a
  keyword at the start of a line. Consequently every valid template of version 1 is also valid when its header is changed to
  `textextract 2`, and compiles to the same fields, states and rules and gives the same records.
- **A file of version 2 under the header of version 3.** A template that reads without error under `textextract 1` or
  `textextract 2` also reads under `textextract 3` with the same fields, states, rules, examples, counts, reading diagnostics
  and records, with these exceptions. `FormatVersion` is 3. A cell of a `mac`, `duration` or `bytes` field whose text only
  version 3 accepts gains a typed value, with the effects on TX1101, TX1102 and examples that follow from it. The linter no
  longer reports TX0606, and it may report TX0609 differently: a pattern that cannot match a value in version 2 can in
  version 3, for example `\d+ weeks` as `duration` and `\d+\.\d+K` as `bytes`. No claim is made for texts with errors: for
  example `{{@` and a `fragment` line become valid.
- The reader does not stop at a refused header. It reads the rest of the text by the rules of version 1, so a text written for
  another version may have further diagnostics after the version one (a line `include common` of a later version is an
  unknown keyword, TX0011, and an `as` option is an unknown option, TX0105). With the header on the first line, its
  diagnostic is the first of the list; no template or catalog is returned.

The four messages, as §6 gives them. Each pair names the versions that its reader reads: the two messages of a template name the
range `1 to 3`, and the two messages of a catalog name the version `1` (`<version>` is the token as written, cut to 64
characters). The tests keep every version named in a message equal to the versions that its reader accepts, so a message and
its reader cannot drift apart.

| Code | Name | Message | Position |
|---|---|---|---|
| TX0002 | MissingHeader | The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'. | The first token of the first directive; 1:1 when there is none. |
| TX0003 | UnsupportedVersion | Format version '<version>' is not supported; this engine reads versions 1 to 3. | The version token; the first column after the keyword, with an empty `<version>`, when there is none. |
| TX2010 | CatalogMissingHeader | The first directive must be 'catalog 1'. | As TX0002. |
| TX2011 | CatalogUnsupportedVersion | Catalog format version '<version>' is not supported; this engine reads version 1. | As TX0003. |

Examples, *verified* (the first line, or lines, replace the header of the base template of §6.2, and the diagnostics
are all that the text reports, in the order returned):

| First line or lines of a template | Diagnostics |
|---|---|
| `textextract 1` | none |
| `textextract 2`, `textextract 3` | none |
| `textextract 4`, `textextract 0`, `textextract 01`, `textextract 03`, `textextract one`, `textextract -1` | `TX0003 1:13` |
| `` textextract `1` ``, `` textextract `3` `` | `TX0003 1:13`, and the message shows the token with its backticks |
| `textextract 3.0` | `TX0004 1:14`, `TX0002 2:1` |
| `textextract` | `TX0003 1:12`, with an empty version in the message |
| `textextract 3`, then `include common` | `TX0011 2:1` |
| `textextract 4`, then `include common` | `TX0003 1:13`, `TX0011 2:1` |
| `textextract 2`, then `textextract 1` | `TX0009 2:1` |
| No header: the first directive is `field` | `TX0002 1:1` |
| `Textextract 1` or `textextract1` | `TX0002 1:1`, `TX0011 1:1` |
| `textextract = 1` | `TX0004 1:13`, `TX0002 2:1` |

| First line of a catalog | Diagnostics |
|---|---|
| `catalog 1` | none |
| `catalog 2`, `catalog 0`, ``catalog `1` `` | `TX2011 1:9` |
| `catalog 1.0` | `TX2011 1:9`, and the message shows `'1.0'` |
| `catalog` | `TX2011 1:8`, with an empty version in the message |
| No header: the first directive is an `entry` | `TX2010 1:1` |

Through the NetTiller adapter a refused version makes the parse `Failed`. The failure text holds the code, the name and
the position (for example `TX0003 UnsupportedVersion at 1:13`) and not the message (§12.3).

**Which versions a reader accepts (specified for versions 1 to 3, policy beyond them).** A reader accepts every version
from 1 up to its own, reads a file by the rules of the version that its header names, and refuses a higher version with TX0003
or TX2011. The reader of templates in this document is version 3, and the reader of catalogs is version 1. Versions are counted
from 1 and written as a plain decimal word, so `0`, `01` and `02` are not versions. A reader that supports more than one
version words its header messages for the range it reads (`versions 1 to 3`), and a reader of one version for that version
(`version 1`); the tests keep the versions named in the messages of each kind equal to the versions that its reader accepts.
A file of an earlier version keeps its meaning in every later reader; that is the purpose of this rule and of the reserved
words below.

**What moves the number (policy).** `textextract N` or `catalog N` moves when a file written for the new version would be read
wrongly, or not at all, by a reader of the previous version:

- the meaning of existing text changes: how a pattern is anchored, what an action does, a default such as that of `at-end`;
- new syntax that the previous reader reads as something else, or rejects: a new directive, clause, option or action, or a
  reserved word that gets a meaning (below);
- the set of texts that a construct accepts, or the value that it gives them: a new type name, or a spelling that a type did
  not accept before (§5.1), changes what a file of version 2 means or rejects.

Versions 1, 2 and 3 as specified here do not grow: a construct that this document does not specify is not part of any of them.
Version 2 is an instance. It added the `as` option, the `example` directive with its `input` and `expect` lines, and the
conversion of captured text into typed values; a reader of version 1 rejects the first two (TX0105, TX0011) and would ignore
the meaning of the third.

What does not move the number: a new diagnostic of severity warning or info, a new code that only names more exactly a
problem that the reader already rejected, and the wording of a message (a code never changes meaning, §6.1); documentation, examples and test
vectors; the content of the bundle (a refresh of the collection, a platform added or removed, §12.6 and §12.7), which is
a set of files in version 1 and not part of the format; the limits and their defaults (§7), which are options of the
reader; speed, memory and the public API. A new error for text that the reader accepted before is a change of the
meaning of that text, and moves the number like any other. The errors of version 2 (TX0401, TX0402, TX0501, TX0503 to TX0510) are not
such a change: they are produced only for the words `as`, `example`, `input` and `expect` in a file whose header is
`textextract 2` or `textextract 3`, and every earlier reader rejects that text as well. Version 3 is the same kind of change:
what it adds is an error or an unknown word under an earlier header, and an earlier reader refuses the new header (TX0003).

**Reserved words and how a later version activates them.** The last row of §2.3.8 lists the words that the language reserves.
Specified for version 1: such a word is not a field name or a state name (TX0111, compared case-sensitively), and it is not a
keyword of a template either: at the start of a line it is an unknown keyword (TX0011), and after a field pattern an unknown
option (TX0105).

Policy: a word is reserved so that a later version can give it a meaning without changing what any existing file means.
A file of version 1 cannot use the word as a name, so there is no such file that the new meaning could break. A later
version activates the word through the header. Only a file whose header names that version, or a later one, can use the
word in its new sense. The reader of that version reads a file of version 1 by the rules of version 1, where the word
stays reserved and is rejected as before (TX0111, TX0011, TX0105), and reads a file of the new version by the new rules; a
reader of an older version refuses the new file at its header (TX0003) before the word matters. Activating a word does not
release it: it stays reserved as a name in every version. A word that is not reserved is a valid name in every file of
version 1 and keeps that meaning there in every later reader; a version that needs a new keyword takes it from the reserved
words, or makes it a keyword for the files of its own version only.

Version 2 uses both ways. It activates `as`, which was reserved, as the word of the type annotation (§2.5.1); `type` stays
reserved and unused. It makes `example`, `input` and `expect` keywords of the files of version 2 only (§2.3.8): no word is added
to the reserved list, so a file of version 1 that names a field or a state `example`, `input` or `expect` keeps its meaning,
and so does every tool that shares the list. Version 3 does the same: it activates the reserved `default` as a field option and
makes `fragment` a keyword of the files of version 3 only.

### 2.9 Editor support

The repository ships a TextMate grammar for template and catalog files,
[`misc/editors/textextract/textextract.tmLanguage.json`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/misc/editors/textextract/textextract.tmLanguage.json) (scope
`source.textextract`, file types `textextract` and `textextract-catalog`). A test of the engine requires every keyword and
type word of the reader to appear in it, and a header expression for every supported format version of templates and of
catalogs, so the grammar cannot fall behind the language silently. The test project of the engine records the path of the
grammar as assembly metadata.

The converter application also has a language server, `textextract lsp`
([converter §11](cli.md#11-the-lsp-command)), that reports the diagnostics of a template or a catalog to an
editor. It offers diagnostics only. The repository ships no editor extension that starts it.
