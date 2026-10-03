# TextExtract — conformance coverage

## Appendix A: coverage checklist of the bundled collection

Every construct, option, action, state form, file quirk, index form and fixture property found in the whole collection that
the converter reads (979 templates, 970 index entries, 1,894 recorded outputs, release v9.3.0) and where this document handles it
(the nine vendor folders of the bundle keep the part of it that NetTiller has drivers for: 549 templates, 544 entries, 1,168 recorded outputs run). Counts are
from an analysis of the whole collection. "Imp." = the importer ([converter §3](converter-spec.md#3-the-importer)); "Eng." = the engine.

### A.1 File-level facts

| Construct (count) | Handling | See |
|---|---|---|
| CR LF line endings (36 templates) | Imp.: CR LF is a terminator; output uses LF. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.3](converter-spec.md#33-converting-a-template) |
| Mixed endings, lone CR, byte-order mark, embedded CR, non-ASCII characters (0 each) | Imp.: lone CR is a terminator, a BOM is dropped, UTF-8 text passes through. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| No final newline (196 templates) | Imp.: accepted; output always ends with a newline. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.3](converter-spec.md#33-converting-a-template) |
| Rule indentation: two spaces (974 templates), one space (7), a tab (2); several forms in one file (4) | Imp.: any leading spaces/tabs make a rule line; output indents two spaces. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.3](converter-spec.md#33-converting-a-template) |
| Tab inside a Value line (3 templates: one or two trailing tabs, counted among the 11 value lines with trailing blanks) | Imp.: removed with the trailing blanks, so no converted field line holds a tab. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.7](converter-spec.md#37-output-layout-normative) |
| Tab at the end of a rule line (2 rules in 2 templates: after `$$` on a rule without action, after `-> Error` on a rule with an action) | Imp.: removed with the trailing blanks, so no converted pattern holds a tab (a tab inside a pattern would be copied unchanged). | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.3](converter-spec.md#33-converting-a-template) |
| Trailing blanks on a rule without action (60 rules, 49 templates) | Imp.: removed (the recorded outputs require it). | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| Trailing blanks after an action (43), on a value line (11), on a state header (12), on a comment (21) | Imp.: removed. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.3](converter-spec.md#33-converting-a-template) |
| Whitespace-only blank lines (68 lines, 43 templates; 7 contain a tab) | Imp.: blank lines. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| Tab after `Value`, no space before the regex, a rule line ending in a lone backslash (0 each) | Imp.: a tab after `Value` is accepted; a regex written against the name is TX3003; a lone backslash ending a pattern is rejected by the verification parse (TX0301). | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| Value count 1 to 206, states 1 to 17, rules 1 to 229, largest state 186 rules, file 57 to 18,876 bytes | Eng.: limits far above. | §7.1 |

### A.2 Value declarations

| Construct (count) | Handling | See |
|---|---|---|
| `Filldown` (544 values, 173 templates) | `carry` | §2.5.1, §3.7, [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Required` (556 / 324) | `required` | §3.5, §3.7 |
| `List` (484 / 160) | `collect` + `placeholder "None"` | §3.4, [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Fillup` (52 / 15) | `backfill`, assignment-time semantics | §3.7 |
| `Key` (38 / 33) | `key` | §3.11 |
| No option (9,369 values) | plain field | §2.5.1 |
| Written combinations: `Required,Filldown` (19), `Filldown,Required` (9), `Required,List` (4), `Key,Required` (3), `Required,Key` (3), `Key,Filldown` (2), `List,Filldown` (2), `Filldown,List` (1), `Key,Required,Filldown` (1) | Options form a set; order is irrelevant; source order is kept. | §2.5.1, [converter §3.3](converter-spec.md#33-converting-a-template) |
| Value regex with an outer group spanning it (10,997 of 10,998) | Imp.: the outer group's content is the field pattern. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.3](converter-spec.md#33-converting-a-template) |
| Outer group not spanning the regex (1: a look-ahead after the group) | Imp.: suffix repeated after each reference; TX3052. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Further capture groups nested in the body (300 values, 163 templates; 11 list values) | Unnamed groups never capture. | §4.1 |
| Named groups in values (0) | Rejected: TX0304. | §4.2 |
| Alternation in values (961 values), look-around in values (37 values, 18 templates) | Unchanged; look-around rules run on the backtracking engine. | §4.3, [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Value never referenced (1) | TX0112 warning. | §6.2 |
| Names not upper-case (6 values, one template), longest name 48 characters | Names are case-preserved, unique ignoring case; limit 64. | §2.3.4, §7.1 |

### A.3 Regular expression constructs

| Construct | Handling | See |
|---|---|---|
| Capture groups, non-capturing groups, quantified groups, nested unbounded quantifiers | Unchanged. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Nesting depth of groups (values 3, rules 4) | No limit on the depth is imposed or needed; the platform's parser has its own. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Look-ahead (positive 46, negative 5), look-behind (positive 18, negative 9) | Unchanged; backtracking engine for those rules (62 rules, 23 templates). | §4.3, [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Atomic groups, conditionals, comment groups, inline flags (0) | Untranslatable (atomic, conditional, flags) or passed through (comment groups; a reference inside one is refused, TX0301). | [converter §3.4](converter-spec.md#34-regular-expression-translation), §4.2 |
| Named or numbered back-references (0) | Untranslatable. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Alternation: top level (1,324 occurrences in values; 21 occurrences in 10 rules), in groups, with empty branches | Unchanged; rule alternation is anchored by `\A(?: )`. | §4.2 |
| `*` `+` `?` `{n}` `{n,m}` `{n,}` and lazy forms | Unchanged. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| `{,m}` (3 occurrences, 1 template) | Rewritten to `{0,m}`; TX3051. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Lazy `*?` `+?` (value 625, rule 176 occurrences), `.*?` `.+?` | Unchanged; captures taken from the backtracking engine because lazy captures differ on the screen. | §4.3 |
| Possessive quantifiers (0) | Untranslatable. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| `^` first (15,088 rules; 15,093 occurrences in all), elsewhere in a pattern (5 occurrences, 3 templates), in a value (1) | The leading `^` is dropped; others unchanged. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| `$`: at the end (rules), mid-pattern (93 rules, 27 templates; 10 values) | Unchanged. | §4.2 |
| `\b` (18 occurrences, 3 templates); `\B`, `\A`, `\Z`, `\z`, `\G` (0) | `\b` unchanged; `\Z` untranslatable. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| `.` (and `.*`, `.+`, lazy variants) | Unchanged. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Character classes, negated, ranges (including `A-z`), shorthand and escapes inside classes (0 POSIX, 0 nested, 0 set operators, 0 field references) | Unchanged; POSIX and nested forms, and a field reference inside a class (rule patterns), untranslatable. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| `\d` `\D` `\s` `\S` `\w` `\W` `\t`; `\n` `\r` `\f` `\v` `\a` `\e` `\x` `\u` `\U` `\N` `\p` octal (0) | The first group unchanged; `\U`, `\N` untranslatable. | [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Escaped punctuation (value and rule lists) and literal characters (space, tab, `#`, `-`, `{`, `}`, `]`) | Unchanged; a `{` touching a reference is written `\{`. | [converter §3.3](converter-spec.md#33-converting-a-template), [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| `${NAME}` references (15,455 in rules, none inside a character class); 2,304 rules with two or more (up to 43) | `{{NAME}}`; inside a character class a reference is untranslatable. | §2.6, [converter §3.3](converter-spec.md#33-converting-a-template), [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Rules containing their own capture groups next to references (1,151 rules, 317 templates) | Unnamed groups never capture. | §4.1 |
| A reference to an undeclared value, the same value twice in a rule, `$NAME`, a lone `$` (0 each) | TX3026 / TX0307 / TX3025. | §6.2, §6.5 |
| Longest value regex 289 characters; longest rule literal 1,289 characters as written in the converted template (1,862 expanded) | Limits far above. | §7.1 |
| A quantifier after a value reference, `${X}?`, `${X}*` (99 occurrences, 32 templates) | `{{X}}?`, `{{X}}*`: the quantifier applies to the capture group; zero iterations leave the capture absent. | §2.6, §3.4, D.21 |

### A.4 Rule actions

| Construct (count) | Handling | See |
|---|---|---|
| Rule without action (9,918 rules, 908 templates) | `match` without `then`. | §2.5.4 |
| `Next` explicit (44 rules, 28 templates) | No action. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Continue` (1,565 rules, 233 templates); longest run of consecutive Continue rules 121; 7 chains ending the state | `fall-through`. | §3.6, [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Record` (1,335), `NoRecord` (5), `Clear` (11), `Clearall` (29) | `emit`; none; `reset`; `reset-all`. | §3.5, [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Continue.Record` (280), `Continue.Clearall` (20), `Continue.Clear` (1) | `emit, fall-through` etc. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Next.Record` (9), `Next.Clearall` (2), `Next.Clear` (1) | `emit`, `reset-all`, `reset`. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Error` with no text (1,155), a quoted text (82; 11 distinct texts), one bare word (28; 15 name a declared state, 13 do not) | `abort`, `abort "text"`, `abort "word"`; the word is only ever a message. | §3.6, [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer), [converter §3.3](converter-spec.md#33-converting-a-template) |
| Transitions: any (1,277 rules, 400 templates), to the same state (30), to `Start` (245), to an undeclared state (0) | `goto`. | §3.6 |
| Record action together with a transition (48 rules, 34 templates) | `emit, goto S` etc. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| `Continue` together with a transition (0), `Error` with a record operation (0) | Rejected (TX3028, TX3024). | §6.5 |
| `Error` with an empty quoted text (0) | A bare `abort`. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Arrow without leading whitespace (3 rules) | Pattern text, no action; TX3050. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| `->` text inside a pattern without action (10 rules, 5 templates), a rule with several `->` texts (1) | Pattern text (only a whitespace-preceded arrow counts). | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| More than one whitespace character or a tab around the arrow (4 rules, 3 templates) | Extra whitespace before the arrow stays in the pattern; after it, ignored. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| Arrow not followed by whitespace (0) | TX3022. | §6.5 |
| Arrow with nothing after it (0) | A rule without action. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |

The counts above are those of a lenient reading of the legacy lines, which takes the three rules of the row "arrow without
leading whitespace" (two `^.-> Error`, one `...}-> Record`) for rules with an action. After conversion those three have no
action, so the converted collection has 9,958 rules without `then` (the 9,918 above, those 3, and the 37 explicit `Next` or
`NoRecord` that have no other effect), 1,263 `abort` rules (1,153 bare and 110 with a text) and 1,334 rules with `emit`.

### A.5 States and transitions

| Construct (count) | Handling | See |
|---|---|---|
| `Start` declared once and first (979) | The first state is the initial state; `Start` must be first. | §2.2, [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| No `EOF` state (891 templates) | Default `at-end emit`. | §2.5.2 |
| Empty `EOF` state (88 templates); `EOF` with rules (0) | `at-end discard`; rules rejected (TX3013). | §3.8, [converter §3.3](converter-spec.md#33-converting-a-template) |
| Empty `End` state (7 templates) | Disappears; `End` transitions are `stop`. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Transitions to `End` (39 rules, 16 templates: 24 to a declared `End`, 15 to an undeclared one) | `stop`. | §3.6 |
| Transitions to `EOF` (22 rules, 18 templates; 1 to a declared `EOF`) | `finish`. | §3.6 |
| States without rules (107: 88 `EOF`, 7 `End`, 12 others, 11 of them `Done`) | Lines are dropped, reading continues. | §3.9 |
| A state declared twice, a state named like a reserved word of the engine (0) | TX3012; TX3011 (the engine's reserved words are lower case and hyphenated, legacy state names never collide). | §6.5, [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| Declared states never targeted (5 templates) | TX0206 warning. | §6.2 |
| Catch-all rules with `Error` (1,253 rules, the last rule of 1,250 states); rules that match only an empty line (991); states without any `Error` rule (418) | `abort` rules; nothing special. | §3.3 |
| 523 distinct state names; one starts with a digit (`80211n`) | State names may start with a digit. | §2.3.4 |
| Rule after a blank line (0), state header without a blank line (0) | TX3020, TX3010. | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |
| `Continue` chains of up to 121 rules; up to 229 rules per template | No special limit; `MaxRulesPerState` 1,024. | §7.1 |

### A.6 Comments and blank lines

| Construct (count) | Handling | See |
|---|---|---|
| Comment at column 1 (272 lines), indented (773); indented with a tab (0) | Copied as comments (indented comments get two spaces). | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Tab inside comment text (3 templates) | Copied unchanged (the only tabs in the converted collection). | [converter §3.3](converter-spec.md#33-converting-a-template), [converter §3.7](converter-spec.md#37-output-layout-normative) |
| `#` alone, `# text`, `#text`, `##` | Copied. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Disabled rules (17 lines) and disabled values (17 lines) written as comments | Copied; they stay comments. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Comments before the first state, inside states, after a blank line, after the last state | Position preserved. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Blank lines (1,912 empty, 68 whitespace-only; up to 4 in a row) | Empty lines, runs preserved. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| `#` inside a rule pattern (96 occurrences, 40 templates) or a value (1); 2 rules with whitespace before `#` | Pattern text: inside a pattern literal `#` is not a comment. | §2.3.3, §2.3.5 |

### A.7 Index file

| Construct (count) | Handling | See |
|---|---|---|
| Header comments (11), blank lines (56), 970 entries, mandatory column-header line (LF line ends; blank or comment lines may precede the header) | Comments and blanks copied; header dropped. | [converter §3.5](converter-spec.md#35-converting-the-index) |
| Template field with several names joined by `:` (6 entries, 15 templates; every name carries `.textfsm`) | Template set: `uses a, b, c`, the suffix removed from every name. | §3.11, [converter §3.5](converter-spec.md#35-converting-the-index) |
| Hostname: `.*` (969), `.*^` (1) | Dropped. | [converter §3.5](converter-spec.md#35-converting-the-index), §8.7 |
| Platform: plain names (54), regular expressions (3: `(hp\|aruba)_procurve`, `.*vyos.*`, `cisco_(asa\|ftd)`) | Pattern matched against the whole platform. | §8.7, [converter §3.5](converter-spec.md#35-converting-the-index) |
| `[[...]]` completion (875 entries, 2,302 groups, up to 7 per command) | Expanded to nested optional groups. | [converter §3.5](converter-spec.md#35-converting-the-index) |
| Completion inside a parenthesized group (22), plain groups (86), alternation (31), `$` (13), shorthand classes (87), quantifiers (113), classes (4), dots (14), `(?` extensions (26) | Command patterns are translated like rule patterns; 1 pattern needs the backtracking engine. | §8.7, [converter §3.4](converter-spec.md#34-regular-expression-translation) |
| Completion with regex characters, nested or unbalanced `[[ ]]` (0) | TX3105. | §6.5 |
| Template files without an entry (2), a template named by two entries (2 templates) | Not importer errors; converted anyway and reported by the converter application. | [converter §3.8](converter-spec.md#38-verification-and-determinism), [converter §4](converter-spec.md#4-the-converter-application-and-the-bundle) |
| Duplicate (platform, command) keys (0), template names not starting with the platform (0) | Nothing to handle. | |
| Ordering rules of the index (alphabetical platforms, longer names first), which the file does not follow everywhere (4 platform blocks out of order, 3 platform values in several blocks, 5 adjacent entries against the length rule) | Order preserved whatever it is; first match wins, so the file order is the specification of the lookup. | §8.7 |
| Lookup by prefix of the command (977 of 977 fixture directories resolve; 965 would with whole-string matching) | Command matched from the start, open end. | §8.7 |

### A.8 Fixtures

| Construct (count) | Handling | See |
|---|---|---|
| 1,894 recorded pairs (112 also kept as a curated copy; 1,168 of them in the folders of the platforms the bundle keeps) | Gate (a). | §11 |
| The fixture tree also holds 7 harness scripts at its root and a `mocks` directory with 10 other files | Not fixtures: only a `.raw` file with a sibling `.yml`, exactly two directory levels below the root, counts. | §11.1 |
| 8 directories without a same-named template, resolved through the index | The catalog finds them. | §11.1 |
| 32 fixtures resolved through a multi-template entry; their records carry the union of the templates' fields | Template set. | §3.11 |
| 1 fixture whose column is a list in some records and a string in others | Rows without a partner get `""`. | §3.11 |
| 19 outputs with no records (`parsed_sample: []`) | Zero records is a valid result. | §3.9, §11.3 |
| 3 empty (0-byte) inputs | Zero lines, zero records. | §3.9 |
| 92 inputs with CR LF, 416 without a final newline, 50 with tabs, 7 with non-ASCII text, 597 with trailing blanks, 208 starting with a blank line, no lone CR, no other separators | Lines are split at LF/CR LF/CR; nothing is trimmed. | §3.2, §3.9 |
| Expected files: list fields (434), empty strings (1,048), empty lists (205), multi-line quoted scalars (42), quoted keys (3), unindented sequences (13) | The comparison harness needs a real YAML reader. | §11.1 |
| 23 outputs whose lists contain the text `None` | `placeholder "None"`. | §3.4, [converter §3.3](converter-spec.md#33-converting-a-template) |
| Longest line 869 characters, largest input 199,141 characters (all ASCII, so also bytes), most records 2,404, most inputs for one template 20 | Limits far above. | §7.3 |

### A.9 Anomalies, long tail and settled behaviours

| Item | Handling | See |
|---|---|---|
| Anomalies: arrow text kept as pattern (10 rules, 5 templates); arrow without leading whitespace (3 rules); empty states other than `EOF`/`End` (12 states); bare word after `Error` that is not a state (13 rules, 6 templates); several arrow candidates (1 rule); trailing blanks on state headers (12 lines, 9 templates); a state name starting with a digit (1 template); trailing blanks on rules (49 templates); value outer group not the whole regex (1 value) | Each handled as above. | [converter §3](converter-spec.md#3-the-importer) |
| Long tail: single-template constructs (`{,m}`, tab indentation, tab in comments, tab in value lines, `Continue.Clear`, `Next.Clear`, `Next.Clearall`, `Key,Filldown`, `List,Filldown`, ... ) | All covered by the rows above. | [converter §3](converter-spec.md#3-the-importer) |
| Backtracking-only features (23 templates) | Backtracking extractor, no screen. | §4.3 |
| `Fillup` retroactive change | Assignment-time back-fill. | §3.7 |
| `Filldown` with `Clear` / `Clearall` (25 templates) | `carry` with `reset` / `reset-all`. | §3.5 |
| `Required` and `List` across record boundaries | `required` is tested at `emit`; lists snapshot at `emit`. | §3.5 |
| `Key` with multi-template entries | Template-set join. | §3.11 |
| A value regex continuing after its group | Suffix repeated after references. | [converter §3.3](converter-spec.md#33-converting-a-template) |
| Top-level alternation in rules (10 rules, 9 templates) | Anchored on every branch. | §4.2 |
| Values with `^` or `$` inside | Wrapped in their own capture group. | §4.2 |
| Blank lines inside a state (0 rules after a blank line) | A blank line ends a legacy state block (TX3020). | [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer) |

Behaviours decided by the recorded outputs: (1) an explicit empty end-of-input state
suppresses the implicit final record, §3.8; (2) `End` stops reading and drops the pending record, `EOF` stops reading and
applies the end-of-input policy, a declared empty `End` is the same as the reserved one, §3.6; (3) an arrow needs one preceding
space or tab, otherwise `->` is pattern text, [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer); (4) trailing blanks of a rule are removed, extra blanks before the
arrow stay in the pattern, [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer); (5) the word after `Error` is a message, never a state, [converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer); (6) lines read in a state without
rules are dropped and reading continues, §3.9; (7) entries naming several templates are joined on the `Key` fields of the first
template, first partner wins, missing partners give empty strings, §3.11; (8) command matching is a prefix match and the first
entry wins, §8.7; (9) option and action semantics, §3.4 to §3.7 (notably: back-fill at assignment time, an absent capture
overwrites a scalar, an absent list capture appends `None`); (10) lines end at LF, CR LF or CR, no phantom last line, §3.2.
