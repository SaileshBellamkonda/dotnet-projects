# TextExtract — Diagnostics

## 6. Diagnostics

### 6.1 Model

Every problem found while reading a template, a catalog, or running an extraction, and every conversion remark, is a
**diagnostic**:

| Property | Meaning |
|---|---|
| `Code` | Stable identifier `TXnnnn`. Codes never change meaning and are never reused. |
| `Severity` | `Info`, `Warning` or `Error`. An *error* makes the operation fail; warnings and infos never change a result. |
| `Message` | English text produced from the message template of the code, with `<name>` placeholders replaced by values. Text that comes from the template author (an abort message, a name) is cut to 64 characters, followed by `...` when longer. |
| `Line`, `Column` | 1-based position in the *template, catalog or legacy source* for read-time diagnostics. For run-time diagnostics, `Line` is the 1-based number of the *input line* (0 when no line applies) and `Column` is 0. For the diagnostics of `CheckExamples` (TX1110 to TX1112), `Line` and `Column` are those of the `example` keyword in the template; they have no input line. `0` means "not applicable". A column counts UTF-16 code units. |
| `Source` | Optional name of the template (or catalog) the diagnostic belongs to; set by template sets and libraries. |

Rules that apply to all diagnostics:

- **Bounded excerpts.** The only diagnostics that echo text are TX1001, which shows the first **64 characters** of the offending input line, followed by `...` if the line is longer, and TX1111, which shows two values of an example; the input and the expected values of an example are template text, and are cut the same way. No other diagnostic contains input text, and none contains more than 64 characters of template text (a longer abort message, name or value is cut the same way). A cut never splits a
  surrogate pair: when the 64th character would be the first half of a pair, the cut is one character earlier. Every control
  character (Unicode category Cc, tab included) in an excerpt or in cut template text is replaced by `?`.
The replacement does not depend on a cut: template text that a message echoes whole, such as the literal of TX0213,
shows a tab inside it as `?` all the same, and carries no `...`.
- **Order.** Read-time diagnostics are returned sorted by line, then column, then code. Diagnostics equal in all three keep the
  order in which the checks found them (the sort is stable); where that order matters the code says so (TX0108).
- **Positions.** Each code in the tables below names the token it points at. Tests may assert code, severity, line and
  column; they should not assert the wording of `<reason>` values that come from the platform regex parser. The importer's own
  diagnostics (the TX3xxx codes) always have column 1 (§6.5); the diagnostics of its verification parse keep the columns of
  the produced text. A leading U+FEFF of a template, catalog or legacy text is ignored, and the columns of its first line
  count from the character after it (the size limits count the text as given, the mark included).
- **Messages** use the templates below verbatim; `<x>` is replaced by the value.
A line, column, length, count or limit in a message is written as a decimal integer in plain digits of the invariant
culture, without grouping or native digits (`100000`, not `100,000`); the timeout of TX1005 is written as §6.3 says.
- **Suggestions.** The messages of TX0011, TX0105, TX0220, TX0306, TX0401 and TX0708 may end with the sentence
  ` Did you mean '<name>'?`, in every format version. It is added when exactly one candidate is within one edit of what was
  written (two edits when what was written has six characters or more); an edit inserts, deletes or replaces one character, so a
  swapped pair is two, and the comparison is case-sensitive. When two or more candidates are close there is no suggestion. The
  candidates are the keywords of the format version (TX0011), the field options of the version (TX0105), the declared state
  names (TX0220), the declared field names (TX0306), the type words of the version (TX0401) and the fragments declared on
  earlier lines (TX0708). The catalog messages (the TX0011 of a catalog) never have one.
- **Names.** The name before the colon in the tables is the name of the code and is unique among all codes (no two codes
  share one); `DiagnosticCodes.GetName` returns it (§8.2).
- **Examples** are given as complete inputs with the exact list of diagnostics in Appendix E (vector `E.TXnnnn`). Each
  list shows *all* diagnostics of the input, so cascades are visible. The run-time codes of the typed values and of the example
  check (TX1101, TX1102, TX1110 to TX1112) are shown by the vectors D.33, D.34, D.40 and D.43 of Appendix D, whose input is an
  extraction or an example.
- Cancellation is not a diagnostic: it is `OperationCanceledException` (§8.9).

#### 6.1.1 Reading a template: passes and the model after errors

A template is read in two passes, so that one pass reports as many independent problems as possible without trusting
anything that was rejected.

**Pass 1, reading.** The lines are examined in order, each on its own.

1. *Size.* A text longer than `MaxTemplateChars` is TX0001 and nothing else is examined.
2. *Lexical step.* The line is read from left to right, one character at a time, and split into tokens (§2.3). The scan
   stops at the first character that is invalid where it stands, and the line is **dropped**: it contributes nothing and
   nothing else is reported for it. The code depends on the character, in the order the characters are met: a character
   that cannot be part of any token (TX0004); a control character other than tab inside a literal (TX0005); in a string, a
   backslash that is not followed by `"` or `\` (TX0008). A line that ends inside a literal is only discovered at its end,
   after every character of the literal was examined: the literal is then unterminated, TX0006 (pattern) or TX0007
   (string), reported at its opening delimiter. Consequently TX0006 and TX0007 never accompany another lexical error of the
   line, and a control character or a bad escape inside a literal that is never closed is reported as TX0005 or TX0008.
3. *First directive.* The first line that survives the lexical step and has at least one token is the first directive
   line. If its first token is not the word `textextract`, TX0002 is reported at that token, and the line is then processed
   as usual. If there is no such line at all, TX0002 is reported at 1:1. A header line found later is accepted (a
   header is a header whether or not it is first); only a *second* header line is TX0009.
4. *Directive step.* The directive is read as the grammar of §2.4 says. A directive reports **at most one syntax
   problem**, the first one met from left to right, except where a code below says that scanning goes on (the options of
   a `field` line, TX0105 to TX0108; the reference scan of a pattern, §2.6). Extra tokens (TX0012) are noted only for a
   directive that takes effect: a directive that is dropped or rejected for another reason reports that reason alone. Then the declaration is *accepted* or
   *dropped* as the table below says. Name problems (TX0111, TX0103, TX0104 on a field; TX0111, TX0202, TX0203 on a state)
   are tested in that order and only the first is reported.

The checks of each directive are made in this order, and the examination of the line stops at the first failure unless
the table says that it goes on:

| Directive | Order of the checks |
|---|---|
| `textextract` | second header (TX0009); version (TX0003); extra tokens (TX0012). The version in force starts after an accepted header line (§2.8) |
| `field` | after an example (TX0510, versions 2 and 3, checked first); after a state (TX0101); shape (TX0102); name (TX0111, TX0103, TX0104); then, without stopping: the options in order of appearance (TX0105, TX0106, TX0107, TX0401, TX0402, TX0711 for words; a repeated option is ignored together with the string of a repeated `placeholder` or `default` and the word of a repeated `as`; a pattern, a string or a comma where an option is expected ends the scan with TX0012), the combinations (TX0108), the value of `default` (TX0712), the pattern (TX0113, or TX0302); finally the count (TX0110, which stops the reading) |
| `fragment` | (version 3) after an example (TX0510, checked first); after a state (TX0702); shape (TX0701); name (TX0111, TX0703, TX0704); then, without stopping: the literal (TX0705, or TX0302); extra tokens (TX0012) |
| `at-end` | shape (TX0114); second `at-end` (TX0115); extra tokens (TX0012) |
| `state` | after an example (TX0510, versions 2 and 3, checked first); shape (TX0201); name (TX0111, TX0202, TX0203); count (TX0205, stops the reading); extra tokens (TX0012, only for an accepted state) |
| `match` | after an example (TX0510, versions 2 and 3, checked first); before any state (TX0210); shape (TX0211); `then` (TX0212); the action list (TX0213, TX0214, TX0215); combinations (TX0217, then TX0216); counts (TX0218, then TX0219, both stop the reading); then, without stopping: the length of the literal (TX0302) |
| `example` | (versions 2 and 3) shape (TX0501: the line opens an invalid example); extra tokens (TX0012, only for an accepted example) |
| `input` | (versions 2 and 3) outside an example (TX0503); shape (TX0504); extra tokens (TX0012) |
| `expect` | (versions 2 and 3) outside an example (TX0503); then the cells from left to right, the first problem met: the shape of a cell or a value that is not an integer, a Boolean or a string (TX0505), a comma that is missing, doubled, leading or trailing (TX0506) |

**Pass 2, checking.** After the last line, and **only if reading was not stopped**, the checks that need the whole template
run: no field (TX0109), no state (TX0204), the fragments in file order (version 3: TX0305, TX0707, TX0708, TX0303, TX0706,
TX0304), the field patterns (TX0305 in version 3, TX0308, TX0708, TX0303 for a pattern that references a fragment, TX0309,
TX0304), then every accepted rule in the order of the file (its `goto` target, TX0220; its references, TX0305 to TX0307 and
TX0708; its expanded length, TX0303; its stand-alone and final regular expression, TX0301 and TX0304; its construct scan for
the screen, TX0310), then the cells of every `expect` line of an accepted example in the order of the file (the field,
TX0507; a scalar field given twice, TX0508; the value, TX0509), then the unused fields (TX0112), the unused fragments (TX0710)
and the unreachable states (TX0206). The strict admission checks (TX0311, TX0312, only under the options of §8.4) are the
last checks of a rule: they run only for a rule that passed every other check, and one rule can get both.

A template with any **error** diagnostic is rejected as a whole; warnings and infos accompany a valid template. What
the reader still examines after an error is the following, and nothing else:

| Effect on the model | Codes |
|---|---|
| **Line dropped**: nothing is recorded; nothing else is reported for the line | Lexical errors TX0004 to TX0008; TX0009, TX0010, TX0011; TX0101, TX0102; a *field* name problem: TX0103, TX0104, TX0111; TX0114; the second `at-end`, TX0115; TX0210; the rule syntax errors TX0211 to TX0217; TX0503 to TX0506, TX0510 (versions 2 and 3); the fragment line problems TX0701 to TX0704 (version 3) |
| **Accepted although noted**: the declaration takes effect | TX0012 (extra tokens after a complete directive); on a field: TX0105 to TX0108, TX0401, TX0402, TX0711 (the offending option is ignored), TX0712, TX0113, TX0302; on a fragment: TX0705, TX0302, TX0706 to TX0708 (the fragment is declared and rejected, and what references it is rejected too); on a rule: TX0302 (accepted, but neither scanned nor compiled) |
| **State rejected, rules kept**: the `state` line opens an *invalid state* | TX0201, TX0202, TX0203 and TX0111 on a state line. The rules that follow belong to it and are read and checked like any others (a `goto` in them counts); the state cannot be a `goto` target (TX0220), is never the initial state, is not reported by TX0206 and does not count for `MaxStates` |
| **Example rejected, clauses kept**: the `example` line opens an *invalid example* | TX0501 (versions 2 and 3). The `input` and `expect` lines that follow belong to it and are read and checked like any others (so no TX0503 follows); nothing of it is recorded and it is not counted in `ExampleCount` |
| **Header line**: nothing else changes | TX0002 (the line is processed as usual); TX0003 (the line still counts as the header) |
| **Reading stops**: the diagnostics so far plus the one below are returned; pass 2 does not run | TX0001, TX0110, TX0205, TX0218, TX0219 |
| **Found by pass 2** | TX0109, TX0204, TX0112, TX0206, TX0220, TX0301, TX0303 to TX0312; TX0507, TX0508, TX0509 (versions 2 and 3); TX0706 to TX0708 and TX0710 (version 3) |

Consequences, stated once:

- A dropped `field` line declares nothing, so every rule that references that name reports TX0306.
- An accepted field stays declared whatever is wrong with its options or pattern. References to it resolve and count as uses
  (TX0112). When its pattern itself is bad (TX0113, TX0302, TX0304, TX0308, TX0309) the rules that use it are scanned but
  **not expanded**: no TX0301 or TX0303 follows from a bad field.
- A dropped rule line records nothing: its `goto` is neither checked (TX0220) nor counted for reachability (TX0206), its
  references do not count as uses, its pattern is not examined. A rule with a pattern problem (TX0301, TX0303 to
  TX0309) is accepted: its `goto` counts.
- A rule is **scanned** (its references recorded) unless it was dropped or is over `MaxPatternChars` (TX0302). The recorded
  references are what TX0112 uses, so a rule that later fails TX0301, TX0303, TX0304, TX0306 or TX0307 still counts the
  references found before the failure.
- The initial state is the first state that was *accepted*; a rejected state is never initial.
- The check of a `goto` target (TX0220) and the checks of the pattern of the same rule are independent of each other: a rule
  can report both.

#### 6.1.2 Catalogs and importer

A catalog is read in the same way (§6.4): the same two passes, the lexical rules of §2.3 with `.` also a word character, the
catalog header as the first directive (second header TX0009; version TX2011; extra tokens TX0012), and `entry` as the only
other directive. The checks of an entry are: shape (TX2012), then for each of its two patterns its length (TX0302) or, when
it is short enough, that it builds on its own (TX2013); then the count (TX2016, which stops the reading). An entry with any
problem is dropped. The count is checked only for an entry that passed all of these checks: a dropped entry is not
counted toward `MaxEntries`, and an invalid entry beyond the limit reports its own diagnostic, not TX2016. Extra tokens
after the last template name of an entry are a deviation of its shape (TX2012 at the `entry` keyword); TX0012 is used for
extra tokens only after the catalog header. The importer's own model is in [converter §3.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#36-recovery-model-and-diagnostics-contract).

### 6.2 Template diagnostics (TX0001 to TX0712)

Read by `TextExtractTemplate.Parse`. *Position* says where `Line` and `Column` point. Examples are fragments of the complete
inputs of Appendix E; the rows for TX0311, TX0312 and TX0701 to TX0712 have inline examples only, and their vectors are tests of
the engine. The *base template* of those inputs, which produces no diagnostic itself, is

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
```

| Code | Sev. | Name: message | Cause, position and effect | Example |
|---|---|---|---|---|
| TX0001 | E | TextTooLarge: The text has <length> characters; the limit is <limit>. | The template text is longer than `MaxTemplateChars` (a catalog: `MaxCatalogChars`; the importer reports it for a legacy text longer than `Limits.MaxTemplateChars` or `CatalogLimits.MaxCatalogChars`, before it examines anything, and for a produced text over the same limit when its verification parse reads it, [converter §3.8](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#38-verification-and-determinism)). The length counts a leading byte-order mark. **Reading stops: this is the only diagnostic.** Position 1:1. | `MaxTemplateChars = 20` with the base template; the importer: a defective legacy text over its limit. (E.TX0001, E.IMPORT-3, E.IMPORT-4, E.IMPORT-5, E.IMPORT-7) |
| TX0002 | E | MissingHeader: The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'. | The first line that holds a directive is not the header line, or the text holds no directive at all (nothing but blanks, comments and lines dropped for lexical errors). At the first token of that line, or at 1:1 when there is none. A header that comes later is still accepted (no TX0009). | `` field OK `y` `` as the first directive; empty text. (E.TX0002.a, E.TX0002.b, E.TX0002.c, E.VERSION-17) |
| TX0003 | E | UnsupportedVersion: Format version '<version>' is not supported; this engine reads versions 1 to 3. | The version token of the header is not the word `1`, `2` or `3`, or is missing (then `<version>` is empty). `<version>` is the token as written in the source (a literal keeps its delimiters), cut to 64 characters. At the version token, or at the first column after the keyword when there is none. The line still counts as the header. Which versions a reader accepts, and when the number changes: §2.8. | `textextract 4`; `textextract 02`; `textextract` alone; `` textextract `2` `` (a literal is not the word 2). (E.TX0003.a to E.TX0003.c, E.VERSION-3 to E.VERSION-9.e, E.VERSION-11) |
| TX0004 | E | InvalidCharacter: Unexpected character '<char>' (U+<code>); patterns go in backticks and strings in double quotes. | A character outside any literal that is not whitespace, a word character, `-`, a comma or the start of a literal or comment (control characters included). At the character; a supplementary character is one character of two UTF-16 units and the column is that of its first unit. `<char>` is the character itself, or `?` for a control character or a lone surrogate; `<code>` is its code point in uppercase hexadecimal with at least four digits. **Lexical error: the line is dropped, and only the first lexical error of a line is reported** (§6.1.1). | `` field A = `x` `` (E.TX0004, E.TX0004.b, E.TX0004.c, E.TX0004.d, E.TX0004.cat) |
| TX0005 | E | ControlCharacter: Control character U+<code> is not allowed in a pattern or string. | A control character other than tab (Unicode category Cc: U+0000 to U+001F and U+007F to U+009F) inside a literal. At the character. Lexical error: the line is dropped. The characters of a line are examined from left to right (§6.1.1), so a control character inside a literal that is never closed is reported here and not as TX0006. | `` field A `x<NUL>y` `` (E.TX0005, E.TX0005.b) |
| TX0006 | E | UnterminatedPattern: The pattern starting here is not closed by a backtick on the same line. | The end of the line is reached inside a pattern literal, and no other lexical error was met before. At the opening backtick. Lexical error: the line is dropped. | ``field A `x`` (E.TX0006) |
| TX0007 | E | UnterminatedString: The string starting here is not closed by a double quote on the same line. | Same, for a string. At the opening quote. Lexical error: the line is dropped. | ``field A `x` collect placeholder "None`` (E.TX0007) |
| TX0008 | E | InvalidStringEscape: Only \" and \\ may follow a backslash in a string. | Another backslash sequence in a string. At the backslash. Lexical error: the line is dropped. It is met before the end of the line, so it is reported even when the string is never closed. | ``field A `x` collect placeholder "a\nb"`` (E.TX0008, E.TX0008.b) |
| TX0009 | E | DuplicateHeader: The header '<header>' appears more than once. | A second header line (whatever its version); `<header>` is the first header line as written, that is `textextract` and its version token cut to 64 characters (or `textextract` alone when it has none), and `catalog 1` in a catalog. At its keyword. The line is dropped, and the version in force does not change. | A second `textextract` line. (E.TX0009, E.VERSION-16.a to E.VERSION-16.f, E.TX0009.cat) |
| TX0010 | E | ExpectedKeyword: A line must start with a keyword: <keywords>. | A line whose first token is a literal or a comma. `<keywords>` lists the directive keywords of the kind of text being read (templates: textextract, field, at-end, state, match, whatever the version of the header, so `example`, `input` and `expect` are not in the list; catalogs: catalog, entry). At that token. The line is dropped. | `` `x` `` on a line of its own. (E.TX0010, E.TX0010.v2) |
| TX0011 | E | UnknownKeyword: Unknown keyword '<word>'. | The first word of a line is not a directive keyword of the kind of text being read. At the word. The line is dropped. A template may add a suggestion (§6.1). | `` feild A `x` `` (E.TX0011) |
| TX0012 | E | UnexpectedToken: Unexpected '<text>'; the line should end here. | Extra tokens after a complete header, `at-end`, `state`, `fragment`, `example` or `input` directive that takes effect (a second header, a second `at-end`, a header with a bad version and a rejected state report their own diagnostic only), or, on a `field` line, a pattern, a string or a comma where an option is expected (a word that is not an option is TX0105). At the first extra token. **The directive itself takes effect**; on a `field` line the scan of options stops at the token. | `at-end emit extra`; `` field A `x` collect `y` ``; ``field A `x` collect, carry``. (E.TX0012.a, E.TX0012.b, E.TX0012.c, E.TX0012.d, E.TX0012.example, E.TX0012.input, E.VERSION-16.d) |
| TX0101 | E | FieldAfterState: Fields must be declared before the first state. | A `field` line after a `state` line (one that was not dropped for a lexical error; a rejected state line counts). At the keyword. The line is dropped. | `` field B `y` `` after `state S`. (E.TX0101) |
| TX0102 | E | MalformedField: Expected: field NAME PATTERN [options]. | `field` not followed by a name word and a pattern literal. At the keyword. The line is dropped. | `field A` (E.TX0102) |
| TX0103 | E | InvalidFieldName: '<name>' is not a valid field name: use letters, digits and underscores, do not start with a digit, at most <limit> characters. | The name breaks §2.3.4. At the name. The line is dropped (checked after TX0111, before TX0104). | `` field 1A `x` ``; a name of 65 characters. (E.TX0103, E.TX0103.b) |
| TX0104 | E | DuplicateField: Field '<name>' duplicates the field declared at line <first> (names are compared ignoring case). | Same name as an earlier accepted field, ignoring case. At the name. The line is dropped; the earlier declaration stands. | `` field ok `x` `` next to `` field OK `y` ``. (E.TX0104) |
| TX0105 | E | UnknownFieldOption: '<word>' is not a field option; the options are carry, backfill, collect, required, key and placeholder. | A word after the pattern that is not an option. At the word. The word is ignored; the field is accepted and the scan goes on. In a file of version 2 the message ends `..., key, placeholder and as.`, and in a file of version 3 `..., key, placeholder, as and default.`; `type` is an unknown option under every header. May add a suggestion (§6.1). | ``field A `x` filldown`` (E.TX0105, E.PIN-1, E.PIN-2, E.TX0105.v2) |
| TX0106 | E | DuplicateFieldOption: Option '<word>' is given twice. | An option repeated. At the second occurrence, which is ignored; so is the string right after a repeated `placeholder`, and a repeated `placeholder` without a string does not also report TX0107. An option given three times or more is reported at every occurrence after the first (`carry carry carry` gives two diagnostics, at the second and at the third `carry`). A repeated `as` is ignored together with the word right after it, as the string after a repeated `placeholder` is, and as the string after a repeated `default` is. | ``field A `x` carry carry`` (E.TX0106, E.TX0106.b, E.TX0106.as) |
| TX0107 | E | PlaceholderNeedsText: 'placeholder' must be followed by a double-quoted string. | `placeholder` with no string literal right after it. At `placeholder`. The option is ignored (it is not recorded, so TX0108 cannot also apply to it, and a later `placeholder` is not a repetition of it, TX0106). | ``field A `x` collect placeholder``; ``field A `x` collect placeholder placeholder "None"``. (E.TX0107, E.TX0107.b) |
| TX0108 | E | IncompatibleOptions: '<a>' cannot be combined with '<b>'. | Checked after the scan of the options, on the options that were recorded, in this order: `placeholder` without `collect` (the message is then `'placeholder' can only be used together with 'collect'.`, at `placeholder`); `backfill` with `collect`, `required`, `carry`, `key` (in that order); `key` with `collect`; `as` with `collect`; `default` with `collect`, `key`, `required` (in that order). One diagnostic per pair, at the option named first in the message (`<a>`); the field is accepted. | ``field A `x` backfill required``; ``field A `x` placeholder "None"`` (E.TX0108.a, E.TX0108.b, E.TX0108.c, E.TX0108.d) |
| TX0109 | E | NoFields: The template declares no fields. | No `field` line was accepted. Position 1:1. Reported by the checks after the last line (§6.1), so not after a fatal diagnostic. | A header and a state only. (E.TX0109) |
| TX0110 | E | TooManyFields: More than <limit> fields are declared. | A field that would be accepted beyond `MaxFields`. At its `field` keyword. **Fatal: reading stops.** | `MaxFields = 1` with two fields. (E.TX0110) |
| TX0111 | E | ReservedName: '<name>' is a reserved word and cannot be used as a name. | A field or state name equal to a word of §2.3.8. At the name. A field line is dropped; a state line is rejected (§6.1). | `` field emit `x` `` (E.TX0111) |
| TX0112 | W | UnusedField: Field '<name>' is never referenced by a rule; its value is always empty. For a field with a non-empty `default` the message ends `its value is always its default.` instead. | No accepted rule names the field in a reference found by the reference scan (§2.6). Rules dropped for a syntax or action error, and rules whose literal exceeds `MaxPatternChars`, are not scanned; every other rule is, so a rule that fails a later check (TX0301, TX0303, TX0304, TX0306, TX0307) still counts the references the scan found. A reference in an `expect` line (§2.5.5) is not a use, and neither is the option `as`. At the name. | `` field A `x` `` that no rule uses. (E.TX0112) |
| TX0113 | E | EmptyFieldPattern: A field pattern must not be empty. | A `field` line whose pattern literal is empty. At the pattern. The field is accepted (references to it resolve, but no rule that uses it is expanded). | ``` field A `` ``` (E.TX0113) |
| TX0114 | E | MalformedAtEnd: Expected: at-end emit  or  at-end discard. | `at-end` not followed by the word `emit` or `discard`. At the keyword. The line is dropped. | `at-end keep` (E.TX0114) |
| TX0115 | E | DuplicateAtEnd: at-end is already set at line <first>. | A second `at-end`. At the keyword. The second is ignored; the first stands. | `at-end emit` then `at-end discard`. (E.TX0115, E.TX0115.b) |
| TX0201 | E | MalformedState: Expected: state NAME. | `state` without a name word. At the keyword. The state is rejected: the line opens an invalid state (§6.1). | `state` (E.TX0201) |
| TX0202 | E | InvalidStateName: '<name>' is not a valid state name: use letters, digits and underscores, at most <limit> characters. | The name breaks §2.3.4. At the name. The state is rejected. | `state Bad-Name`; a name of 65 characters; a name that starts with a digit is valid. (E.TX0202, E.TX0202.b, E.NAMES-1) |
| TX0203 | E | DuplicateState: State '<name>' is already declared at line <first>. | Same state name as an earlier accepted state (case-sensitive). At the name. The state is rejected; the earlier one stands. | A second `state S`. (E.TX0203) |
| TX0204 | E | NoStates: The template declares no states. | No `state` line was accepted. Position 1:1. Reported by the checks after the last line. | A header and one field only. (E.TX0204) |
| TX0205 | E | TooManyStates: More than <limit> states are declared. | A state that would be accepted beyond `MaxStates`. At its `state` keyword. **Fatal: reading stops.** | `MaxStates = 1` with two states. (E.TX0205) |
| TX0206 | W | UnreachableState: State '<name>' is never the target of goto and is not the first state. | No accepted rule has a `goto` to the state and it is not the first accepted state. Any accepted rule counts, one of the state itself included: the warning checks declarations, it is not a reachability analysis. At the name in its `state` line. | `state Orphan` with one rule. (E.TX0206, E.TX0206.b) |
| TX0210 | E | RuleOutsideState: A match line must follow a state line. | A `match` line before any `state` line (in the sense of TX0101). At the keyword. The line is dropped. | A `match` line before `state S`. (E.TX0210) |
| TX0211 | E | MalformedRule: Expected: match PATTERN [then ACTION, ACTION, ...]. | `match` not followed by a pattern literal. At the keyword. The line is dropped. | `match` (E.TX0211) |
| TX0212 | E | ExpectedThen: Expected 'then' before the actions. | A token other than `then` after the pattern. At that token. The line is dropped. | ``match `{{OK}}` emit`` (E.TX0212) |
| TX0213 | E | UnknownAction: Unknown action '<word>'; actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort. | A word in the action list that is not an action (also a word that follows a complete action without a comma: `then emit foo` is TX0213 at `foo`), a literal where an action is expected (`<word>` is then the literal as written), or `then` with nothing after it (`<word>` is empty). At that token, or at `then`. The line is dropped. | ``match `{{OK}}` then record`` (E.TX0213.a, E.TX0213.b, E.TX0213.c) |
| TX0214 | E | MissingGotoTarget: goto must be followed by a state name. | `goto` not followed by a word. At `goto`. The line is dropped. | ``match `{{OK}}` then goto`` (E.TX0214) |
| TX0215 | E | MalformedActionList: Actions are separated by single commas and the list must not end with a comma. | Two actions without a comma between them (at the second one; a word that is an action name, or a literal after a complete action), a comma where an action is expected (leading or doubled: at that comma), or a trailing comma (at the comma). The line is dropped. | ``match `{{OK}}` then emit,`` (E.TX0215.a, E.TX0215.b, E.TX0215.c) |
| TX0216 | E | ConflictingActions: '<a>' conflicts with '<b>': a rule has at most one record action (emit, reset, reset-all) and at most one flow action (fall-through, goto, stop, finish, abort). | Two record actions, or two flow actions (record actions are examined first; one diagnostic per rule). At the later action word (`<a>`; `<b>` is the earlier one). The line is dropped. | ``match `{{OK}}` then emit, reset`` (E.TX0216) |
| TX0217 | E | AbortCombined: abort cannot be combined with other actions. | `abort` together with any other action (checked before TX0216). At the `match` keyword. The line is dropped. | ``match `{{OK}}` then emit, abort`` (E.TX0217) |
| TX0218 | E | TooManyRules: More than <limit> rules are declared. | A rule that would be accepted beyond `MaxRules` in all (checked before TX0219). At its `match` keyword. **Fatal: reading stops.** | `MaxRules = 1` with two rules. (E.TX0218) |
| TX0219 | E | TooManyRulesInState: State '<name>' has more than <limit> rules. | A rule that would be accepted beyond `MaxRulesPerState` in one state (an invalid state included). At its `match` keyword. **Fatal: reading stops.** | `MaxRulesPerState = 1` with two rules in a state. (E.TX0219) |
| TX0220 | E | UnknownState: State '<name>' is not declared. | A `goto` target that is not an accepted state (case-sensitive; a rejected state does not count). May add a suggestion (§6.1). At the target name. The rule stays accepted. The check is independent of the checks of the rule's pattern: a rule can report both. | ``match `{{OK}}` then goto Nowhere`` (E.TX0220, E.TX0220.b) |
| TX0301 | E | InvalidPattern: The pattern cannot be compiled (<reason>). | The literal of a rule does not compile on its own once every reference is replaced by an empty non-capturing group `(?:)` (this catches unbalanced parentheses and every other syntax error), or the final expanded regular expression does not compile, or does not define exactly the groups of the referenced fields besides the whole match (a reference that a regular-expression comment, `(?#...)`, or an inline `(?x)` comment swallows defines none). `<reason>` is the platform's description; tests must not assert it. At the opening backtick. | `` match `{{OK}}(` ``; `` match `a)\|(b` `` (E.TX0301.a, E.TX0301.b, E.TX0301.c) |
| TX0302 | E | PatternTooLong: The pattern has <length> characters; the limit is <limit>. | A rule, field or fragment literal whose decoded text (a doubled backtick counts one) is longer than `MaxPatternChars`. At the opening backtick. The rule or field is accepted but is neither scanned nor compiled, so its references are not counted (TX0112). | `MaxPatternChars = 5` with the 6-character rule literal `{{OK}}`; with a 6-character field pattern. (E.TX0302, E.TX0302.b) |
| TX0303 | E | ExpandedPatternTooLong: The pattern has <length> characters after field patterns are inserted; the limit is <limit>. In a file of version 3: ... after fragments and field patterns are inserted ... | The expanded text (the literal with each field reference replaced by `(?<NAME>BODY)` and each fragment reference by `(?:BODY)`, without the anchor wrapper) is longer than `MaxExpandedPatternChars`. Checked for every rule, every fragment and every field pattern that references a fragment, before any string is built (§2.7). At the opening backtick. | `MaxExpandedPatternChars = 3` (E.TX0303) |
| TX0304 | E | ForeignCapture: The pattern defines a capture group named '<name>'; only {{NAME}} references may capture. | The stand-alone form of a rule literal (references replaced by `(?:)`) or a field pattern defines a group other than the whole match: a group written `(?<name>...)`, `(?'name'...)` or `(?<1>...)`, whatever its name (so even `(?<OK>...)` next to `{{OK}}` is rejected). At the opening backtick. | `` match `(?<extra>y){{OK}}` ``; `` match `(?<OK>y){{OK}}` `` (E.TX0304.a, E.TX0304.b) |
| TX0305 | E | MalformedReference: '{{' must start a reference of the form {{NAME}}; write \{ for a literal brace. In a file of version 3 the message names `{{NAME}} or {{@NAME}}`. | `{{` outside a character class and not escaped, but not a well-formed reference: `NAME` must be a run of letters, digits and underscores that does not start with a digit, of any length (so `{{1A}}`, `{{ x }}` and `{{}}` are malformed, while a 70-character name is well-formed, hence TX0306). At the opening backtick. The scan goes on (§2.6); only the first reference problem of a rule is reported. | `` match `{{OK}} {{ 1 }}` ``; `{{1A}}`. (E.TX0305, E.TX0305.b) |
| TX0306 | E | UnknownFieldReference: Field '<name>' is not declared. | May add a suggestion (§6.1). A reference whose name is not exactly (ordinal, case-sensitive) the name of an accepted field; a well-formed name that no field can have, such as one longer than `MaxNameChars`, is reported the same way (the name in the message is cut to 64 characters). At the opening backtick. | `` match `{{OK}} {{MISSING}}` ``; `{{ok}}` for a field declared `OK`. (E.TX0306.a, E.TX0306.b, E.TX0306.c) |
| TX0307 | E | DuplicateReference: Field '<name>' is referenced twice in one pattern. | The same field twice in one rule. At the opening backtick. | `` match `{{OK}} {{OK}}` `` (E.TX0307) |
| TX0308 | E | ReferenceInFieldPattern: A field pattern cannot reference other fields. | A field reference in a field pattern, and in versions 1 and 2 a stray `{{` outside a class as well (in version 3 it is TX0305, and a fragment reference is allowed). At the field's opening backtick. Rules that use the field are scanned but not expanded. | `` field B `{{OK}}` `` (E.TX0308) |
| TX0309 | E | InvalidFieldPattern: The field pattern cannot be compiled (<reason>). | A field pattern that does not compile on its own. At the opening backtick. Rules that use the field are scanned but not expanded (no TX0301 follows). | `` field B `(x` `` (E.TX0309) |
| TX0310 | I | BacktrackingRule: This rule runs on the backtracking engine because its pattern uses a construct the non-backtracking engine does not support. | The expanded pattern (field patterns included) contains a construct that the non-backtracking engine does not support: look-ahead, look-behind, an atomic group, a conditional group or `\G` (a back-reference cannot occur, §4.3). Found by scanning the pattern when the template is read, not by building the screen (§4.3); the scan does not recognise regular-expression comments. At the opening backtick. | `` match `{{OK}}(?=\s)` ``; a look-ahead written inside a comment group. (E.TX0310, E.TX0310.b) |
| TX0311 | E | ScreenlessRuleRejected: This rule has no screen and screens are required: <reason>. | Only with `TemplateOptions.RequireScreens` (§8.4). A rule without a screen (§4.3). `<reason>` is "its pattern uses a construct the non-backtracking engine does not support" (TX0310 is reported beside it) or "the platform refuses to build one for its pattern". At the rule's opening backtick. | `` match `{{OK}}(?=\s)` `` with the option. |
| TX0312 | E | BacktrackingRiskRejected: This rule is rejected because its pattern may backtrack catastrophically: <reason>. | Only with `TemplateOptions.RejectBacktrackingRisk` (§8.4). `<reason>` is one of the two reasons of TX0604 (§6.6) or "the check cannot rule it out, because the pattern has a construct or a size that the check does not examine". At the rule's opening backtick. | `` match `(\w+\s?)*$` `` with the option. |
| TX0401 | E | UnknownFieldType: '<word>' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes. In a file of version 3: ... duration, bytes, decimal, cidr4 and cidr6. | The word after `as` is not the lower-case name of a type of the version. At that word. The word is consumed, even when it is an option word. The option is ignored (it is not recorded); the field is accepted. Versions 2 and 3 only. May add a suggestion (§6.1). | ``field N `\d+` as integer``; ``field N `\d+` as carry``; ``field N `\d+` as INT``. (E.TX0401.a, E.TX0401.b, E.TX0401.c, E.TX0401.d, E.TX0108.e) |
| TX0402 | E | TypeNeedsName: 'as' must be followed by a type name. | `as` with no word after it (the end of the line, or a pattern, a string or a comma). At `as`. The option is ignored; the field is accepted; a pattern, a string or a comma that follows is also TX0012. Versions 2 and 3 only. | ``field N `\d+` as``; ``field N `\d+` as `x` ``; ``field N `\d+` as "int"``. (E.TX0402.a, E.TX0402.b, E.TX0402.c) |
| TX0501 | E | MalformedExample: Expected: example "NAME". | `example` not followed by a string. At the keyword. The line opens an *invalid example*: its `input` and `expect` lines are read and checked like any others, and nothing of it is recorded, so no TX0503 follows. Extra tokens after a complete `example "NAME"` are TX0012 and the example takes effect. Versions 2 and 3 only. | `example` alone; ``example `e` ``. (E.TX0501.a, E.TX0501.b, E.TX0012.example) |
| TX0503 | E | ClauseOutsideExample: An input or expect line must follow an example line. | `input` or `expect` before any `example` line. At the keyword. The line is dropped. Versions 2 and 3 only. | An `input` line right after the rule. (E.TX0503.a, E.TX0503.b) |
| TX0504 | E | MalformedInput: Expected: input `TEXT`. | `input` not followed by a pattern literal. At the keyword. The line is dropped; the example stays open. Extra tokens after the literal are TX0012. Versions 2 and 3 only. | ``  input y``. (E.TX0504.a, E.TX0504.b) |
| TX0505 | E | MalformedExpectation: Expected: expect NAME VALUE[, NAME VALUE ...]; a VALUE is an integer, true, false or a "string". | An `expect` line with no cell, a cell that is not a field-name word followed by a value, or a value that is a bare word which is neither an integer (an optional `-` and digits) nor `true` or `false` (§2.5.5). At the keyword. The line is dropped. Versions 2 and 3 only. | ``  expect OK``; ``  expect OK up``. (E.TX0505.a to E.TX0505.e) |
| TX0506 | E | MalformedCellList: Cells are separated by single commas, and the line must not start or end with a comma. | In an `expect` line, two cells without a comma between them (a token that is not a comma after a complete cell: at that token), a comma where a cell is expected (leading or doubled: at that comma), or a trailing comma (at the comma). The line is dropped. Versions 2 and 3 only. | ``  expect OK "y" OK "z"``; ``  expect OK "y",``. (E.TX0506.a to E.TX0506.e) |
| TX0507 | E | UnknownExampleField: Field '<name>' is not declared. | A name in an `expect` line that is not exactly (ordinal, case-sensitive) the name of an accepted field. At the name. Found by the checks after the last line. Versions 2 and 3 only. | ``  expect NOPE "y"``. (E.TX0507.a, E.TX0507.b) |
| TX0508 | E | DuplicateExampleCell: Field '<name>' is given twice in one expect line; only a list field takes several items. | A scalar field named twice in one `expect` line. At the second name. Found by the checks after the last line. Versions 2 and 3 only. | ``  expect OK "y", OK "z"``. (E.TX0508) |
| TX0509 | E | InvalidExampleValue: The text for field '<name>' is not a valid <type>. | The value written for a typed field does not match its type (§5.1); `<type>` is the type word of the field, in lower case (`int`). The empty string is always valid (§2.5.5). At the value. Found by the checks after the last line. Versions 2 and 3 only. | `N "abc"` for a field of type `int`; `N true`. (E.TX0509.a to E.TX0509.c) |
| TX0510 | E | DirectiveAfterExamples: A <keyword> line cannot follow an example. | A `field`, `state` or `match` line after an `example` line; `<keyword>` is that word. At the keyword. The line is dropped; this is checked before the other checks of the directive. Versions 2 and 3 only. | A `field` line after the example. (E.TX0510.a, E.TX0510.b, E.TX0510.c) |

The number **TX0502 is intentionally unassigned**: example names need not be unique, so a repeated name is no error.

The diagnostics of the fragments and the defaults of version 3. All are errors except TX0710, a warning:

| Code | Name: message | Cause and position | Example |
|---|---|---|---|
| TX0701 | MalformedFragment: A fragment line must be: fragment NAME `pattern`. | `fragment` not followed by a name word and a pattern literal. At the keyword. | `fragment w` |
| TX0702 | FragmentAfterState: Fragments must be declared before the first state. | A `fragment` line after a `state` line. At the keyword. | |
| TX0703 | InvalidFragmentName: '<name>' is not a valid fragment name: use letters, digits and underscores, do not start with a digit, at most <limit> characters. | The name breaks the rule of field names (`MaxNameChars`). At the name. | ``fragment 1w `x` `` |
| TX0704 | DuplicateFragment: Fragment '<name>' duplicates the fragment declared at line <first> (names are compared ignoring case). | At the name. | |
| TX0705 | EmptyFragmentPattern: A fragment pattern must not be empty. | At the literal. | |
| TX0706 | InvalidFragmentPattern: The fragment cannot be compiled (<reason>). | The fragment does not compile on its own or inside a group. At the literal. | ``fragment w `(` `` |
| TX0707 | FieldReferenceInFragment: A fragment cannot reference fields. | At the literal. | ``fragment w `{{OK}}` `` |
| TX0708 | UnknownFragment: Fragment '<name>' is not declared on an earlier line. | A `{{@NAME}}` in a fragment, field or rule pattern whose fragment is not declared on an earlier line. At the literal. May add a suggestion (§6.1). | `{{@nope}}` |
| TX0710 | UnusedFragment (warning): Fragment '<name>' is never referenced. | At the name. | |
| TX0711 | DefaultNeedsText: 'default' must be followed by a double-quoted string. | At `default`. The option is ignored. | ``field A `x` default`` |
| TX0712 | InvalidDefaultValue: The default of field '<name>' is not a valid <type>. | A non-empty `default` of a typed field that is not valid in the spellings of version 3. At the string. | ``field N `\d+` as int default "x"`` |

The number **TX0709 is intentionally unassigned**.

A rule never produces two of the reference or compile problems (TX0305, TX0306, TX0307, TX0708, TX0303, TX0301, TX0304): the
first check that fails ends the examination of that rule's pattern, in the order of pass 2. Its `goto` check (TX0220) is separate.

### 6.3 Run-time and example-check diagnostics (TX1001 to TX1112)

Produced by `Extract` (TX1001 to TX1102) and by `CheckExamples` (TX1110 to TX1112). Cancellation is an exception, not a diagnostic.

| Code | Sev. | Name: message | Cause, position and effect | Example |
|---|---|---|---|---|
| TX1001 | E | Aborted: Extraction aborted by the rule at template line <ruleLine> in state '<state>'<text>: input line <line> is '<excerpt>'. | An `abort` rule fired. `<text>` is empty (no string, or an empty one), or ` (<message>)` with the rule's string. Template text is cut to 64 characters followed by `...`; `<excerpt>` is the line cut the same way; every control character, tab included, is shown as `?` in both. `Line` = the input line. | ``match `.` then abort "unexpected text"`` on the line `oops` (D.17). (E.TX1001.a, E.TX1001.b, E.TX1001.c) |
| TX1002 | E | InputTooLarge: The input exceeds <limit> characters. | The text is longer than `MaxInputChars`. For a string or span the check precedes the first line: `Line` = 0. For a `TextReader` the characters counted (each line counts its length plus one) exceed the limit: `Line` = the line that is over what is left, which is not examined (§7.3). A template set of several templates over a `TextReader` reads and counts in the same way before any template runs (§3.11). | `MaxInputChars = 10` with a 20-character input; a 10-character input without final newline, as a string and as a reader. (E.TX1002.a, E.TX1002.b, E.TX1002.c, E.TX1002.d) |
| TX1003 | E | LineTooLong: Input line <line> has <length> characters; the limit is <limit>. For a reader: Input line <line> has more than <limit> characters; the limit is <limit>. | A line is longer than `MaxLineChars`. `Line` = that line, which is not counted in `LinesRead`. A string or a span reports the length of the line; a reader stops as soon as the line is over the limit and does not know the length. | `MaxLineChars = 5` with the line `abcdefgh`. (E.TX1003) |
| TX1004 | E | TooManyRecords: More than <limit> records were produced. | An `emit` would add record number `MaxRecords` + 1. `Line` = the input line (0 for the `emit` of the end-of-input handling). | `MaxRecords = 1` with two emitting lines (D.18). (E.TX1004.a, E.TX1004.b) |
| TX1005 | E | MatchTimeout: Matching input line <line> against the rule at template line <ruleLine> exceeded <timeout> ms. | A regex match exceeded the template's `MatchTimeout`. `Line` = the input line. `<timeout>` is the timeout in milliseconds, written with the invariant culture as a number without exponent or trailing zeros (`250`, `2000`, `0.5`). | A look-ahead rule with a nested quantifier (a rule with no screen) and a line it cannot match. (E.TX1005) |
| TX1010 | W | NoRuleMatched: <lines> lines were read but no rule matched any of them. | `LinesRead > 0` and `RuleMatches == 0` at the end of a *successful* extraction. `Line` = 0. Usually means the wrong template for this output. A run whose rules matched blank lines only has no TX1010, although `MatchedNonBlankLine` is false (§12.3). | A template for `show version` applied to unrelated text. (E.TX1010) |
| TX1101 | W | InvalidTypedValue: Field '<name>' has <count> values that are not a valid <type>; they stay texts, the first in record <record>. | When the result is built, a typed field has cells whose non-empty text is not valid for its type (§5.2). At most one per typed field per successful run, in field order, before TX1010. `<count>` counts the cells of the result (a back-filled cell counts in each row that holds it), `<record>` is the 1-based number of the first record that holds one, and `<type>` is the type word of the field, in lower case (`int`). `Line` and `Column` are 0 (no input line applies). No text is shown. In a template set each template reports its own fields, with its name in `Source` (§3.11). | The template of vector D.33; a set, D.43. |
| TX1102 | E | TypedValueRejected: Record <record> holds a value that is not a valid <type> for field '<name>'. | Strict mode (`ExtractOptions.StrictTypes`) and the first cell, in record order and then in field order, whose non-empty text is not valid for the type of its field. `<type>` is as for TX1101. The extraction fails (§3.10): `Succeeded` is false, `Records` is empty. `Line` and `Column` are 0. No text is shown. In a template set the failing template is named in `Source` and fails the set (§3.11). | The template of vector D.33 with `StrictTypes`. (D.34); a set, D.43. |
| TX1110 | W | ExampleRecordCount: Example '<name>' expects <expected> records and the input gives <actual>. | `CheckExamples`: the example's input gave a different number of records than its `expect` lines. `Line` and `Column` are those of the `example` keyword in the template. | D.40 |
| TX1111 | W | ExampleCellDiffers: Example '<name>': record <n>, field '<field>' expects <expected> and the input gives <actual>. | `CheckExamples`: the number of records is right and the first cell that differs, in record order and then in field order, is reported; a value is shown as follows: a typed value as its canonical text (`1500`), any other scalar as its text in double quotes (`"up"`; `""` for the empty text), a list as its items, each in double quotes, separated by `, ` inside square brackets (`["a", "b"]`). The text of a value is cut to 64 characters, followed by `...` when longer, and the characters of category Cc are replaced by `?`; a double quote or a backslash inside a text is not escaped. Position as TX1110. | D.40 |
| TX1112 | W | ExampleRunFailed: Example '<name>': the extraction failed with <code>. | `CheckExamples`: the extraction of the example's input failed (a limit, a timeout, `abort`, or strict mode); `<code>` is the code of the error diagnostic of that extraction. Position as TX1110. | D.40 |

The template line of the failing rule of TX1001 and TX1005 is also `ExtractResult.FailureRuleLine` (§3.10), so a consumer does
not have to read a message.

On failure `Succeeded` is false, `Records` is empty and exactly one of TX1001 to TX1005 and TX1102 is the (last) error diagnostic. `CheckExamples` (§8.5) is not an extraction: its result is the list of the diagnostics TX1110 to TX1112, one at most per example, in the order of the examples in the template, and an empty list means that every example passed. They are warnings, not errors: an example that fails does not make the template invalid, and the list is not the result of an operation that failed.

### 6.4 Template-set, catalog and library diagnostics (TX2001 to TX2016)

Produced by `TemplateSet.Create`, `TemplateCatalog.Parse` and `TemplateLibrary`. Catalog text is read as §6.1.2 says, so
the reader's codes TX0001 (size, with `MaxCatalogChars`), TX0004 to TX0007, TX0009 (a second `catalog` line), TX0010 to
TX0012 and TX0302 (a pattern over `MaxPatternChars`) are reused; their messages are worded to fit both kinds of text.
A template name is a word, so a character outside letters, digits, `_`, `-` and `.` in a name is the lexical error TX0004;
a name has at most 128 characters (TX2012). The number **TX2017 is intentionally unassigned**, like TX3001 and TX3027.

Set diagnostics have position 0:0 and name the template in `Source` (null when the set was created without names, §8.6); a
library lookup reports the entry's line and `GetTemplate` reports 0:0 (§8.7).

**Template sets** (`TemplateSet.Create`):

| Code | Sev. | Name: message | Cause, position and effect | Example |
|---|---|---|---|---|
| TX2001 | E | EmptySet: A template set needs at least one template. | `TemplateSet.Create` with no templates. Position 0:0. | `Create("x", [])` (E.TX2001) |
| TX2002 | E | SetMissingKey: Template '<name>' declares no key field, but sets of several templates join their rows on key fields. | A set of two or more templates in which a template has no `key` field, the first one included. Position 0:0; `Source` = the template, null in a set created without names, where `<name>` is the position of the template written `#1`, `#2`, ... (counted from 1). | Two templates, the second without `key`; a first template without key. (E.TX2002, E.TX2002.b, E.TX2002.c, E.TX2002.d, E.TX2002.e) |
| TX2003 | E | SetKeyMismatch: Template '<name>' has key fields (<keys>) that differ from those of '<first>' (<firstKeys>). | The key field names of a later template, compared as a set ignoring case, differ from those of the first template (templates without keys are TX2002 and are not compared; when the first template has no key at all, no template is compared). Position 0:0; `Source` = the later template; the lists are in declaration order, separated by `, `. | Keys `ID` and `ID, SLOT`. (E.TX2003) |
| TX2004 | W | SetDuplicateColumn: Field '<name>' of template '<template>' is hidden by the field of the same name in an earlier template. | A later template repeats a non-key field name (ignoring case). Its values are ignored. Reported only for a set that passed the validation of §3.11 step 1. Position 0:0; `Source` = the later template (`<template>` as for TX2002). | Both templates declare `STATUS`. (E.TX2004) |

**Catalogs** (`TemplateCatalog.Parse`; the codes TX0001, TX0004 to TX0012 and TX0302 apply as well):

| Code | Sev. | Name: message | Cause, position and effect | Example |
|---|---|---|---|---|
| TX2010 | E | CatalogMissingHeader: The first directive must be 'catalog 1'. | Same rule as TX0002, for a catalog: the first directive is not the header, or there is none (then at 1:1). | `entry ...` first. (E.TX2010.a, E.TX2010.b) |
| TX2011 | E | CatalogUnsupportedVersion: Catalog format version '<version>' is not supported; this engine reads version 1. | Same rule as TX0003, for a catalog (§2.8). | `catalog 2` (E.TX2011) |
| TX2012 | E | MalformedEntry: Expected: entry PLATFORM-PATTERN COMMAND-PATTERN uses TEMPLATE[, TEMPLATE ...]. | An `entry` line that does not follow the grammar of §8.7: missing patterns or `uses`, no name, a name that is not a valid template name (§8.7), a missing or trailing comma, more than 16 names, or a name longer than 128 characters. A token after the last name (``entry `a` `b` uses t u``) is such a deviation too, not TX0012. At the keyword. The line is dropped. | `` entry `a` `b` `` (E.TX2012.a, E.TX2012.b, E.TX2012.c, E.TX2012.d) |
| TX2013 | E | InvalidEntryPattern: The <which> pattern cannot be compiled (<reason>). | A platform or command pattern that does not compile on its own (§8.7). `<which>` is `platform` or `command`. A pattern that defines named groups is valid. At that pattern's opening backtick; each bad pattern is reported. The entry is dropped. | ``entry `(` `show` uses t`` (E.TX2013) |
| TX2016 | E | TooManyEntries: More than <limit> entries are declared. | An entry that would be accepted beyond `MaxEntries`. At its `entry` keyword. **Fatal: reading stops.** | `MaxEntries = 1` with two entries. (E.TX2016) |

**Library** (`TemplateLibrary`):

| Code | Sev. | Name: message | Cause, position and effect | Example |
|---|---|---|---|---|
| TX2014 | E | UnknownTemplate: Template '<name>' was not found by the template source. | The library's source returned `null` for a name used by the matched entry, or the name is outside the template-name syntax of §8.7 or longer than 128 characters (the source is then not called). For a lookup `Line` = the entry's line in the catalog, `Column` = 0; for `GetTemplate` (§8.7) the position is 0:0. `Source` = the name (the empty text for the empty name). | An entry that uses a name the source lacks; `GetTemplate` of such a name and of names outside the syntax. (E.TX2014, E.LIBRARY-3) |
| TX2015 | E | TemplateFailed: Template '<name>' has errors; see the diagnostics with that source. | A template used by the matched entry did not parse. `Line` = the entry's line, `Column` = 0; `Source` = the name. The template's own diagnostics follow, each with `Source` = the name. | A source that returns a template with errors. (E.TX2015) |

**Diagnostics of a lookup** (`LibraryLookup.Diagnostics`) are produced per template name of the entry, in the order written:
TX2014 for a name the source lacks; TX2015 followed by the template's own diagnostics for a template that does not parse; for
a template that parsed, its own warnings and infos (TX0112, TX0206, TX0310, ...). Each carries `Source` = the name. When every
template parsed, the diagnostics of the set (TX2002 to TX2004) follow. A successful lookup can therefore carry diagnostics;
callers that only care about failure test `Succeeded`.

`TemplateLibrary.GetTemplate` (§8.7) returns the diagnostics of one template and no diagnostic of a lookup: for a name that the
source lacks, or that is outside the template-name syntax, TX2014 at 0:0; for a template that does not parse, its own
diagnostics (TX2015 belongs to a lookup); for one that parses, its warnings and infos. Each carries `Source` = the name.

### 6.5 Importer diagnostics (TX3002 to TX3106)

Produced by the importer of the converter application ([converter §3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#3-the-importer)). The engine and the `GoldBull.TextExtract` package neither
produce nor define these codes: `DiagnosticCodes` has no constant for them and `DiagnosticCodes.GetName` returns `null`
for them (§8.2). They are listed here so that the numbers of all `TX` codes are in one catalogue. Positions refer to the
legacy source; **`Column` is always 1**. Messages follow the templates
below as §6.1 says. Text that a message quotes from the legacy source (a name, a word, an action, the hostname value) is cut
to 64 characters, like any text from the template author. The `<construct>` of TX3029 and TX3106 is a short English
description of the construct ([converter §3.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#34-regular-expression-translation)) in words the importer chooses, like the `<reason>` of the reader: a test asserts the
text around it and not the description. A legacy text longer than the size limit of the importer's options is rejected up
front with the reader's TX0001 (at 1:1), and nothing else is examined. After conversion, when no error was found, the
importer parses its own output with the engine's template (or catalog) reader and appends that reader's diagnostics
unchanged: their line and column refer to the produced text (the reader's TX0001 for a produced text over the size limit
included, [converter §3.8](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#38-verification-and-determinism)). This is how, for example, an unknown `goto` target (TX0220) or an unused field (TX0112) surfaces. The
numbers TX3001 and TX3027 are intentionally unassigned. The importer's recovery model, which decides what is reported after
a first error, is in [converter §3.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#36-recovery-model-and-diagnostics-contract).

| Code | Sev. | Name: message | Cause, position and effect | Example |
|---|---|---|---|---|
| TX3002 | E | ValueAfterState: Value lines must come before the first state. | A `Value` line after a state header (checked first: nothing else is reported for the line). The line is dropped; it leaves the block and the separation as they were, like a comment ([converter §3.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)). | A `Value` line after a state. (E.TX3002, E.TX3002.b) |
| TX3003 | E | MalformedValue: Expected: Value [options] NAME (regex). | No word starting with `(`, or not one or two words before it (a name stuck to the `(`, a missing name, three words). The line is dropped; the name is not remembered. | `Value A` (E.TX3003.a, E.TX3003.b, E.TX3003.c) |
| TX3004 | E | UnknownValueOption: Unknown value option '<word>'; options are Filldown, Fillup, Key, List and Required, separated by commas without spaces. | An option word not in the set, including an empty one (`Required,,Key`, a trailing comma). Unknown options are examined before repeated ones, wherever they stand in the list. The line is dropped; the name is remembered as rejected. | `Value Bogus A (\S+)`; `Value Key,Key,Bogus A (\S+)` (E.TX3004, E.TX3004.b) |
| TX3005 | E | DuplicateValueOption: Option '<word>' is given twice. | The same option twice. The line is dropped; the name is remembered as rejected. | `Value Key,Key A (\S+)` (E.TX3005) |
| TX3006 | E | InvalidValueRegex: The value regex must start with a plain capturing group and end with ')', and that group must be balanced. | The text after the name does not end with `)`, or its first group is unbalanced, or the character after its `(` is `?` (a non-capturing group or a look-around is not a value). The line is dropped; the name is remembered as rejected. | `Value A (\S+` (E.TX3006.a, E.TX3006.b) |
| TX3007 | E | DuplicateValue: Value '<name>' is declared twice (names are compared ignoring case). | Two values with the same name, ignoring case (the engine's field names are unique ignoring case). The second is dropped. The name rules are checked first: a second name that is also invalid is TX3008 (E.TX3008.c). | `Value A (...)` and `Value a (...)` (E.TX3007) |
| TX3008 | E | InvalidValueName: '<name>' cannot be used as a field name in a TextExtract template. | The name is not a valid field name (§2.3.4), is longer than 64 characters or is a reserved word. The line is dropped; the name is remembered as rejected. | `Value 1A (\S+)`; a name of 65 characters; `Value key` after `Value KEY` (reserved, so not TX3007). (E.TX3008, E.TX3008.b, E.TX3008.c) |
| TX3010 | E | StateHeaderWithoutBlankLine: A state header must be separated from the previous state by a blank line. | A column-1 state header that follows a header or a rule line of the previous state with no blank line in between (comment lines in between do not count as blank; the Value lines are not a state, so a header that directly follows them is fine, E.TX3010.e; a Value line in between, and a rule line outside every block, TX3020, change nothing: [converter §3.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)). The header is read as a header anyway, and what its name makes of it (an invalid state, [converter §3.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#36-recovery-model-and-diagnostics-contract)) is kept; but the line yields this one error, so TX3011 and TX3012 are not reported for it. | `Other` right after a rule line. (E.TX3010, E.TX3010.b, E.TX3010.c, E.TX3010.d, E.TX3010.e) |
| TX3011 | E | InvalidStateHeader: '<name>' is not a valid state name. | The header line (trailing blanks removed) is not a name of letters, digits and underscores, is longer than 64 characters, or is a reserved word of the engine. The header opens an invalid state: the rules under it are read and checked but not written. | `Not A Name`; a name of 65 characters. (E.TX3011, E.TX3011.b, E.TX3011.c) |
| TX3012 | E | DuplicateStateHeader: State '<name>' is declared twice. | Two headers with one name (case-sensitive; `EOF` and `End` are names like the others, so a repeated `EOF` or `End` header is TX3012 too). The second opens an invalid state, whose rules are checked like those of any other and are not TX3013. | Two `Start` headers; two `EOF` headers. (E.TX3012, E.TX3012.b) |
| TX3013 | E | ReservedStateWithRules: The state '<name>' is reserved and cannot contain rules. | A rule under an `EOF` or `End` header that opened the reserved block, which is the first header of its name (a repeated one is TX3012, [converter §3.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#36-recovery-model-and-diagnostics-contract)); checked right after TX3020, before anything else on the rule line. The rule is dropped. | `EOF` followed by a rule. (E.TX3013, E.TX3013.b) |
| TX3014 | E | MissingStartState: The template has no 'Start' state. | No header line is named `Start` (every header line counts by its name, whatever it was reported for, [converter §3.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)). Position 1:1. | A template whose first state is `Begin`. (E.TX3014) |
| TX3015 | E | StartNotFirst: 'Start' must be the first state of the template. | `Start` exists but is not the first header line of the template (a header named `EOF` or `End`, or one rejected for another reason, counts as a header). At the line of the first `Start` header. | `Other` declared before `Start`. (E.TX3015) |
| TX3016 | E | NoValues: The template declares no Value lines. | The text has no line of the Value kind ([converter §3.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)) at all. A `Value` line counts whether it was accepted or rejected: when Value lines exist and each was rejected, each reports its own code and TX3016 is not added ([converter §3.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#36-recovery-model-and-diagnostics-contract); E.TX3003.c, E.TX3004, E.TX3016.b). Position 1:1. | A file with only states; an empty text. (E.TX3016, E.TX3016.b) |
| TX3020 | E | RuleOutsideBlock: A rule line must follow a state header (or another rule) without a blank line in between. | An indented line before any state header or after a blank line (every such line is reported; the first check of a rule line). The line is dropped. | A blank line between two rules. (E.TX3020, E.TX3020.b) |
| TX3021 | E | MalformedRuleLine: A rule line must start with '^' after its indentation. | An indented line that does not start with `^`. The line is dropped. | `  a ${A}` (E.TX3021) |
| TX3022 | E | MalformedArrow: A '->' preceded by whitespace must be followed by whitespace or the end of the line. | ` ->Record`. The line is dropped. | `^a ${A} ->Record` (E.TX3022) |
| TX3023 | E | AmbiguousArrow: The rule has several '->' preceded by whitespace; the action cannot be told apart from the pattern. | Two or more whitespace-preceded arrows. The line is dropped. | `^a ${A} -> Next -> Record` (E.TX3023) |
| TX3024 | E | MalformedAction: Cannot read the action '<text>'. | Text after the arrow that is not a valid action ([converter §3.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)). The word `Error` is the abort keyword only as the first word of the action; anywhere else it is not a state name, so an `Error` with a record operation (`Record Error`, `Error.Record`) is such a text, while `Error Record` is an `abort` with the message `Record`. The line is dropped. | `-> Recrod now`; `-> Record Error` (E.TX3024) |
| TX3025 | E | UnsupportedDollar: A '$' must be followed by '$' or by '{NAME}', and a reference must not follow a backslash. | `$NAME`, a lone `$`, an unclosed `${`, or a `${NAME}` directly after a backslash. The line is dropped. | `^a $A`; `^a \${A}` (E.TX3025.a, E.TX3025.b) |
| TX3026 | E | UndeclaredValue: Value '<name>' is not declared. | `${NAME}` with no accepted Value of exactly that name (case-sensitive; `NAME` is whatever stands between `${` and the next `}`, so `${}` and `${ A }` are reported too). A name that was rejected earlier is not reported again. The line is dropped. | `^a ${B}` (E.TX3026.a, E.TX3026.b) |
| TX3028 | E | ContinueWithState: Continue cannot be combined with a new state. | `Continue` plus a state. The line is dropped. | `-> Continue Other` (E.TX3028) |
| TX3029 | E | UntranslatablePattern: The pattern uses <construct>, which is not translated. | A construct of the untranslatable list of [converter §3.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#34-regular-expression-translation) in a value body or suffix (reported at the Value line) or in a rule pattern; in a rule pattern the list also holds a field reference `${NAME}` inside a character class (a value body has no references). The line is dropped. | `^a ${A}(?P<x>b)`; `^[${A}]` (E.TX3029.a, E.TX3029.b, E.TX3029.c) |
| TX3050 | W | ArrowKeptAsPattern: '->' without whitespace before it stays part of the pattern; the rule has no action. | A rule line that has no arrow (no `->` preceded by a blank) but holds a `->` that is directly preceded by a non-blank character and followed by one or more blanks and then a word ([converter §3.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)): the `->` is pattern text and the rule runs with no action (and never matches real output). One warning per rule line, however many such `->` it holds; it is kept whatever else the line reports after the arrow check ([converter §3.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)), and the sorted result ([converter §3.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#36-recovery-model-and-diagnostics-contract)) puts it after the error of its line. | `^a ${A}-> Record`; two such arrows in one rule. (E.TX3050, E.TX3050.b, E.TX3050.c, E.TX3050.d, E.TX3050.e) |
| TX3051 | I | BraceRewritten: '{,<n>}' was rewritten to '{0,<n>}'. | A quantifier `{,n}` was rewritten ([converter §3.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#34-regular-expression-translation)); reported once per occurrence, in a rule pattern, a value body or suffix and an index pattern alike, at the line of the legacy source it comes from. Not produced for a `{,n}` inside a character class (E.TX3051.e to E.TX3051.g), nor for a rule line that fails a check (E.TX3051.d). A rule line that passes every check reports it also under a header rejected for its name ([converter §3.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#36-recovery-model-and-diagnostics-contract)): the line is checked like any other, it is not written, and the result fails anyway. | `^a{,3}${A}` (E.TX3051, E.TX3051.b, E.TX3051.c, E.TX3051.d, E.TX3051.e, E.TX3051.f, E.TX3051.g) |
| TX3052 | I | ValueSuffixRepeated: Text after the first group of value '<name>' is repeated after each reference. | A value regex with text after its first group ([converter §3.3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#33-converting-a-template)). | `Value A (\S+)(?=\s)` (E.TX3052) |
| TX3101 | E | IndexHeaderMissing: The first non-comment line must be the column header 'Template, Hostname, Platform, Command'. | The first line that is neither blank nor a comment is not the column header (the line is compared with `Template,Hostname,Platform,Command` ignoring case and every blank, [converter §3.5](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#35-converting-the-index)), or there is none (then 1:1). The line is consumed: it is not also read as an entry. | A header without `Command`; an entry line where the header should be. (E.TX3101.a, E.TX3101.b, E.TX3101.c) |
| TX3102 | E | MalformedIndexEntry: Expected four fields separated by commas: Template, Hostname, Platform, Command. | Fewer than four non-empty fields. The line is dropped. | `x.textfsm, .*, p` (E.TX3102) |
| TX3103 | E | UnsupportedHostname: The hostname column '<value>' is not a match-all pattern; hostname filters are not supported. | Hostname other than `.*` or `.*^`. The line is dropped. | `x.textfsm, core-.*, p, c` (E.TX3103) |
| TX3104 | E | InvalidIndexTemplateName: '<name>' is not a valid template name. | A template name (after removing `.textfsm`) that is empty, does not start with a letter, digit or `_`, has a character outside `A-Z a-z 0-9 _ - .` or is longer than 128 characters. The elements of a `:` list are not trimmed ([converter §3.5](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#35-converting-the-index)). The line is dropped. The converter application reports a template file whose name is invalid in the same way, without a position ([converter §4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#4-the-converter-application-and-the-bundle)). | `bad name.textfsm, .*, p, c` (E.TX3104, E.TX3104.b) |
| TX3105 | E | InvalidCompletion: The command contains an empty, nested or unbalanced '[[ ]]' group. | `[[]]`, nested `[[ ]]`, an unclosed `[[` or a `]]` that closes nothing, wherever it stands: the scan takes no notice of character classes ([converter §3.5](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#35-converting-the-index)). The line is dropped. | `sh[[ow`; `sh]]ow` (E.TX3105.a, E.TX3105.b, E.TX3105.c) |
| TX3106 | E | UntranslatableIndexPattern: The <which> pattern uses <construct>, which is not translated. | Same as TX3029, for the platform or command pattern, except for a field reference inside a character class (an index pattern has no references). The line is dropped. | `show (?P<v>\S+)` (E.TX3106, E.TX3106.b) |

The complete legacy inputs and the exact lists of diagnostics are in Appendix E (E.6).

### 6.6 Linter findings (TX0601 to TX0609)

`TemplateLinter.Lint` looks for problems in a template that was read without error. It is a static class of the root namespace
with one method:

```csharp
public static class TemplateLinter
{
    public static IReadOnlyList<Diagnostic> Lint(TextExtractTemplate template, CancellationToken cancellationToken = default);
}
```

Reading checks that a template is valid; the linter asks whether it is good. What it reports is ordinary diagnostics (§6.1) with
these properties:

- **Warning or info, never error.** A template that was read is valid whatever the linter says, and no finding changes the format
  version of a template. A new finding is a new code; it does not move the version (§2.8).
- **Nothing is repeated.** A field that no rule references (TX0112), a state that no goto names (TX0206) and a rule that runs on the
  backtracking engine (TX0310) are reported by reading and not again. A regular expression that does not compile, a duplicate field
  name and an unknown goto target are errors of reading and never findings.
- **Examples.** The failing examples of a template of format version 2 or 3 are reported with the codes TX1110, TX1111 and TX1112 of
  `CheckExamples` (§6.3, §8.5), unchanged. The linter adds no code for them.
- **Running it on files.** The `lint` command of the converter application reads template files, runs reading and the linter on
  each and prints the findings, with exit codes and per-code ceilings for warnings
  ([converter §5](cli.md#5-the-lint-command)); with `--catalog` it also checks a template directory
  against its catalog. The repository runs it over the bundle in CI (§12.8).
- **Order and position.** The findings are sorted by line, then column, then code; findings with the same position and code keep the
  order in which the linter found them, so the same template always gives the same list. A finding about a rule has the line of the
  rule and column 0. A finding about a state or a field has the 1-based line and column of its name. `Source` is not set. The
  method observes its token before each rule and before each typed field, and throws `OperationCanceledException` when it is
  cancelled; it throws nothing else for a template that was read.
- **Heuristic.** TX0604 reads the text of the expanded pattern (the pattern of the rule with the pattern of every field it references in place).
  It reports a repetition, of a character or of a group that itself repeats without a greatest number, that it can show to be ambiguous
  inside a group that repeats without a greatest number, and keeps silent for what it cannot model (a back-reference, a conditional group,
  a Unicode property, a subtracted character class, the option that makes white space insignificant, a pattern over a bound of 4,096
  elements or 32 levels of nesting). The option that ignores case is modelled. Patterns that are linear are not reported, among them `\S+`,
  `.*`, `\S+(\s\S+)*` and `\d+(\.\d+)*`, a group whose repetitions are told apart by a character that its repeated parts cannot match,
  and alternatives that differ in a mandatory character after a shared repetition (`\d+` and `\d+-\d+`). A repeated group that can stop
  after its first repetition and ends the pattern, with nothing after it that can fail (an element that may occur zero times, such as
  `\s*`, cannot; `$` or a look-ahead can), is not reported either: the wrapper of §4.2 anchors the start only, so the match is complete
  when the loop ends and nothing is given back. A group that must repeat at least twice, such as `(?:x(a+)+){2,}`, is not exempt: its second
  repetition can fail.
  Plain repetitions outside a repeated group, such as `.*\s+`, cost a polynomial of low degree at worst and are not reported. The check misses
  some risky patterns by design.
- **What a TX0604 finding costs.** It says what the pattern can cost the backtracking engine, not that a template misbehaves. A rule with a
  screen (§4.3) runs the backtracking engine only on the lines it matches, because the screen rejects every other line in linear time, so
  the exposure is a line that the rule matches. A rule without a screen (it also has TX0310) runs the backtracking engine on every line it
  is tested against, bounded by the match timeout (§4.5).

| Code | Sev. | Name: message | Cause, position and effect | Example |
|---|---|---|---|---|
| TX0601 | W | StateNeverEntered: State '<name>' can never be entered: every goto that names it is in a state that can never be entered. | Some rule has a `goto` to the state, but the first state cannot reach it by following `goto` actions: the state names itself only, or it is part of a cycle of states that only name each other, or only a state that no goto names leads to it. A state that no goto names is TX0206 and is not reported here. At the name of the state. | `state Loop` with the rule ``match `x` then goto Loop``. |
| TX0602 | W | FieldNeverRecorded: Field '<name>' is never recorded: every rule that references it is in a state that can never be entered or aborts the extraction. | The field is referenced, so TX0112 does not apply, but each rule that references it is in a state of TX0601 or has `abort`; no record can hold a value for it. At the name of the field. | A field that only the rule of the state `Loop` above references. |
| TX0603 | W | DuplicateRule: This rule repeats the rule at line <line> of state '<state>': same pattern and same actions. | The expanded pattern, the record action, the flow action, the `goto` target and the text of `abort` equal those of an earlier rule of the same state. At the later rule: its line, column 0. | The same ``match `{{A}}` then emit`` twice in a state. |
| TX0604 | W | BacktrackingRisk: The pattern of this rule may backtrack catastrophically: <reason>. | `<reason>` is "a repeated group holds a repetition that can match characters which the rest of the group, or the next repetition of the group, could match" (for example `(a+)+$`, `(.*)*$`, `(\w+\s?)*$`, `((a)+)+$`, `((ab)+c?)+$`) or "a repeated group has alternatives that can match the same text" (for example `(a|aa)+$`, `(\d|\w)+$`). At most one finding for a rule; its line, column 0. | ``match `(\w+\s?)*$` ``. |
| TX0605 | I | StateNameDiffersInCase: State '<name>' differs only in case from state '<other>' declared earlier; state names are case-sensitive, so they are two states. | A state whose name equals the name of an earlier state when case is ignored; `<other>` is the first such state. At the name of the later state. | ``state Start`` and ``state START``. |
| TX0606 | I | VersionTwoKeywordName: <kind> '<name>' is spelled like a keyword of format version 2; the name stays valid, but another name avoids confusion if the template moves to format version 2. | The header of the template is `textextract 1` and a field (`<kind>` is `Field`) or a state (`State`) is named `example`, `input` or `expect`, written exactly so. The name is valid in both versions (§2.3.8); the finding only warns that a line that starts with the word is a directive in version 2. At the name of the field or state. | ``field input `\S+` `` under `textextract 1`. |
| TX0607 | I | DeadRuleAfterCatchAll: This rule can never fire: the rule at line <line> of state '<state>' matches every line and does not fall through. | Each rule after a rule of the same state whose pattern can be shown to match every line, the empty line included, and that does not `fall-through`. At the dead rule: its line, column 0. The check is conservative: it understands a leading `^` and a trailing `.*$`, not other zero-width items. | ``match `.*$` then emit`` followed by another rule. |
| TX0608 | I | CarryEmitsAtEnd: Field '<name>' is carried, the pending record is emitted at the end of the input and no field is required, so a record that holds only carried values can be emitted. | The template has `at-end emit`, no `required` field and at least one `carry` field. Reported once, at the name of the first carried field. | A carried field with no `required` field. |
| TX0609 | I | TypeNeverConverts: The pattern of field '<name>' cannot match any text of type <type>, so no captured text of the field has a typed value. | A typed field whose pattern can be shown to match no text that begins as the type does. It compares characters only, skips a pattern or a rule that it cannot read in full, and ignores `default`. At the name of the field. | ``field N `[A-Z]+` as int`` |
