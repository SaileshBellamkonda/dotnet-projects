# TextExtract — design decisions

## Appendix C: design decisions

Decisions that changed or shaped the specification, with the reason and the alternative that was rejected.

**C1. Own language, line-oriented, keyword-led, raw literals.** One directive per line, introduced by a keyword
(`field`, `state`, `match`, `at-end`), patterns in backticks, actions in a `then` clause after the pattern. This removes the
class of problems that come from putting actions on the same line as an unquoted pattern (an arrow inside pattern text, trailing
blanks that are sometimes part of the pattern, indentation that decides whether a line is a rule), and gives every diagnostic a
precise position. Indentation is cosmetic. Rejected: an indentation- or brace-structured layout (fragile with tabs, harder to
convert line by line), JSON/YAML (patterns full of backslashes and quotes), a table of `(pattern, actions)` pairs.

**C2. The execution model is the same state machine the converted collection was written for.** The new
vocabulary (`carry`, `backfill`, `collect`, `required`, `key`, `emit`, `reset`, `reset-all`, `fall-through`, `goto`, `stop`,
`finish`, `abort`, `at-end`) and syntax are original (with two plain-English exceptions: `required` and `key` name what the options test, and are
consciously the same words the converted collection uses) and the semantics are stated here from first principles, but the gate
requires identical records on the 1,894 recordings of the whole collection (it runs the 1,168 of the platforms the bundle keeps, §11.1), and the collection's templates were written for exactly this machine: first matching
rule consumes a line unless it continues, a record is assembled across several rules, values can be carried or back-filled. The
following behaviours are forced by recorded outputs and are therefore kept even though a cleaner design might not have them:
back-fill at assignment time (21 outputs, 15 templates), an absent capture overwriting a scalar including a carried one (5
outputs), the text `None` for an absent list capture (23 outputs), the left join on the first template's keys with the first partner
winning (the 6 multi-template entries of the whole collection, 32 outputs), and emit-in-the-middle of a `fall-through` chain (280 rules in 191 templates). If a design with
different semantics were wanted, the gate and the collection would have to change.

**C3. Screen, then extract: a non-backtracking screen decides, the backtracking engine extracts.** Using the
non-backtracking engine for everything would be linear-time but changes captures on 636 of 370,036 successful matches in the
the data of the whole collection (§4.3), failing the gate. Using the backtracking engine alone is what the data was recorded with but leaves
exponential-time risks (4 (rule, line) pairs of the whole collection exceed 2 seconds). The screen costs one extra regex per rule and removes
the risk for 15,026 of the 15,088 rules of the whole collection. Building a non-backtracking regex is expensive (about 1.3 ms, against a few
microseconds for an ordinary one), so the screen is by default built lazily on first use and the extractor eagerly (C26).

**C4. `placeholder "None"` as an explicit option, set by the importer on every list value.** The text `None` for an absent
list capture is an accident of the tool that recorded the outputs, but 23 recorded outputs contain it. Baking it into the
engine would make every new template inherit the accident; leaving it out would fail the gate. The option puts it in data,
visible in every converted file, and the engine's default for new templates is to append nothing.

**C5. Empty means "no value".** An empty text is no content, so a blank line cannot produce an all-empty record (§3.5).
No recorded output needs an all-empty record. A scalar that a rule references is still *assigned* even when its
group is absent (overwriting, including carried values), because 5 recorded outputs depend on that.

**C6. `required` on a list means "some item is non-empty".** The result does not depend on the order in which the option words are
written, and the one rule reproduces all recordings.

**C7. Back-fill at assignment time, so results are final only at the end.** The recorded behaviour; consequences: no streaming
API, and the back-fill walk stops at the first non-empty row, which is equivalent to filling every empty row (§3.7).

**C8. A failed extraction returns no records.** `abort`, a limit and a timeout produce `Succeeded = false` with an empty
record list and one error diagnostic (§3.10). Returning partial
records was rejected because a consumer that forgets to check could mistake them for complete data; a debugging view of
partial records can be added later without changing the default.

**C9. `stop` and `finish`, and `at-end`.** The language has two actions (stop reading and drop the pending record; stop reading and
perform the end-of-input handling) and one template-level policy (`at-end emit | discard`), each named for what it does.

**C10. Line splitting is LF, CR LF and lone CR only.** Other Unicode separators (form feed, NEL, U+2028 and the like) are ordinary characters: no recorded output contains them,
device output could legitimately contain form feeds, and the platform's `TextReader.ReadLine`
splits at exactly these terminators, so a reader that is read line by line (§3.2) behaves like any other.

**C11. Options are a set; invalid combinations are errors.** `backfill` with `collect`/`required`/`carry`/`key`, `key` with
`collect`, `placeholder` without `collect`. They have no defined meaning, and none occurs
in the collection.

**C12. Template sets are validated up front.** Missing or differing keys are errors (TX2002, TX2003) instead of silently joining
nothing. The join itself is exactly the recorded one (§3.11).

**C13. The catalog: plain regexes, whole-platform match, prefix command match, no hostname, no abbreviation sugar, no screen.** The platform
is an identifier, so whole-string matching avoids accidental prefix hits; commands are typed by people, so prefix matching is kept
(977 of 977 recorded directories of the whole collection need it). The hostname column matches everything in all 970 entries of the whole collection, so it is dropped. The
`[[...]]` completion shorthand is expanded by the importer into nested optional groups instead of adding a second notation to
the pattern language; hand-written catalogs use ordinary regexes. Shadowing diagnostics (an entry that can never win) are not
produced: undecidable in general and the recorded catalog has none among literal commands. Catalog patterns are matched with
the ordinary engine only (C27).

**C14. Defaults and limits.** A 2-second match timeout, generous size limits (§7). All limits fail
closed (the extraction fails) rather than truncating.

**C15. Typed values and examples are opt-in (format version 2); no includes, no flags, no streaming** (§1.3, §5). Typing and examples
came with version 2; includes, flags and streaming remain deferred, with reserved words and the format version to add them
compatibly (§2.8).

**C16. Importer strictness.** (Corners decided later: C29.) The importer rejects anything it does not understand and keeps rules whose arrow has no leading
whitespace as plain patterns (they never match; the recorded outputs are produced without them), with a warning, rather than
"repairing" them, because repairing would change the records. A `Value` suffix is repeated at the reference sites instead of
adding a field option for one value ([converter §3.3](converter-spec.md#33-converting-a-template)). The importer verifies its own output with the engine's reader.

**C17. Names.** Field names unique ignoring case (consumers lower-case record keys), state names case-sensitive and allowed to
start with a digit (one state of the whole collection does). Reserved words are case-sensitive, lower-case, hyphenated.

**C18. Diagnostics never alter records, and only TX1001 shows input.** Run-time findings (unmatched lines, suppressed
records) are statistics, not diagnostics, except TX1010 (nothing matched at all) and TX1101 (a typed field received texts that are not valid for it). The abort excerpt is capped at 64 characters.

**C19. Error recovery: two passes, one syntax problem per directive, an explicit effect per code (§6.1.1).** A table of
examples is only reproducible by two teams when what survives an error is written down. The model is conservative: a thing
that was rejected declares nothing (so its references say so, TX0306), a thing that was merely noted is kept (so its uses do
not cascade), and a rejected state keeps its rules so that they are still checked. Rejected alternatives: stopping at the
first error (hides independent problems), repairing input (implementation-defined output), reporting every syntax
problem of a line (the second one depends on how the first was understood). The complete inputs of Appendix E make the model
testable.

**C20. Reading stops at TX0001, TX0110, TX0205, TX0218 and TX0219.** These limits exist to bound work on hostile or
runaway text; continuing would compile thousands of patterns of a template that is rejected anyway. The limit examples use
a limit of 1 and two elements (a limit of 0 is invalid, §7).

**C21. References are case-sensitive; field names are unique ignoring case.** The uniqueness rule
protects consumers that lower-case record keys; the reference rule keeps the language simple and agrees with the legacy
format, whose value names are matched exactly (so the importer rejects `${name}` for a value `NAME`, TX3026). The cost: a
template that mistypes the case gets TX0306 (and TX0112 for the field it meant); a case-insensitive lookup would turn
`{{Vlan}}{{vlan}}` into a TX0307 and let two spellings of one field coexist.

**C22. A rule literal must compile on its own, and author-written groups are forbidden.** With the anchor wrapper
`\A(?:...)` an unbalanced literal such as ``a)|(b`` compiles and silently un-anchors its second alternative (confirmed on
the target platform), and a group named like a referenced field compiles too, sharing its group with the reference. Compiling the literal
alone (references replaced by `(?:)`) and requiring that it reports no group but the whole match closes both holes with one
check. A third hole, a reference swallowed by a regular-expression comment (`(?#...)`, or `#` under an inline `(?x)`), compiles
in both forms and leaves the rule with no group to capture from; the check that the final pattern reports exactly the
referenced groups closes it. Wrapping the literal in a way that survives unbalanced parentheses was rejected: it would accept templates that no
single regex engine reads the same way.

**C23. TX0112 means "no reference found by the scan".** "Valid rule" is not a stable notion once rules fail for several
reasons; what is stable is the reference scan (§2.6), which runs on every rule that was not dropped and is not over
`MaxPatternChars`. A rule that fails later still counts the references found.

**C24. TX2017 is not assigned.** The name alphabet of a catalog equals the word alphabet of the lexer, so a separate code
could never fire; the lexical error TX0004 reports an invalid character, and a name that does not start with a letter, digit
or `_` is a malformed entry (TX2012). The number stays unassigned.

**C25. Positions are specified per code, ties keep discovery order, importer diagnostics have column 1.** Tests may assert
code, severity, line and column; where several diagnostics share all three (TX0108) their order is the order of the checks.

**C26. The extractor is built when the template is read, the screen on first use, and TX0310 comes from a scan.** Typical
figures on the target runtime: 15,088 ordinary regexes take about 0.1 s to build, the same number of non-backtracking regexes
about 20 s. Building screens when reading would make `Parse` unusable for a library of templates; building them on first use pays
only for the rules an extraction tests. TX0310 therefore comes from a scan of the pattern for the unsupported constructs
(§4.3) instead of a trial build, which also makes it independent of the platform. A caller that wants the screens before the
first extraction asks for them: `Prepare` builds every screen of a template or a set (§8.5), and
`TemplateOptions.RequireScreens` builds them while the template is read, where a screen that cannot be built is the error
TX0311.

**C27. Catalog patterns use the ordinary engine only.** A screen per pattern would cost about 1 ms each (about 2 seconds for
the 1,940 patterns of the index of the whole collection, against about 20 ms for ordinary regexes) for patterns and subject strings that
are short and trusted. The stand-alone
check of C22 applies to them.

**C28. A reader counts line length plus one; a string input fails with `Line` 0.** The count assumes one character for a
terminator of any length, as counting the lines of `ReadLine` would, which hides the terminator; the rule is fixed so that two
implementations agree on the boundary. The string form is checked before any line is read.

**C29. Importer corners decided.** Names of values and states are ASCII words; value references are matched exactly
(like the legacy format); `Value` alone is a malformed Value line; a value regex must start with a plain capturing group;
a header directly after a header, or after a rule line with only comments between, is TX3010; a backslash directly before
`${` is rejected (it would silently turn the reference into an escaped brace); `Next End` is `stop`; an empty quoted `Error`
text is a bare `abort`. Each was settled against the behaviour of the legacy format and none occurs in the bundled
collection, so the gate cannot expose a divergence: Appendix E holds one vector for each.

**C30. The importer's contract: required options, a path in the notice, validated names, a catalog-limits option.** The
change notice is a licence obligation, so `Convert` has no defaulted options and throws `ArgumentException` for missing
or unprintable notice values; the notice names the source path inside the release (which is what the licence wants to
see), carried by `ImportOptions.SourcePath`. The verification parse of an index has its own `CatalogLimits`. The layout of
the output is specified by a grammar and two golden samples ([converter §3.7](converter-spec.md#37-output-layout-normative), E.GOLDEN-TEMPLATE, E.GOLDEN-INDEX), and the recovery model of [converter §3.6](converter-spec.md#36-recovery-model-and-diagnostics-contract)
suppresses exactly two cascades. The importer is internal to the converter application, so this contract binds that
application and its tests and is not a public API (§8.8).

**C31. API contract decisions (§8).** `default(FieldValue)` is the empty scalar; `FromItems` copies; equality members are
listed; `TemplateException` has its four constructors; `TemplateSet.Create` and the library validate their arguments; a
failed run still has `FieldNames`; the set statistics are the sums over the templates that ran; a cancelled
`ExtractAsync` ends in a canceled task; the library never passes a name outside the template-name syntax to its source;
source exceptions are not cached. Each was a place where two implementations would have chosen differently.

**C32. Examples are test vectors.** The tables of §6 name an example per code, and Appendices D and E give every example as a
complete input with the exact diagnostics (positions included), so that a test can be written without interpretation.

**C33. The screen is built from the wrapped pattern.** A screen built from the pattern alone answers "does it match somewhere
in the line?", a different question from the extractor's "does it match from the first character?". A pattern that can match the
empty text, such as `(\s*-*)*\s*$` (the whole pattern of 10 rules of the whole collection), is then accepted on every line, at its end, and the safety guarantee
fails for exactly the pairs it exists for (checked on the target runtime: the unwrapped screen accepts a line of blanks followed by
`x`, the backtracking engine then times out on it; the wrapped screen rejects it at once). Building both regexes from one text is the
simplest rule that makes the guarantee true by construction. E.SCREEN-2 detects the divergence.

**C34. Errors follow the scan, and each line or directive reports one.** A lexical error is the one of the first character that
is invalid where it stands, met from left to right; the end of the line inside a literal is discovered last (so a control
character inside an unterminated literal is TX0005). Extra tokens (TX0012) are noted only for a directive that takes effect, so a
directive that is dropped reports one problem. The importer gives, per line kind, the order in which the checks are made ([converter §3.1](converter-spec.md#31-the-legacy-template-format-as-read-by-the-importer)),
because two importers that check in different orders report different codes for a line with two defects; a state header that
breaks the separation rule reports TX3010 only (the name still decides what it opens), and an index line reports its first
untranslatable pattern only, which makes "one error per line" true without exception. Rejected: reporting every defect of a line
(the second depends on how the first was understood).

**C35. Template sets over readers, failed sets, unnamed sets.** A reader can be read once and a set needs the text once per
template: a set of several templates buffers it (one string, each line followed by LF, so the lines are exactly those read) and
counts as a single template does, the failure having the `Line` of the reader form; a set of one template streams and is the
template. The diagnostics of a failed set are cumulative, so the warning that an earlier template matched nothing is not lost.
An unnamed set calls its templates `#1`, `#2`, ... (counted from 1, like lines) and leaves `Source` null. A first template
without keys is reported and nothing is compared with it.

**C36. Library contract.** Diagnostics of the templates that parsed are part of a lookup, also on success, so that a caller can
log warnings without reading the templates again. The source is called outside any lock: a lock would risk a deadlock when the
source re-enters the library and would make "failures cached, exceptions not" awkward; the price is that two threads asking
for one new name at once may both call the source, and the first result published wins. Template names are limited to 128
characters and the cache has no eviction (a library is made per trusted source).

**C37. Converter and bundle.** The importer only converts text; two importer authors would otherwise produce incompatible bundles.
The contract fixes the command line, the file names (the catalog extension cannot collide with a template), the origin of the tag
(the version file that sits beside the collection, trimmed), the `SourcePath` of the notices (the true path of the template
directory inside an upstream release, `ntc_templates/templates/`, with an option for other layouts), what is copied
(the LICENSE file, byte for byte), what is ignored, the all-or-nothing writing, the report and the exit codes. The line-ending
conversion that a version-control system may apply to the bundle is called out because the tests compare bytes. The contract is
specified in the converter document ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)), with the importer, outside the engine and its package: the package neither
contains nor references either.

**C38. Behaviours that only prose pinned are now vectors.** `required` on a list, on a carried cell and on an assigned empty
text, the content of a list of empty items and of a carried cell at the end of the input, the placeholder against a group that
matched empty, and `fall-through` on the last rule of a state (D.22 to D.28); the placeholder item as content and for
`required` (D.29 to D.31); a set whose first template has no key (E.TX2002.d, E.TX2002.e); the importer's up-front size check
(E.IMPORT-4, E.IMPORT-5); the class rule of the reference scan and of the `{,m}` rewrite (E.SCAN-1, E.SCAN-2, E.TX3051.e to E.TX3051.g);
TX3051 on a line that fails a check (E.TX3051.d); the order of the name check and the duplicate check of a Value line
(E.TX3008.c); the limits on names and on a field pattern (E.TX0103.b, E.TX0202.b, E.TX0302.b, E.TX3008.b, E.TX3011.c); the importer's fixed limit of 64
(E.IMPORT-6); and a state name that starts with a digit (E.NAMES-1). A mutation of the engine or the importer that changes any of them is
detected by a vector, not only by the recorded outputs; a rule that no recorded output exercises is not left to prose.

**C39. Timeouts.** A positive fractional timeout is accepted (the platform accepts it), the upper bound is the platform's
2,147,483,646 ms, an infinite timeout is refused (fail closed), and the timeout belongs to the template. A diagnostic prints it
as a number of milliseconds. Rejected: a per-call timeout in the extraction options, which would let one template be used
with two budgets at the price of rebuilding or re-parameterising its regexes.

**C40. Smaller decisions.** A `goto` of a state to itself counts for TX0206 (the warning checks declarations, it is not a
reachability analysis, and the count of five unreferenced states of the whole collection does not change). A reference name is
any run of name characters, whatever its length, so `{{1A}}` is malformed and a 70-character name is unknown. A leading
U+FEFF is ignored in template, catalog and legacy texts and kept in extraction input. Cancellation is observed before the
first line and after every 64th. `ImportOptions` (internal to the converter application) uses `required` for the two notice strings, as the repository standards
ask for mandatory properties. `DiagnosticCodes.GetName` gives the names of the tables an API home. The `{,m}` rewrite applies to
every regular expression text the importer writes. The `goto` check and the pattern checks of a rule are independent.

**C41. Argument checks: `ThrowIfNullOrWhiteSpace` where blank is invalid, `ThrowIfNull` where it is data.** The repository
standard asks for `ArgumentException.ThrowIfNullOrWhiteSpace` on string parameters. The design needs the empty and the blank
text to be valid input wherever text is analysed (an empty template is TX0002, an empty legacy file TX3016 and TX3014, an empty
extraction input has no lines, an empty template name is TX2014), so those parameters are checked for null only and a vector pins
each result (E.TX0002.b, E.TX2010.b, E.LIBRARY-3). Parameters that are labels or notice values are not data and follow the
standard: the set name and the template names of `TemplateSet.Create`, and `SourcePath` and `UpstreamTag` of the importer (internal to the converter application). Rejected: applying the
standard literally to every parameter, which would turn defined results into exceptions and fail those vectors.

**C42. The silent catch of `NotSupportedException` is a stated departure, and the construct scan is conservative.** The repository
forbids catching and discarding an exception silently. A foundation library has no logger and the refusal of the platform to
build a screen is an expected outcome, so the engine catches that one exception type around that one call and runs the rule
without a screen; the record of the known cases is TX0310, found by a scan when the template is read. Rejected: counting the
refused rules in `BacktrackingRuleCount` after the first test (a property that changes after the template was returned breaks
the immutability that every consumer relies on); a diagnostic at run time (a successful extraction never carries a diagnostic
caused by an optimisation); a log (there is no logger). The cost is that a refusal for a reason the scan does not know (an
automaton larger than the platform allows) is invisible except as time, unless the template is read with `RequireScreens`,
which reports it (TX0311). The scan does not recognise regular-expression comments
(E.TX0310.b): a construct inside a comment group gives TX0310 and no screen, which makes that rule slower and never wrong;
recognising comments, `(?x)` mode included, would double the scanner for no recorded gain.

**C43. The notice states only what the bundle makes true.** The file that the converter copies as LICENSE is the collection's own
licence statement (the copyright line of the original work and the standard licence grant, which refers to the licence by its
address), not the text of the licence, so the notice must not send the reader to it "for the full text". The notice names the
licence and the address of its full text, and says that the copyright notice of the original work is in the LICENSE file shipped
with the templates, which holds for the bundle the converter writes. Rejected: shipping the licence text in the bundle (the
converter ships what the collection ships; where a package keeps the full text is a packaging matter outside the engine);
dropping the pointer to LICENSE (the copyright notice of the original work has to be reachable from the converted files).

**C44. Converter details settled.** Files are ordered by their full names, extension included (the plain ordinal order of what a
directory holds); the bundle has two pairs that sort differently without the extension. The usage-error checks have a fixed order
so that a command line with two defects names the same one in every implementation. The observations of the report that need the
names of the index are not printed when the index failed. A template file with an invalid name is an error with a fixed wording.
The tag taken from the version file is trimmed at both ends and a tag given on the command line is not. The source directory is
a copy of the collection (it holds LICENSE and the version file), not the template directory of an upstream checkout.

**C45. Smaller decisions.** TX3050 is one warning per rule line and only for a rule without an arrow (its
message says that the rule has no action); only TX3050 precedes a failure on its line, TX3051 and TX3052 follow every check. The
first non-comment line of an index is the header, and is consumed when it is not one (one error per line). A repeated option is
the repetition of a *recorded* option, so `placeholder placeholder "x"` is TX0107 followed by a valid `placeholder`. A set over a
reader stops at the first line that exceeds the count. `GetTemplate` reports at 0:0 and its diagnostics carry `Source`, a lookup
stamps the line of its entry. A set that fails its validation has no columns and no TX2004. The code names are unique.
A state header after the Value lines needs no blank line. `CatalogLimits` keeps its name and its type `CatalogOptions`. The importer's own name checks use the fixed limit of 64.

**C46. Importer details settled after the first implementation.** A Value line, accepted or not, is like a comment for the
blocks and the separation rule, and TX3016 means "no line of the Value kind", so a file whose Value lines were all rejected
reports those codes and not TX3016. A rule line outside every block (TX3020) belongs to no state, so a header after it is not
TX3010. Every header line counts for "`Start` is first", `EOF` and `End` included, and for the duplicate check. The brace
escape of [converter §3.3](converter-spec.md#33-converting-a-template) is applied wherever a brace touches a brace, inside a class too, because it means the same there and a rule
that does not depend on the class scan is simpler to verify. The index trims its four fields and not the elements of a `:`
list, expands `[[ ]]` in the command only and before any other scan, and compares its header ignoring every blank. Both
importers validate the whole options object, so that the outcome does not depend on which kind of text is converted, and a
null notice string is an `ArgumentNullException` like any null argument. The wording of `<construct>` is not fixed, as the
`<reason>` of the platform is not. Rejected: trimming the elements of a template list (a name with a blank is not a name);
reading `[[` in a command as a class opener (the completion groups of the index are not regular expressions); reporting
TX3010 for a header after a stray rule line (one cause, one error); the word `Error` as a state name after an operation
(`Error` takes no record operation and no state). A reference `${NAME}` inside a character class of a rule pattern is refused
(TX3029) and not converted: the text `[{{NAME}}]` that step 3 of [converter §3.3](converter-spec.md#33-converting-a-template) would write is read by §2.6 as a class of ordinary
characters, so the meaning would change silently; nothing in the bundled collection has the construct, so the result on it
([converter §3.8](converter-spec.md#38-verification-and-determinism)) does not change. Rejected: converting it and leaving the change of meaning to the user (the importer rejects what it
cannot translate faithfully).

**C47. Version 2: typed values and embedded examples.** (a) The header number moves because `as` and `example` are new syntax
that a reader of version 1 rejects (§2.8); the bundle stays in version 1. (b) `as` is the only reserved word that is
activated; `example`, `input` and `expect` are keywords of the files of version 2 only, so the reserved list, and the
converter that shares it, are unchanged and a field or a state may still be named `example`, `input` or `expect`. (c) The option
word `as` follows the field pattern, as `placeholder` does, so repeated options, the combination with `collect` and the
operand rules reuse the diagnostics that exist; a separate directive would have needed checks across lines. (d) The captured
text is always kept and the typed value is an addition, so equality, the join of a template set, `required`, `carry` and
`backfill` are unchanged; rejected: replacing the text by the typed value, which would change §11.3 and every consumer of
strings. (e) The conversion is made when the result is built, from the final text of each cell: the line-by-line path of an
extraction does not change for any template, a typed value is a function of its text, and the price is that a warning names a
record and no input line. (f) A text that is not valid stays a text with one warning per field; strict mode, a flag of the call
and not of the format, fails the extraction. Rejected: failing by default (one odd line would lose a whole output) and one
warning per value (unbounded). (g) The accepted texts of each type are closed (§2.8): a spelling added later is a new version,
so they are decided once, for the spellings that devices print. (h) The engine returns .NET values and writes no JSON.
(i) Examples are checked on request, not when a template is read, so reading stays cheap and a stale example cannot make a
template unusable; they are a trailing section so that a `match` line always belongs to the closest `state`. (j) Expected
records are lines of cells with a bare word or a string for each value, and an input is a pattern literal, because the lexer has
only words, strings, patterns and commas and a pattern literal keeps backslashes and quotes of device output as they are;
rejected: a raw multi-line block, which needs a second lexical mode, and cell-per-line records, which triple the lines of an
example. (k) The word of the annotation is `as`: ``field MTU `\d+` as int`` reads as a phrase, and `type` stays reserved without a meaning in either version.
