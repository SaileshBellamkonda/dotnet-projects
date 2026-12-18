# TextExtract — converter specification

## 2. The importer's entry points

The importer has no public API: its types are internal to the converter application. This section describes the two entry
points and the options that the application and its tests use; it is not a contract for any other code, and it is the only
place where the importer's signatures are stated.

```csharp
namespace GoldBull.Apps.Cli.TextExtract.Import;

internal sealed record ImportOptions
{
    internal required string SourcePath { get; init; }     // for the change notice, e.g. "ntc_templates/templates/cisco_ios_show_version.textfsm"
    internal required string UpstreamTag { get; init; }    // e.g. "v9.3.0"
    internal bool IncludeNotice { get; init; }             // default true
    internal TemplateLimits Limits { get; init; }          // used by the verification parse of a template; default TemplateLimits.Default
    internal CatalogOptions CatalogLimits { get; init; }   // used by the verification parse of an index; default CatalogOptions.Default
}

internal sealed class ImportResult
{
    internal bool Succeeded { get; }                  // no Error diagnostic
    internal string? Text { get; }                    // converted text; null unless Succeeded
    internal IReadOnlyList<Diagnostic> Diagnostics { get; }
}

internal static class LegacyTemplateImporter
{
    internal static ImportResult Convert(string legacyTemplate, ImportOptions options);
}

internal static class LegacyIndexImporter
{
    internal static ImportResult Convert(string legacyIndex, ImportOptions options);
}
```

The options are required (there is no defaulted parameter), and so are `SourcePath` and `UpstreamTag` (the `required`
modifier): the notice is a licence obligation, so the caller must say where the text comes from. `IncludeNotice` is true by
default. With `IncludeNotice` false the two strings are not examined; the caller still assigns them (empty strings do).
`CatalogLimits` has the type `CatalogOptions`, which holds the catalog limits together with the timeout and the pattern
length that the verification parse of an index needs; the name says what the property is used for, the type is the one that
`TemplateCatalog.Parse` takes. `Limits` serves the size check of a legacy template and the verification parse of its output,
`CatalogLimits` the same for an index, but the options are one object and **both importers validate both properties**,
whichever kind of text they convert. The arguments are checked before any work, before the legacy text is examined, and
`Convert` throws for the first failure of this list: `ArgumentNullException` for a null text, null options, or a null
`Limits` or `CatalogLimits`; `ArgumentOutOfRangeException` for an invalid limit or timeout (`Limits` is checked before
`CatalogLimits`); then, only when `IncludeNotice` is true, for `SourcePath` and then for `UpstreamTag`:
`ArgumentNullException` when it is null, and `ArgumentException` (exactly that type) when it is empty, has leading or
trailing blanks or contains a control character, a tab included (the values are written into comment lines). Every one of
these exceptions carries the name in its `ParamName`: the parameter, the property, or for a limit the name of the limit
itself (`MaxFields`, `MatchTimeout`). The legacy text itself may be empty or blank (an empty template is TX3016 and TX3014,
an empty index TX3101); only `SourcePath` and `UpstreamTag` are checked for blank text. Problems of the legacy text are
diagnostics, never exceptions, and a legacy text longer than `Limits.MaxTemplateChars` (an index:
`CatalogLimits.MaxCatalogChars`) is the diagnostic TX0001. Contracts are in §3.

---

## 3. The importer

The importer (namespace `GoldBull.Apps.Cli.TextExtract.Import`, internal to the converter application) reads the **legacy
template file format** used by the `ntc-templates` collection (a line-oriented format of `Value` lines, state headers and
`^`-anchored rules with `->` actions, popularized by the TextFSM tool) and the collection's **index file**, and writes
TextExtract text. The engine never reads the legacy format. The importer is deterministic, rejects what it cannot translate
faithfully instead of guessing, and checks its own output by reading it with the engine's reader.

This section is self-contained: it defines the legacy format as the importer must read it, from the bundled collection (979
templates, release v9.3.0) and observation of how that collection behaves. In this section "the bundled collection" is the whole
collection that the converter reads, before the committed bundle is trimmed to the platforms of its platform files (§4): the
importer must handle all 979 templates, whether or not the bundle keeps them. A *word* in this section is a non-empty run of
ASCII letters, digits and `_` (unlike the word of the template language, [spec §2.3.4](../../guide/textextract/02a-template-language.md#234-words-and-names), it does not include `-`); *blanks* are spaces and
tabs.

### 3.1 The legacy template format, as read by the importer

**Lines.** The file is UTF-8 text; lines end with LF, CR LF or a lone CR (36 bundled templates use CR LF; 196 lack a final
newline). A leading byte-order mark, if any, is dropped. As everywhere ([spec §3.2](../../guide/textextract/03-semantics.md#32-lines)), a final terminator does not start another line.

**Line kinds**, decided in this order:

1. **Blank**: empty or only blanks.
2. **Comment**: the first non-blank character is `#`, at any indentation. A comment never ends a block.
3. **Value line**: starts in column 1 with `Value` followed by a blank or the end of the line.
4. **State header**: any other line that starts in column 1.
5. **Rule line**: any other line (it starts with a blank).

**Blocks.** Value lines make up the leading region of the file. The first state header ends it; a Value line after a state
header is TX3002. A state is its header line and the rule lines that follow **without a blank line in between**: a blank
line ends the state's block (comment lines do not). A rule line after a blank line or before any header is TX3020. A state
header that follows another header or a rule line with no blank line in between (comment lines in between do not count) is
TX3010; the header is nevertheless read as a header. A header that directly follows the last Value line is not TX3010: the
separation is required between states, and the Value lines are not a state (E.TX3010.e). A blank line ends the block of an
invalid state (§3.6) as it ends any other. A Value line, rejected for TX3002 or not, is like a comment in this respect: it
opens and ends no block and is neither a header nor a rule line for the separation rule, so the rule lines after a misplaced
Value line still belong to the state above it, and a header right after it still follows the last line of that state
(TX3010). A rule line that is TX3020 belongs to no state: a header that directly follows it is not TX3010.

**Case.** The words of the format are matched exactly as this section writes them, case included: `Value`, the option
words, the action words (`Next`, `Continue`, `Record`, `NoRecord`, `Clear`, `Clearall`, `Error`) and the state names
`Start`, `EOF` and `End`. A lowercase `required` is an unknown option (TX3004), a line that starts with `value` is a state
header, and `record` after an arrow is the name of a state.

**Value line.**

```
value-line = "Value" , ws , [ options , ws ] , name , ws , regex ;
options    = option , { "," , option } ;      (* no blanks around commas *)
option     = "Filldown" | "Fillup" | "Key" | "List" | "Required" ;
regex      = "(" , ... , ")" ;                (* the rest of the line, trailing blanks removed *)
```

The text after `Value` is cut into blank-separated words from the left. The first word that **starts with `(`** begins the
regex, which extends to the end of the line (trailing blanks removed; it may contain blanks). Before it there must be one
word (the name) or two words (the options, then the name); anything else, including a name written directly against the `(`,
or `Value` alone, is TX3003. An option list with an unknown or empty option (`Required,,Key`, a trailing comma) is TX3004,
a repeated option TX3005. The regex must end with `)`, its **first group** must be balanced, and the first group must be a
plain capturing group (the character after its `(` is not `?`), otherwise TX3006. The first group runs from its opening `(`
to the matching `)` (backslash pairs are skipped; inside a character class parentheses are ordinary characters; a class
starts at `[`, an optional `^` and a `]` that comes first are members, and it ends at the next unescaped `]`, as in [spec §2.6](../../guide/textextract/02b-directives-versioning-and-editor-support.md#26-field-references-and-escaping-inside-patterns)). Its content
is the value's **body**; any text after it is the value's **suffix** (empty for 10,997 of the 10,998 bundled values; the
other one is a look-ahead). The name must be a valid field name of the engine ([spec §2.3.4](../../guide/textextract/02a-template-language.md#234-words-and-names), at most 64 characters, not
reserved), otherwise TX3008 (the importer applies the limit of 64 itself, whatever `Limits.MaxNameChars` says; a lower limit is
applied by the verification parse to the produced text, as TX0103 or TX0202, E.IMPORT-6); two names equal ignoring case are TX3007 (the engine's field names are unique ignoring case).
A body or suffix with an untranslatable construct (§3.4) is TX3029. The checks of a Value line are made in this order and
only the first failure is reported: place (TX3002: a Value line after a state header, whatever else is wrong with it),
shape (TX3003), options (TX3004 for an unknown or empty option, wherever it stands, then TX3005 for a repeated one), regex
(TX3006), name (TX3008, then TX3007), translatability (TX3029).

**Rule line.**

```
rule-line = ws , "^" , pattern-text , [ arrow ] ;
arrow     = ( " " | TAB ) , "->" , [ ws , action ] ;
```

- A rule line that does not start with `^` after its indentation is TX3021.
- The **arrow** is one space or tab immediately followed by `->`. A `->` that is not preceded by a space or tab (for example
  `\s+->\s+`, `up->mcast`, `Any-->x`, `}-> Record`) is ordinary pattern text. At most one arrow per rule (TX3023). After `->` there must
  be whitespace or the end of the line (TX3022).
- The **pattern** is the rule text from the `^` up to (not including) the whitespace character of the arrow. Further
  whitespace before that character belongs to the pattern. Without an arrow the pattern is the rule text with trailing blanks
  removed. The **action** is the text after `->`, trimmed; an arrow with nothing after it (the end of the line, or blanks
  only) is a rule without action.

The checks of a rule line are made in this order, and only the first failure is reported (one error per line, §3.6):

1. its **place**: a rule line before any state header, or after a blank line, is TX3020 (the rule lines of an invalid state
   are in place until a blank line, §3.6);
2. its **state**: a rule under `EOF` or `End` is TX3013;
3. its **shape**: it must start with `^` after the indentation, TX3021;
4. its **arrow**: several whitespace-preceded arrows are TX3023, an arrow not followed by whitespace or the end of the line
   TX3022. A `->` that is not preceded by whitespace is pattern text. A rule that has no whitespace-preceded arrow and holds
   such a `->` followed by one or more blanks and then a word (a letter, digit or `_`) gives the warning TX3050, once for the
   rule line however many such `->` it holds (E.TX3050.b); the warning is kept whatever the rest of the line reports;
5. its **action**: a text that is not an action is TX3024, `Continue` with a state TX3028;
6. its **pattern**, read from left to right: the first `$` that is misused or `${NAME}` that is not declared, TX3025 or
   TX3026; then, over the whole pattern, an untranslatable construct, TX3029 (a reference inside a character class is one,
   §3.4). A reference problem therefore wins over a construct that stands earlier in the text. The information about the
   rewrite of `{,m}` (TX3051) and, on a Value line, the
   information TX3052 come after every check: they are produced only for a line that passes all of them (E.TX3051.d); TX3050
   is the only diagnostic besides the error that a failing line yields: it is found at step 4, before the failure, and is kept;
   the result is sorted (§3.6), so it follows the error of its line (E.TX3050.e).

**Action.**

```
action     = line-op [ "." record-op ] [ ws state ]    (* line-op: Next | Continue *)
           | record-op [ ws state ]                    (* record-op: Record | NoRecord | Clear | Clearall *)
           | state
           | "Error" [ ws message ] ;                  (* Error takes no record op and no state *)
message    = '"' , { any character except '"' } , '"'  |  word ;
state      = word ;                                    (* End and EOF have special meaning *)
```

`Continue` cannot be combined with a state (TX3028). The text after `Error` is only a **message**: even if it is the name of
a declared state it is not a state; a quoted message may hold blanks and any character but the double quote, and its
backslashes have no special meaning in the legacy format; an empty quoted message is the same as no message. `Next End` is the
state `End`. Anything else is TX3024. That includes the word `Error` anywhere but first (`Record Error`, `Next Error`: after
an operation it is not a state name), and `Error.Record` and `Record.Error`, which are not operations; an action that
combines `Error` with a record operation is therefore rejected (A.4). `Error Record`, on the other hand, is an `abort`
with the message `Record`.

**Pattern text.** `$$` stands for a literal `$` (so `$$` at the end of a pattern is the end-of-line anchor); `${NAME}` is a
reference to Value `NAME`: `NAME` is whatever stands between `${` and the next `}` (it may be empty or hold blanks: `${}`,
`${ A }` and `${A B}` name no Value), and it must be the name of a Value declared earlier **exactly** (case included),
otherwise TX3026; any other `$`, an unclosed `${`, and a `${NAME}` directly after a backslash are TX3025. A backslash
directly before `$$` is copied and the `$$` is processed as above (`\$$` is a literal dollar). Every other character is
regular expression text in the dialect of Python's `re` module (§3.4).

**States.** The header line (trailing blanks removed) is the state name: a word of at most 64 characters (the same fixed limit)
that is not a reserved word of the engine ([spec §2.3.8](../../guide/textextract/02a-template-language.md#238-reserved-words)), otherwise TX3011; two headers with one name are TX3012. A header is checked for its
separation from the previous block (TX3010) and then for its name (TX3011, TX3012), but it yields **one error**: when it
breaks the separation rule only TX3010 is reported, the name problems appear once the blank line is added; the name still
decides what the header opens (an ordinary state, an invalid one, or the reserved `EOF` or `End`). A template needs a state named
`Start`, which must be the first header of the file (TX3014, TX3015), and at least one line of the Value kind (TX3016; a
Value line counts whether it was accepted or rejected, a misplaced one, TX3002, included). Every header line counts as a
header for these checks, whatever its name and whatever it was reported for: `EOF`, `End` and a header rejected for TX3010,
TX3011 or TX3012 are headers, and TX3015 is reported at the first header named `Start`. `EOF` and `End` are names like the
others for TX3012: a repeated one is TX3012, and the rules under it are checked like those of any invalid state. A state named
`EOF` must have no rules (TX3013) and has a special meaning; the name `End` is reserved (no rules, TX3013). A transition
whose target is neither a declared state nor `End`/`EOF` is an error found by the verification parse (TX0220). There is no
other reserved word.

### 3.2 What the bundled collection contains (the importer must handle all of it)

Value options (`Filldown` 544 values in 173 templates, `Required` 556/324, `List` 484/160, `Fillup` 52/15, `Key` 38/33; written in
both orders for `Filldown`+`List`, `Filldown`+`Required`, `Key`+`Required`); 10,998 values, 300 with groups nested in the body
(only the outer group is the value), 37 with a look-around, 1 with a suffix, 1 never referenced; 1,787 states and 15,088
rules, 5,170 with an action; transitions to `End` (39 rules) and `EOF` (22 rules); empty `EOF` states in 88 templates and
empty `End` states in 7; 12 other states without rules; rules indented with two spaces, one space or a tab; comments in
column 1 and indented; `Error` with no text (1,155), a quoted text (82) or one bare word (28, of which 13 are not state names);
`->` text inside patterns (10 rules) and an arrow without leading whitespace (3 rules). Appendix A lists every construct.

### 3.3 Converting a template

The importer writes the output line by line, in source order (the exact layout is in §3.7):

1. **Notice** ([spec §10](spec-internals.md#10-conversion-change-notice)), a blank line, `textextract 1`, a blank line (when `IncludeNotice`; otherwise just the header and the blank line).
2. **Blank line** → an empty line (a run of blanks stays a run; whitespace is dropped).
3. **Comment line** → a comment: `#` and the rest of the text, trailing whitespace removed, in column 1 if the source line started
   in column 1 and indented by two spaces otherwise.
4. **Value line** → ``field NAME `body` [options]`` (below).
5. **State header** → `state NAME`, except `EOF` → `at-end discard` and `End` → no line.
6. **Rule line** → two spaces, ``match `pattern` ``, and, if there are actions, ` then ` and the comma-separated actions (below).

Output lines end with LF, the file ends with a final newline, the text is UTF-8 without byte-order mark.

#### Values

| Legacy | TextExtract |
|---|---|
| `Value NAME (body)suffix` | ``field NAME `body` `` and the suffix is appended after every `{{NAME}}` in rules (TX3052). |
| `Filldown` | `carry` |
| `Fillup` | `backfill` |
| `List` | `collect` **and** `placeholder "None"` (see below) |
| `Required` | `required` |
| `Key` | `key` |
| options in any order | the same options in source order, `placeholder` last |
| value never referenced | converted as is (the engine warns, TX0112) |

A value body and its suffix have no reference syntax: the pattern-text rules of §3.1 (`$$`, `${NAME}`) apply to rule lines only,
so a `$` in a body or suffix is ordinary regular expression text, a body or suffix cannot hold a reference, and there is no
reference inside a class of a body to refuse (E.TX3029.c).

Why `placeholder "None"`: when a rule references a list value inside an optional part of its pattern and that part is absent,
the recorded outputs of the collection contain the text `None` in the list (23 recorded outputs depend on it). The engine's default
is to append nothing ([spec §3.4](../../guide/textextract/03-semantics.md#34-captures-and-assignment)); the converted templates ask for the recorded behaviour explicitly, on every list value, so that the
quirk lives in data rather than in the engine. Combinations the engine rejects (`Fillup` together with `Required`, `List`,
`Filldown` or `Key`; `Key` with `List`) surface from the verification parse as TX0108; none occurs in the bundled collection.

#### Rules: actions

| Legacy action | TextExtract actions |
|---|---|
| (none) | no `then` clause |
| `Next` (explicit) | none (it is the default) |
| `Continue` | `fall-through` |
| `Record` / `Next.Record` | `emit` |
| `NoRecord` / `Next.NoRecord` | none |
| `Clear` / `Next.Clear` | `reset` |
| `Clearall` / `Next.Clearall` | `reset-all` |
| `Continue.Record` | `emit, fall-through` |
| `Continue.NoRecord` | `fall-through` |
| `Continue.Clear` | `reset, fall-through` |
| `Continue.Clearall` | `reset-all, fall-through` |
| `STATE`, `Next STATE`, `NoRecord STATE` | `goto STATE` |
| `Record STATE`, `Clear STATE`, `Clearall STATE` (also with `Next.` in front) | `emit, goto STATE`; `reset, goto STATE`; `reset-all, goto STATE` |
| `End` as the state | `stop` (also with a record op: `emit, stop`) |
| `EOF` as the state | `finish` (also with a record op: `emit, finish`) |
| `Error` | `abort` |
| `Error "text"` | `abort "text"` (`\` written `\\`) |
| `Error word` | `abort "word"` |
| `Error ""` | `abort` |

(The record action is listed before the flow action, as the grammar allows either order.) A declared empty `End` state
disappears: `End` is `stop` whether or not it was declared. A declared empty `EOF` state becomes `at-end discard`; an
undeclared one leaves the default `at-end emit`. A transition to a *declared* `EOF` is `finish`, which then ends in the
discard policy, matching the recorded behaviour.

#### Rules: pattern

Scan the pattern text left to right and produce the pattern literal:

1. Drop the leading `^` (patterns are anchored implicitly).
2. A backslash and the character after it are copied as a pair, **unless** the next character is `$`: a `${` there is TX3025,
   otherwise only the backslash is copied and the `$` is processed by step 3 (the legacy substitution ignores backslashes).
3. `$$` → `$`. `${NAME}` outside a character class → `{{NAME}}` followed by the value's suffix, if any; inside a class it is
   refused (step 7). Another `$` → TX3025.
4. A `{` that is directly followed by `{` or, in a rule pattern, by `${` is written `\{` (otherwise it would read as the
   start of a reference). Each `{` is judged on its own, wherever it stands: in a rule pattern and in a value body or
   suffix alike, and inside a character class too, where the escape means the same (for a `{` before a `${` inside a class
   there is nothing to escape: the pattern is refused, step 7). So `{{` is written `\{{`, `{{{` is written `\{\{{`, and
   `{${A}` in a rule is written `\{{{A}}`; a brace that is already the second character of a backslash pair is not touched.
   The platform and command patterns of the index have no reference syntax and get no such escape.
5. `{,m}` (`m` a run of digits) outside a character class → `{0,m}` (§3.4; TX3051). A character class starts at `[`; an
   optional `^` and a `]` that comes first are members; it ends at the next unescaped `]`; a backslash and the character after
   it are skipped everywhere, so an escaped `[` opens no class (the class rule of [spec §2.6](../../guide/textextract/02b-directives-versioning-and-editor-support.md#26-field-references-and-escaping-inside-patterns); E.TX3051.e to E.TX3051.g). The same rewrite is
   applied to every regular expression text the importer writes: a value body and its suffix, a rule pattern, and the
   platform and command patterns of the index.
6. Every other character is copied unchanged.
7. Reject (TX3029) patterns that use a construct on the untranslatable list of §3.4, a reference `${NAME}` inside a character
   class among them (the class is found as in step 5).

The pattern literal is written with backticks doubled (a backtick in a pattern is rare: one bundled rule ends with one).

#### Comments and the notice

Comments are copied so that notes in the source (disabled rules written as comments, references to issues) survive; the
change notice of [spec §10](spec-internals.md#10-conversion-change-notice) precedes everything.

### 3.4 Regular expression translation

The legacy patterns are written for Python's `re`; TextExtract patterns are .NET regular expressions. For every construct the
bundled collection uses the two dialects mean the same thing, with one exception; they are not the same language in general
(for example Python's `\s` also matches U+001C to U+001F, which .NET's does not, and no bundled input contains those
characters). All 26,086 regexes of the collection (10,998 value bodies and 15,088 rule patterns) compile in .NET. On the
(rule, line) pairs of [spec §4.3](../../guide/textextract/04-regular-expressions.md#43-matching-a-line-screening-then-extraction), for 976 of the 979 templates, the .NET backtracking engine and Python's engine gave identical
results (match or not, and the text of every capture); three templates (`cisco_ios_show_capability_feature_routing`,
`cisco_s300_show_ip_interface` and `cisco_s300_show_vlan`) were left out of that comparison because Python's engine runs for
about two seconds or more on a few of their pairs.

| Construct (bundled count) | Treatment |
|---|---|
| Unnamed capture group `( )` (2,569), non-capturing `(?: )` (1,592), alternation (3,022 occurrences, 199 with an empty branch) | Unchanged. Unnamed groups do not capture in the engine (`ExplicitCapture`). |
| Look-ahead `(?= )` `(?! )` (51), look-behind `(?<= )` `(?<! )` (27) | Unchanged. The rule runs on the backtracking engine (TX0310). |
| Quantifiers `*` `+` `?` `{n}` `{n,m}` `{n,}`, lazy `*?` `+?` | Unchanged. |
| **`{,m}`** (3 occurrences, 1 template) | **Rewritten to `{0,m}`** (Python reads it as "0 to m"; .NET reads it as the literal text). TX3051. |
| Character classes, ranges, negation, shorthands and escapes inside classes (`[^\s]`, `[0-9a-f]`, `[\w\.]`) | Unchanged. |
| `.`, `^` (mid-pattern, 5 rules), `$`, `\b` | Unchanged. `$` means end of line because lines contain no terminator. |
| `\d` `\D` `\s` `\S` `\w` `\W` `\t`, escaped punctuation (`\.`, `\/`, `\-`, `\"`, `\<`, `\>`, `\!`, `\#`, `\&`, `\%`, `\;`, `\=`, `\,`, `\:`, `\'`, `\{`, `\}`, `\[`, `\]`, `\(`, `\)`, `\|`, `\*`, `\+`, `\?`, `\^`) | Unchanged. |
| Literal space, tab, `#`, `-`, braces and brackets outside classes | Unchanged. |
| Top-level alternation in a rule (10 rules) | Unchanged; the implicit `\A(?: )` wrapper anchors every alternative, as Python's start-anchored matching did (the stand-alone check of [spec §4.2](../../guide/textextract/04-regular-expressions.md#42-building-the-regex-of-a-rule) makes sure the wrapper cannot be escaped). |
| Nested unbounded quantifiers (169 rules, 86 values) | Unchanged; the screen of [spec §4.3](../../guide/textextract/04-regular-expressions.md#43-matching-a-line-screening-then-extraction) protects against exponential time. |
| A quantifier after a value reference, `${X}?`, `${X}*` (99 occurrences, 32 templates) | `{{X}}?`, `{{X}}*`: the quantifier applies to the capture group ([spec §2.6](../../guide/textextract/02b-directives-versioning-and-editor-support.md#26-field-references-and-escaping-inside-patterns)). |
| Value references `${NAME}` outside a character class (inside one: untranslatable, below) | `{{NAME}}` (§3.3). |

**Reported as untranslatable (TX3029 / TX3106)**, because they have no .NET spelling with the same meaning or none that the
engine can accept (none occurs in the bundled collection):

- Python named groups and named back-references: `(?P<n>...)`, `(?P=n)`;
- numbered back-references `\1` to `\9` outside a character class (the engine's groups are named only; inside a class `\1`
  is an octal escape in both dialects and passes through, and `\9` is refused by both, which the verification parse reports);
- the escapes `\Z`, `\U` and `\N`;
- inline flag groups `(?i)`, `(?i:...)`, `(?-i:...)` and similar;
- atomic groups `(?>...)`, conditional groups `(?(...)...)`, possessive quantifiers (`*+`, `++`, `?+`, `{n,m}+`);
- a POSIX class `[[:alpha:]]`, a `[` nested inside a character class, and the set operators `&&`, `||`, `~~`, `--` inside one
  (in .NET `-[` inside a class means subtraction, which would silently change the meaning);
- in a rule pattern only (an index pattern has no references), a field reference `${NAME}` inside a character class: [spec §2.6](../../guide/textextract/02b-directives-versioning-and-editor-support.md#26-field-references-and-escaping-inside-patterns)
  reads `{{` inside a class as ordinary characters, so the converted `[{{NAME}}]` would silently mean a class of the
  characters `{`, `}` and those of the name, not the capture.

The scan that finds these constructs reads the pattern once, from left to right, a backslash and the character after it as
one pair (so `\\N` is an escaped backslash followed by `N` and is not refused), and knows character classes as [spec §2.6](../../guide/textextract/02b-directives-versioning-and-editor-support.md#26-field-references-and-escaping-inside-patterns) describes
them. Inside a class only, it refuses the POSIX form, a nested `[`, the doubled `&&`, `||`, `~~` and `--` and, in a rule
pattern, a field reference; outside a class only, the numbered back-references `\1` to `\9` and the group openings `(?P`,
`(?>`, `(?(` and the inline flag groups; anywhere, `\Z`, `\U` and `\N`. Whether a `${NAME}` is a field reference is decided
by the pattern-text rules of §3.1 and not by the pair rule: a `$$` is a literal dollar, so the `{NAME}` after one (`\$${NAME}`
too) is ordinary text. The reference checks (TX3025, TX3026) come first, so the scan meets only references that passed
them, one to a name rejected earlier (§3.6) included: inside a class, a reference to an undeclared name is TX3026 and any
other is TX3029. A class that is never closed runs to the end of the pattern. An inline flag group is `(?` followed by letters and hyphens and then `)` or `:`; a
possessive quantifier is a `+` directly after a quantifier (`*`, `+`, `?` or a brace quantifier, `{,m}` included). Only the
first construct found is reported. The description `<construct>` in the message is a short phrase naming it, for example
`an inline flag group ((?i)...)`, `a numbered back-reference (\1)`, `the set operator '--' inside a character class` or
`a field reference inside a character class`; its wording is not part of the contract ([spec §6.5](../../guide/textextract/06-diagnostics.md#65-importer-diagnostics-tx3002-to-tx3106)).

Constructs that are not on either list are not examined: the verification parse (compilation) decides. That includes the
spellings that .NET accepts and Python rejects (`\z`, `\e`, `\p{..}`, the .NET form `(?<n>...)` of a named group): the converted
pattern means what .NET gives it. The dialects can also differ for some non-ASCII characters (`\w` matches combining marks in
.NET only, and numeric characters outside the decimal digits in Python only); neither occurs in the bundled collection.

### 3.5 Converting the index

The legacy index is a text file: comment lines (`#`), blank lines, one **column header line** `Template, Hostname, Platform,
Command` (the first line that is neither blank nor a comment; compared with `Template,Hostname,Platform,Command` ignoring
case and ignoring every blank, spaces and tabs, wherever it stands), then one entry per line with four fields separated by
commas (only the first three commas separate; the command may contain commas, though none does). Fields are trimmed of
blanks. Line terminators follow the rules of §3.1; a blank or comment line may precede the header. The first line that is
neither blank nor a comment is always taken for the header: when it is not one, it is reported (TX3101) and consumed, and it
is not also read as an entry (E.TX3101.c); the lines after it are entries.

Output (layout in §3.7): the notice ([spec §10](spec-internals.md#10-conversion-change-notice), "catalog" wording), a blank line, `catalog 1`, a blank line, then the source lines
in order: blank lines are copied as empty lines, comment lines are copied with leading and trailing blanks removed, the header
line is dropped, and each entry becomes

```
entry `PLATFORM` `COMMAND` uses NAME[, NAME ...]
```

| Legacy | Catalog |
|---|---|
| Template field `a.textfsm` | name `a` (a trailing `.textfsm` is removed). |
| Template field `a:b:c` (6 entries, 15 templates) | `uses a, b, c`, in the order written: a **template set** ([spec §3.11](../../guide/textextract/03-semantics.md#311-template-sets)). The suffix is removed from **every** element (`a.textfsm:b.textfsm:c.textfsm` → `a, b, c`). Each name must be a valid template name ([spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)), otherwise TX3104. The elements are cut at the colons and not trimmed: a blank beside a colon belongs to the name and makes it invalid (`x.textfsm : y.textfsm` is TX3104, and the message quotes `x.textfsm `, blank included); only the whole field is trimmed. |
| Hostname field | `.*` and `.*^` are accepted and dropped (both match any host; 970 of 970 entries of the collection). Any other value: TX3103. |
| Platform field (a regular expression; 3 of 57 values are not plain names) | The pattern, with the translation of §3.4. It is matched against the **whole** platform name ([spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)). No `[[ ]]` group is expanded in it: a `[[` whose first bracket is not escaped puts a `[` inside a character class, which is TX3106. |
| Command field | The pattern after expanding `[[...]]` groups, then the translation of §3.4. It is matched from the **start** of the command ([spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)). |
| `pq[[rst]]` command completion (875 entries, 2,302 groups, up to 7 per command) | Expanded to `pq(r(s(t)?)?)?`, that is: each character of the bracketed text opens an optional group nested in the previous one, so any left-to-right prefix of the text may be typed. The text inside is taken literally (it is not escaped). An empty, nested or unbalanced `[[ ]]` is TX3105. |
| Entry order | Preserved. **First match wins** ([spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)). |
| Comment lines and blank lines | Preserved. |

**Completion groups.** The command is scanned once, from left to right, before anything else is done with it, and the scan
knows nothing of character classes or escapes: `[[` opens a group, the next `]]` closes it, and the text between them is the
text of the group, which must not be empty and must not contain `[[`; a `]]` outside a group closes nothing. An empty group,
a nested one, an unclosed `[[` and a stray `]]` are TX3105, wherever the `]]` stands (`x[a-z]]` and `[]]` are TX3105). The
text of a group is taken literally, so `[[[a]]]` is the group `[a` followed by a plain `]`, expanded to `([(a)?)?]`, which
does not compile and is reported by the verification parse (TX2013). The expansion comes before the scan for untranslatable
constructs, so a POSIX class `[[:alpha:]]` in a command is the group `:alpha:` and not an error; it is refused only in a
platform pattern, where nothing is expanded.

The checks of an entry line are made in this order and only the first failure is reported: four non-empty fields (TX3102),
template names (TX3104), hostname (TX3103), completion groups (TX3105), then the platform and the command patterns for
untranslatable constructs (TX3106; the platform pattern is examined first, and only the first failure is reported). A `]]` with no `[[` before it is the same error as an unclosed `[[` (TX3105).

In the converted catalog the platform is matched whole, not as a prefix, and there is no hostname ([spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)).

### 3.6 Recovery model and diagnostics contract

- **One error per line, without exception.** A legacy line yields at most one error diagnostic, the first problem in the
  order given for its kind (§3.1 for Value lines, state headers and rule lines; §3.5 for index lines); a line with an error
  is dropped, except that a state header with a bad name still opens its (invalid) block. Of the warnings and informational
  diagnostics only TX3050 accompanies a failure on its line: it is found before the failure, is kept, and sorts after it
  (E.TX3050.e); TX3051 and TX3052 come after every check of their line and are not produced for a line that fails
  (E.TX3051.d). The importer goes on after an error, so one pass reports every independent problem.
- **Cascades are suppressed in exactly these cases.** (1) A Value line rejected for TX3004, TX3005, TX3006, TX3008 or TX3029
  remembers its name as *rejected*: a reference `${NAME}` to it is not reported (TX3026) and converts without a suffix. A
  Value line rejected for TX3003 (no name can be read), TX3002 or TX3007 (the first declaration stands) leaves nothing
  behind in the table of values (it is still a Value line for TX3016, and for the blocks it behaves like a comment, §3.1).
  (2) A state header rejected for TX3011 or TX3012 (also when only TX3010 was reported for it, §3.1) opens an *invalid*
  block: its rule lines are read and checked like any other (so their own errors are reported) but no TX3020 is reported for
  them; a blank line ends the block, and a rule line after it is TX3020 as usual. (3) A header that breaks the separation
  rule (TX3010) is read as a header all the same: it opens the block its name makes of it.
- **Whole-file checks always run**: no Value line at all (TX3016), no `Start` header (TX3014), `Start` not the first header
  (TX3015, at the line of the first `Start` header). Every header line counts as a header for these two checks, `EOF`, `End`
  and rejected headers included. TX3016 means no line of the Value kind at all: it is not reported when Value lines exist
  but were rejected, each with its own code (E.TX3016.b), nor when the only Value lines are misplaced (TX3002).
- **Result.** `Succeeded` is false as soon as one error was reported; then `Text` is null and the verification parse (§3.8)
  does not run. Diagnostics are returned sorted by line, then column, then code; ties keep the order in which they were
  found. The reader's diagnostics of the verification parse follow, in their own order, and refer to the produced text.
- **Column** is always 1 for the importer's own diagnostics.
- A legacy text that the importer accepts but that the engine's reader then rejects (for example a control character inside a
  pattern, TX0005) is reported by the verification parse, never by a TX3xxx code.

### 3.7 Output layout (normative)

The produced text is exactly the following lines, each terminated by LF, in this order (`blank` is an empty line):

```ebnf
template-output = [ notice , blank ] , "textextract 1" , blank , { out-line } ;
out-line        = blank | comment-line | field-line | state-line | atend-line | rule-line ;
comment-line    = [ "  " ] , "#" , { any character } ;   (* no trailing blanks *)
field-line      = "field " , name , " " , literal , { " " , option } ;
option          = "carry" | "backfill" | "collect" | "required" | "key" | "placeholder " , '"None"' ;
state-line      = "state " , name ;
atend-line      = "at-end discard" ;
rule-line       = "  match " , literal , [ " then " , action , { ", " , action } ] ;
action          = "emit" | "reset" | "reset-all" | "fall-through" | "stop" | "finish" | "goto " , name
                | "abort" , [ " " , string ] ;
literal         = "`" , { any character, a backtick written twice } , "`" ;
string          = '"' , { any character, a backslash or double quote written with a backslash before it } , '"' ;

catalog-output  = [ notice , blank ] , "catalog 1" , blank , { cat-line } ;
cat-line        = blank | "#" , { any character } | entry-line ;   (* comments: leading and trailing blanks removed *)
entry-line      = "entry " , literal , " " , literal , " uses " , name , { ", " , name } ;
```

Both headers are version 1 of their formats: the converter writes version 1, which the engine still reads (it reads versions 1 to 3 of templates
and version 1 of catalogs, [spec §2.8](../../guide/textextract/02b-directives-versioning-and-editor-support.md#28-format-versioning)), and a bundle it writes is therefore read by every reader of version 1.

The rules that go with the grammar:

- One legacy line produces at most one output line, in the order of the source: a blank or whitespace-only line gives
  `blank`; a Value line gives a `field-line` with the options in source order and `placeholder "None"` last; a state header
  gives a `state-line`, except `EOF` (an `atend-line`) and `End` (nothing); a rule line gives a `rule-line`; a comment gives a
  `comment-line`.
- Separators are single spaces as written above; `then` actions are separated by a comma and one space. There is no trailing
  whitespace on any output line, and no tab in the layout (indentation and separators). A tab occurs only inside the text of
  a comment (comments are copied as they are; three bundled templates have one) and inside a pattern or a message, which are
  copied as they are (§3.4; none occurs in the bundled collection).
- A template comment keeps `#` and everything after it, trailing whitespace removed; it is in column 1 when the source
  comment started in column 1 and is indented by exactly two spaces otherwise. An index comment has its leading and trailing
  blanks removed.
- The notice is the four comment lines of [spec §10](spec-internals.md#10-conversion-change-notice) (the template or catalog wording), followed by a blank line; it is omitted
  when `IncludeNotice` is false. The importer never varies it; the one exception is outside the importer: when the converter
  application filters the catalog by platform (§4, *Platform filter*) it extends the second line of the catalog notice with a
  clause, so that the notice stays four comment lines and a blank line. The file ends with the final LF of its last line (no
  extra blank line); the output of an index or template that ends in blank lines ends with those empty lines.
- The same input and options give byte-identical output.

Appendix E gives one complete legacy template and one complete legacy index with their exact converted text (E.GOLDEN-TEMPLATE, E.GOLDEN-INDEX),
covering every line kind, the option orders, the actions, the brace and backtick escapes and the message escaping.

### 3.8 Verification and determinism

- After producing the text, when no error was found, the importer reads it with `TextExtractTemplate.Parse` (or
  `TemplateCatalog.Parse`) using `ImportOptions.Limits` (or `CatalogLimits`), and appends that reader's diagnostics to the
  result unchanged. A result is `Succeeded` only if no error remains; then `Text` is the converted text. When the reader
  reports an error, `Text` is null. The reader applies its own size limit to the produced text, which can be longer than the
  legacy text it comes from (it carries the header line and the notice): a legacy text under `Limits.MaxTemplateChars` (an
  index: `CatalogLimits.MaxCatalogChars`) can give a produced text over it, and then the reader's TX0001 at 1:1 is the only
  diagnostic of the reader and ends the result (E.IMPORT-7).
- The conversion depends only on the legacy text and the options: no clock, no environment, no randomness. Converting the same
  input twice gives byte-identical output.
- Bundle-level observations that are *not* importer errors are for the converter application to report (§4): template files
  without any index entry (2 in the whole collection), index names without a template file (0).
- On the whole collection the importer produces **no error** for any of the 979 templates or the 970 index entries;
  informational and warning output is: TX3050 for 3 rules, TX3051 for 3 occurrences, TX3052 for 1 value, TX0112 for 1 value,
  TX0206 for 5 states, TX0310 for 62 rules.

---

## 4. The converter application and the bundle

The importer converts one text. The **converter application** (the console program `Apps.Cli.TextExtract`, a composition root)
applies it to a whole collection and writes the **bundle**, the converted collection that the gate of [spec §11](spec-internals.md#11-conformance) uses. This section is
the contract of its `convert` command and of the bundle (the other commands are §5 to §11); the engine does not depend on either. The repository keeps
only the bundle, not the collection it was made from: the refresh script ([spec §12.7](spec-internals.md#127-refreshing-the-bundle)) stages a temporary copy of an upstream
checkout for the converter and removes it afterwards.

**Command line.**

```text
convert <source-directory> <output-directory> [--tag <tag>] [--source-prefix <prefix>] [--platforms <file>]
```

- `<source-directory>` is a copy of the template directory of the collection (not searched recursively): the directory that
  holds the `*.textfsm` files together with `index`, `LICENSE` and `NTC_TEMPLATES_VERSION`; any other file in it is ignored
  (see below). The repository keeps no such copy; the refresh script ([spec §12.7](spec-internals.md#127-refreshing-the-bundle)) stages one for each run. It is not the
  `ntc_templates/templates` directory of an upstream checkout: that directory has no `LICENSE` (the upstream project keeps it
  at the root of the release) and no `NTC_TEMPLATES_VERSION`, so `convert` refuses it as a usage error unless both files are
  added to it. `<output-directory>` is created if it does not exist.
- `--tag` is the release tag written into the notices (`UpstreamTag`). Without it the tag is the first line of the file
  `NTC_TEMPLATES_VERSION` in the source directory, with the blanks at both ends removed (the line terminator is not part of
  the line; the bundled file holds `v9.3.0` and a line feed). A tag given with `--tag` is not trimmed: one that is empty, has
  leading or trailing blanks or contains a control character is a usage error, as is the absence of both sources.
- `--source-prefix` is the text put before a file name to form `SourcePath`, the path of the legacy file inside the upstream
  release; default `ntc_templates/templates/` (the place of the template directory in a release of the collection). It is empty
  or ends with `/`, and obeys the rules of `SourcePath` (§2). So `SourcePath` is `ntc_templates/templates/cisco_ios_show_version.textfsm`
  for that file and `ntc_templates/templates/index` for the index.
- `--platforms` is the path of a **platform file**, which lists the platforms whose catalog entries and templates the bundle
  keeps. The option narrows what is written, not what is converted (see *Platform filter* below). Without it the whole
  converted collection is written, byte for byte as described in this section. Like the other options it may stand anywhere
  after the command, is given at most once and needs a value.

**What is read and written.**

| Source file | Output file | Notes |
|---|---|---|
| `NAME.textfsm` | `NAME.textextract` | Converted by `LegacyTemplateImporter` with the notice. `NAME` must be a valid template name ([spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)), otherwise the file is reported with TX3104 (no position) and is not converted. |
| `index` (required) | `index.textextract-catalog` | Converted by `LegacyIndexImporter` with the catalog wording of the notice. The extension cannot collide with a template (`NAME.textextract`). With `--platforms`, only the entries of the listed platforms are written, and the second line of the notice says so. |
| `LICENSE` (required) | `LICENSE` | Copied byte for byte: the notices point to it. |
| `NTC_TEMPLATES_VERSION` | `NTC_TEMPLATES_VERSION` | Written as the tag followed by a line feed. |
| any other file or directory | none | Ignored, and listed in the report. |

Files are processed in the ordinal order of their full names, extension included (character by character, by code unit: an
upper-case letter sorts before a lower-case one and `-` before `.`), the index last; the entries that are ignored are listed in
the same order. The extension counts: in the whole collection `alcatel_sros_show_service_sdp-using.textfsm` comes before
`alcatel_sros_show_service_sdp.textfsm`, and `oneaccess_oneos_show_tacacs-server.textfsm` before
`oneaccess_oneos_show_tacacs.textfsm` (the names without the extension would sort the other way). The output therefore does
not depend on the order in which the file system lists the files.

Files are read as UTF-8 (a byte-order mark is dropped by the importer; a file that is not valid UTF-8 is a usage error) and
written byte for byte as the importer returns the text: UTF-8 without byte-order mark, LF line ends, a final LF. A bundle that
is stored in a version-control system must be stored byte for byte (line-ending conversion switched off for it), because the
tests compare bytes and the copied `LICENSE` must stay identical to the original.

**All or nothing.** All files are read and converted before anything is deleted or written. If any file has an error
diagnostic, nothing is written or deleted. Otherwise the converter first writes every new file under a temporary name in the
output directory, so a full disk or a name that cannot be created fails the run with the earlier bundle untouched and the
temporary files removed. Only then does it delete from the output directory the files a previous run could have written (names
ending `.textextract`, the catalog file, `LICENSE` and `NTC_TEMPLATES_VERSION`; other files are left alone) that the new bundle
does not replace, and move the new files to their names, so a template that disappeared from the collection disappears from
the bundle. The output directory is therefore cleaned of bundle-named files: do not keep a file of your own under such a name
there. The move into place is not one operation, so a failure in that last step can still leave new files beside old ones. A template file that no index entry names is converted and written like any other (with `--platforms` it is converted but not written).

**Platform filter.** With `--platforms <file>` every template and the index are still read, converted and checked exactly as
without it, so a collection with an error is refused whole whatever the file lists (all or nothing, above), the diagnostics are
the same, and the counts of the summary are those of the whole collection. Only the output is narrowed.

The platform file is UTF-8 (a leading byte-order mark is dropped) with LF or CRLF line ends. Each line holds one platform name
or nothing: a blank line is ignored, `#` starts a comment that runs to the end of the line (a whole line or the end of a line
that has a name), and white space around the name is dropped. A name is lower-case letters, digits and underscores, as the names
of the device-type platforms are (`cisco_ios`, `cisco_xr`, `huawei_vrp`), and nothing else. A name may be followed by the marker
`no-templates`, separated from it by white space and put before any comment: it declares that the collection has no template for
that platform on purpose (`frr no-templates`). For example:

```text
# platforms to keep
cisco_ios
cisco_asa
frr no-templates   # a driver exists, the collection has no templates for it
```

An entry of the catalog stays when its platform pattern matches the whole of at least one listed name. The pattern is read as
the catalog's own lookup reads it, as the regular expression `\A(?:pattern)\z`, case-sensitive, built the same way: the entry
`cisco_(asa|ftd)` stays when `cisco_asa` is listed; an entry for `cisco` does not stay for `cisco_ios` (a pattern that is only the
beginning of a name), and an entry for `cisco_ios_xe` does not stay either (a pattern longer than the name). A template is written
when a kept entry names it, so a template shared by a kept and a removed entry is written, a template that only removed entries
name is not, and a template that no entry names is converted and checked but not written. The catalog is written with the
kept entries only, in their order, with all the comment lines of the index. The blank lines that surround removed entries shrink
to one blank line, and the blank lines that would end the catalog are dropped, so that removing a platform leaves no run of
blank lines. The change notice of the catalog stays the four comment lines and the blank line of [spec §10](spec-internals.md#10-conversion-change-notice), but its second line, the
one that says what was changed, says that entries were removed:

```text
# Changed: converted to the TextExtract catalog syntax; the entries of platforms not listed in <file> were removed; otherwise unmodified.
```

where `<file>` is the name of the platform file without its directory (the licence of the collection asks that a changed file say
so). Without `--platforms` the line is the one of the unfiltered notice, `# Changed: converted to the TextExtract catalog syntax;
otherwise unmodified.`, and the notice of the templates is as always.

**The repository's bundle.** The repository keeps the bundle as nine folders, `src/nettiller/Drivers/<Vendor>/templates`
for Arista, Cisco, Fortinet, Huawei, Juniper, Linux, MikroTik, PaloAlto and Vyos, and each folder is the output of a run of
its own with a platform file of its own ([spec §12.6](spec-internals.md#126-the-bundle) lists the platforms and counts of each).
The committed `bundle-platforms.txt` of a vendor lies inside its folder, where the converter, which deletes only the files it
writes, leaves it, and the vendor package embeds it with the folder. The shared file
`src/nettiller/Templates/TextExtract/bundle-platforms.txt` lists the five platforms that no vendor templates folder serves, all marked
`no-templates`. Together the ten files list the 22 template platforms of the default driver registry of NetTiller, 14 of them
with entries in the index and 8 marked; the nine folders hold 544 of the 970 entries and 549 of the 979 templates. Tests keep
the files equal to the drivers ([spec §12.6](spec-internals.md#126-the-bundle)).

**One run for each vendor.** `scripts/pwsh/Sync-NtcTemplates.ps1` holds a vendor table of nine rows and runs `convert` once
for each row over the same staged collection, with a platform file named `bundle-platforms.txt` that it writes from the row
into a temporary folder and with an output folder of its own. It copies the outputs into
`src/nettiller/Drivers/<Vendor>/templates` only when every run has succeeded
([spec §12.7](spec-internals.md#127-refreshing-the-bundle)).

The platform file is matched against the converted catalog after the conversion, and these are **conversion errors** (exit code
1, nothing written): a listed name without the marker that no entry matches, a name with the marker that some entry matches (the
marker is a promise, so a contradiction is an error), and a match that exceeds the match timeout of the catalog options. Each
is one line of the report (item 1 below) that names the file and the line, and counts as an error. They are checked only when the
index was converted without error, because a failed index has no entries to match. A platform file that is missing, is a directory,
has a file name with a control character, cannot be read, is not valid UTF-8, lists no platform at all, has a name that is not valid, lists a
name twice (the message names the first line) or has anything after the name but the marker is a **usage error** (exit code 2);
the message names the line.

**Report.** One item per line on standard output (UTF-8, LF), in this order:

1. the diagnostics of every file, files in ordinal order of the source name and the index last, each as `<file>: ` followed by
   `Diagnostic.ToString()` ([spec §8.2](../../guide/textextract/08a-public-api.md#82-diagnostics)). `<file>` is the legacy file name for the importer's own diagnostics (TX3xxx, whose
   positions refer to it) and the output file name for the diagnostics of the verification parse (whose positions refer to
   the converted text). A template file whose name is not valid ([spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library)) is reported as
   `bad name.textfsm: TX3104 Error: 'bad name' is not a valid template name.`, that is without a position and with the file
   name without `.textfsm` in the message, and is not converted. With `--platforms`, the problems of the platform file follow the
   diagnostics of the index, one line each as `<file>: line <n>: <message>`, where `<file>` is the name of the platform file without
   its directory and the line is that of the platform file; they are counted as errors;
2. `<file>: not referenced by the index` for each template file that no index entry names (2 in the whole collection); items
   2 and 3 need the names of the index, so they are printed only when the index was converted without error;
3. `index: template '<name>' has no file` for each distinct template name of the index without a file (0 in the whole collection), in
   ordinal order;
4. `<name>: ignored` for each ignored entry, in ordinal order of the names (the copy staged for the whole collection holds
   none; the small example below holds one, `.gitattributes`);
5. with `--platforms`, when the run has no error, `kept <T> templates and <E> index entries; dropped <t> templates and <e> index
   entries.`, where `<T>` is the number of templates written, `<E>` the number of entries of the written catalog, and `<t>` and `<e>`
   the numbers of converted templates and entries that were not written (the templates that no kept entry names, the unreferenced
   ones included, and the entries of other platforms);
6. the summary `converted <T> templates and <E> index entries; <X> errors, <Y> warnings, <Z> infos.`, where `<T>` is the number
   of templates converted without error, `<E>` the number of entries of the converted catalog (0 when the index failed) and
   `<X>`, `<Y>`, `<Z>` the numbers of diagnostics of each severity in item 1 (the problems of a platform file count as errors). The
   summary counts what was converted, whether or not `--platforms` narrowed what is written.

Items 2 to 4 are observations, not errors. **Exit code**: 0 when `<X>` is 0 (the bundle was written); 1 when it is not (nothing
was written); 2 for a usage error (missing or unknown arguments, a missing source directory, `index` or `LICENSE`, an
invalid tag or prefix, a platform file that cannot be used, a file that is not valid UTF-8, an output directory that cannot be
created), with one line on standard error and nothing written or deleted. A usage error is reported by the first of these checks
that fails: (1) the command line (a missing or unknown command word, an unknown or repeated option, an option without its value, a missing or surplus argument);
(2) the source directory exists; (3) the tag (`--tag`, otherwise the version file; an absent or invalid tag); (4) the prefix;
(5) the platform file, when `--platforms` is given (it exists and is not a directory, its file name has no control character, it can be read
and is valid UTF-8, and its content is valid, in this order);
(6) `index`, then `LICENSE`, exist in the source directory; (7) every file is valid UTF-8, in processing order; (8) the output
directory can be created. The same arguments and files give the same files and the same report.

For the whole collection, staged as the refresh script stages it and converted without `--platforms`, the report ends with these
lines, the exit code is 0 and the output holds 982 files (979 templates, the catalog, `LICENSE` and `NTC_TEMPLATES_VERSION`):

```text
aruba_aoscx_show_bgp_all_all-vrfs_summary.textfsm: not referenced by the index
bogus_for_testing.textfsm: not referenced by the index
converted 979 templates and 970 index entries; 0 errors, 9 warnings, 66 infos.
```

With one platform file that joins the lines of the ten platform files of the repository (what the converter's real-collection
test does) the report has one more line before the summary, the exit code is 0 and the output holds 552 files (549 templates,
the catalog, `LICENSE` and `NTC_TEMPLATES_VERSION`). Its templates (those a folder lists as changed by hand aside), `LICENSE` and version file are byte for byte those of the
nine folders, and its catalog holds exactly the entries of their catalogs. A run of the refresh script reports the counts of
one vendor.

```text
aruba_aoscx_show_bgp_all_all-vrfs_summary.textfsm: not referenced by the index
bogus_for_testing.textfsm: not referenced by the index
kept 549 templates and 544 index entries; dropped 430 templates and 426 index entries.
converted 979 templates and 970 index entries; 0 errors, 9 warnings, 66 infos.
```

A small example. The source directory holds the files below; the extension decides the order of
`cisco_show_a-detail.textfsm` and `cisco_show_a.textfsm`, and that the template `cisco_show_b` is not in the index while the
index names `cisco_show_c`, which has no file.

Source directory (`src`), file by file (in ordinal order of the names):

`.gitattributes`:

```text
* -text
```

`LICENSE`:

```text
Example licence notice.
```

`NTC_TEMPLATES_VERSION`:

```text
v1.2.3
```

`cisco_show_a-detail.textfsm`:

```text
Value A (\S+)

Start
  ^a{,3}${A} -> Record
```

`cisco_show_a.textfsm`:

```text
Value A (\S+)

Start
  ^a ${A} -> Record
  ^b{,2}${A} -> Record
```

`cisco_show_b.textfsm`:

```text
Value B (\S+)

Start
  ^b ${B} -> Record
```

`index`:

```text
Template, Hostname, Platform, Command
cisco_show_a.textfsm, .*, cisco_ios, sh[[ow]] a
cisco_show_a-detail.textfsm, .*, cisco_ios, show a detail
cisco_show_c.textfsm, .*, cisco_ios, show c
```

Command `convert src out`: exit code 0; the report on standard output:

```text
cisco_show_a-detail.textfsm: TX3051 Info at 4:1: '{,3}' was rewritten to '{0,3}'.
cisco_show_a.textfsm: TX3051 Info at 5:1: '{,2}' was rewritten to '{0,2}'.
cisco_show_b.textfsm: not referenced by the index
index: template 'cisco_show_c' has no file
.gitattributes: ignored
converted 3 templates and 3 index entries; 0 errors, 0 warnings, 2 infos.
```

Output directory (`out`), file by file (in ordinal order of the names):

`LICENSE`:

```text
Example licence notice.
```

`NTC_TEMPLATES_VERSION`:

```text
v1.2.3
```

`cisco_show_a-detail.textextract`:

```text
# Converted from ntc_templates/templates/cisco_show_a-detail.textfsm of the ntc-templates project, release v1.2.3.
# Changed: converted to the TextExtract template syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.

textextract 1

field A `\S+`

state Start
  match `a{0,3}{{A}}` then emit
```

`cisco_show_a.textextract`:

```text
# Converted from ntc_templates/templates/cisco_show_a.textfsm of the ntc-templates project, release v1.2.3.
# Changed: converted to the TextExtract template syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.

textextract 1

field A `\S+`

state Start
  match `a {{A}}` then emit
  match `b{0,2}{{A}}` then emit
```

`cisco_show_b.textextract`:

```text
# Converted from ntc_templates/templates/cisco_show_b.textfsm of the ntc-templates project, release v1.2.3.
# Changed: converted to the TextExtract template syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.

textextract 1

field B `\S+`

state Start
  match `b {{B}}` then emit
```

`index.textextract-catalog`:

```text
# Converted from ntc_templates/templates/index of the ntc-templates project, release v1.2.3.
# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.

catalog 1

entry `cisco_ios` `sh(o(w)?)? a` uses cisco_show_a
entry `cisco_ios` `show a detail` uses cisco_show_a-detail
entry `cisco_ios` `show c` uses cisco_show_c
```

The same example with the platform filter. Suppose the index has a fourth line, `cisco_show_d.textfsm, .*, linux, show d`, the
source directory has the template `cisco_show_d.textfsm`, and the file `platforms.txt` (outside the source directory) holds the
lines `# platforms to keep`, `cisco_ios` and `frr no-templates   # no template on purpose`. Command
`convert src out --platforms platforms.txt`: exit code 0; the report on standard output (the diagnostics are those of the run
without the option):

```text
cisco_show_a-detail.textfsm: TX3051 Info at 4:1: '{,3}' was rewritten to '{0,3}'.
cisco_show_a.textfsm: TX3051 Info at 5:1: '{,2}' was rewritten to '{0,2}'.
cisco_show_b.textfsm: not referenced by the index
index: template 'cisco_show_c' has no file
.gitattributes: ignored
kept 2 templates and 3 index entries; dropped 2 templates and 1 index entries.
converted 4 templates and 4 index entries; 0 errors, 0 warnings, 2 infos.
```

The output directory holds `LICENSE`, `NTC_TEMPLATES_VERSION`, `cisco_show_a-detail.textextract`, `cisco_show_a.textextract` (the
templates of the unfiltered run, byte for byte) and the catalog, without the `linux` entry and with the second line of its notice extended:

```text
# Converted from ntc_templates/templates/index of the ntc-templates project, release v1.2.3.
# Changed: converted to the TextExtract catalog syntax; the entries of platforms not listed in platforms.txt were removed; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.

catalog 1

entry `cisco_ios` `sh(o(w)?)? a` uses cisco_show_a
entry `cisco_ios` `show a detail` uses cisco_show_a-detail
entry `cisco_ios` `show c` uses cisco_show_c
```

**Using a bundle.** The harness of the gate ([spec §11](spec-internals.md#11-conformance)) opens a bundle by parsing `index.textextract-catalog` with
`TemplateCatalog.Parse` and building a `TemplateLibrary` whose source returns the text of `<name>.textextract` in the bundle
directory, or `null` when there is no such file. Names reach the source only when they have passed the template-name syntax of
[spec §8.7](../../guide/textextract/08b-templates-catalog-and-exceptions.md#87-catalog-and-library), so a path cannot be built from them that leaves the directory. The gate
of the repository opens the nine folders and runs a fixture against the first folder whose catalog has an entry for it
([spec §11.2](spec-internals.md#112-gate-a-fixtures-reproduce)); an architecture test requires every vendor folder to be listed
in the test projects that read them.
