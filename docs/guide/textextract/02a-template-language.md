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
record. The first rule matches the header line and does nothing else, which just consumes it.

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
Comments are ignored by the engine; the importer copies the comments of the source file (converter §3.3, `docs/dev/textextract/converter-spec.md`).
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

Moved to [Template language: directives, escaping, checks, versioning and editor support](02b-directives-versioning-and-editor-support.md#25-directives).

### 2.6 Field references and escaping inside patterns

Moved to [Template language: directives, escaping, checks, versioning and editor support](02b-directives-versioning-and-editor-support.md#26-field-references-and-escaping-inside-patterns).

### 2.7 What is checked when a template is read

Moved to [Template language: directives, escaping, checks, versioning and editor support](02b-directives-versioning-and-editor-support.md#27-what-is-checked-when-a-template-is-read).

### 2.8 Format versioning

Moved to [Template language: directives, escaping, checks, versioning and editor support](02b-directives-versioning-and-editor-support.md#28-format-versioning).

### 2.9 Editor support

Moved to [Template language: directives, escaping, checks, versioning and editor support](02b-directives-versioning-and-editor-support.md#29-editor-support).
