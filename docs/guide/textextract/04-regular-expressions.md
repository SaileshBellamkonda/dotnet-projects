# TextExtract — Regular expressions

## 4. Regular expressions

### 4.1 Dialect and fixed options

Patterns are .NET regular expressions (the syntax accepted by `System.Text.RegularExpressions` on the target runtime) with one
extension, the field reference `{{NAME}}` (§2.6). Every regex the engine builds from a template uses exactly these options,
independent of the machine, the thread or the process configuration:

| Option | Used | Why |
|---|---|---|
| `ExplicitCapture` | always | Only named groups capture. Unnamed groups in field fragments and rules stay plain groups, so a rule's own parentheses can never shift or add a capture. |
| `CultureInvariant` | always | No locale dependence. |
| `NonBacktracking` | on the screening regex only (§4.3) | Linear-time accept/reject. |
| `Compiled`, `IgnoreCase`, `Multiline`, `Singleline`, `IgnorePatternWhitespace`, `ECMAScript`, `RightToLeft` | never | `Compiled` needs run-time code generation (not available under ahead-of-time compilation); the others would change the meaning of templates silently. Inline option groups that a template author writes inside a pattern, such as `(?i)`, are ordinary regex syntax and are honoured. The reference scan of §2.6 knows nothing of regular-expression comments, though: a `{{NAME}}` inside a comment group `(?#...)` (or after a `#` under an inline `(?x)`) is expanded like any other; the comment then hides the group from the regex (under `(?x)` it also hides the closing
parenthesis of the group, which the platform refuses), and either way the rule is refused (TX0301, §4.2 step 4). |

A match timeout is always given explicitly (§4.5); the process-wide default regex timeout is never relied on. Character
classes such as `\d`, `\w` and `\s` have the platform's Unicode-aware meaning, and `.` matches any character of a line (lines
never contain a line terminator).

### 4.2 Building the regex of a rule

1. Scan the pattern literal as in §2.6.
2. **Expansion.** Replace each `{{NAME}}` with `(?<NAME>BODY)`, where `BODY` is the text of the field's pattern
   **verbatim**. `NAME` is the field name exactly as declared, so group names equal field names. The length of the result is
   the rule's *expanded length*; it is limited by `MaxExpandedPatternChars` (TX0303) and does not include the wrapper of step 4.
3. **Stand-alone check.** Build a regex from the literal alone, with every reference replaced by the empty non-capturing group
   `(?:)`, using the options of §4.1. It must build (TX0301), and the only group name it may report is the whole match
   (`0`): any other name, whether written `(?<name>...)`, `(?'name'...)` or `(?<1>...)`, is TX0304. Two things are
   guaranteed by this step. The text is balanced: without it ``a)|(b`` would be accepted, since `\A(?:a)|(b)` compiles, and
   its second alternative would no longer be anchored. And the author cannot define a group that collides with a
   reference (`(?<OK>...)` next to `{{OK}}` compiles on the platform, the two sharing one group, so a comparison of
   name *sets* would not notice).
4. **Wrapper.** Wrap the expansion: `\A(?:` + expansion + `)`, and build it with the options of §4.1. This wrapped text is
   *the pattern of the rule*: the extractor and the screen of §4.3 are both built from it, character for character (the
   screen also with `NonBacktracking`). The groups that the built regex reports must be the whole match and exactly
   the fields the rule references, otherwise the rule is refused (TX0301): this catches a reference that a regular-expression
   comment, `(?#...)`, or an inline `(?x)` comment has swallowed, whose group would otherwise silently never capture.

The order of the checks for one rule is: reference scan (TX0305, TX0306, TX0307), expanded length (TX0303), stand-alone check
(TX0301, TX0304), wrapper (TX0301); the first one that fails ends the examination of the rule's pattern.

Consequences, all deliberate:

- **Start anchor, open end.** `\A` ties every alternative of a top-level alternation to the start of the line:
  `` `a|b` `` matches lines that begin with `a` or with `b`, not lines that merely contain `b`. Nothing ties the end; write
  `$` where the whole line must be consumed. `$` and `^` otherwise have the platform's meaning, which for a single line
  is "end of line" and "start of line".
- **A line is matched alone.** The matcher is given exactly the characters of the line. Anchors refer to the line and a
  look-behind cannot see the previous line or the terminator. (An implementation holding the whole input in one string
  must use the substring form of the match call, `Match(string, beginning, length)`, which has these semantics, or an
  equivalent.)
- **A field fragment is one capture.** Whatever alternation, quantifier or group the fragment contains, it is wrapped
  in a single named group; text after the fragment's own group is not part of it. A fragment that needs trailing context
  (a look-ahead, say) puts that context in the rule, after the reference.
- **Validation of a fragment.** The fragment of each field is built on its own with the same options: a failure is TX0309,
  and any group name other than `0` is TX0304.

### 4.3 Matching a line: screening then extraction

A rule owns up to two regexes, **both built from the wrapped pattern of §4.2 step 4**, `\A(?:` + expansion + `)`, with the
options of §4.1:

- the **extractor**: built with the ordinary (backtracking) engine and with the match timeout when the template is read (it
  is also what the validation builds, and it costs a few microseconds).
- the **screen**: the same text built with `NonBacktracking` in addition, **lazily, the first time a line is tested against
  the rule**. It is also built earlier, for every rule at once, when the template is read with
  `TemplateOptions.RequireScreens` (§8.4) and when `Prepare` of a template or a set is called (§8.5, §8.6). It is published
  race-safely (§8.1). The screen includes the wrapper on purpose: it accepts a line exactly when
  the extractor does, so its rejection is conclusive. Without the wrapper the screen would answer a different question ("does
  the pattern match anywhere in the line?"), and a pattern that can match the empty text, such as `(\s*-*)*\s*$`, would be
  accepted on every line, at its end, and handed to the backtracking engine.

A rule has **no screen** when its pattern contains a construct that the non-backtracking engine does not support:
look-ahead, look-behind, an atomic group, a conditional group, or `\G`. Reading the template finds these constructs by
scanning the expanded pattern (backslash pairs and character classes respected, as in §2.6; regular-expression comments
are not recognised, so a construct written inside a comment group is found as well, and the rule is then left without a
screen although the platform could have built one, E.TX0310.b) and reports TX0310 (information) for the rule.
`BacktrackingRuleCount` is the number of rules for which TX0310 was reported; it is fixed when the template is read. If,
nevertheless, the platform refuses to build a screen with a `NotSupportedException` (a `PlatformNotSupportedException` is
one; so is the refusal of an automaton larger than the platform allows), the rule runs without a screen from then on,
silently: no diagnostic is produced and `BacktrackingRuleCount` does not change, so the only trace is the time that a
non-matching line then takes (§8.1, C42). Under `TemplateOptions.RequireScreens` nothing is silent: the screens are built
while the template is read, and a rule that gets none, for either reason, is the error TX0311. Any other exception from building a screen is not caught (§8.1). Two constructs
that the engine does not support never reach this scan, because the stand-alone check of §4.2 rejects them first: a back-reference (`\1`, `\k<NAME>`),
since the stand-alone form of a rule has no group to refer to (TX0301), and a balancing group, which defines a named group
(TX0304).

Why the screen is lazy: building a non-backtracking regex is slow (typically about 1.3 ms each on the target runtime, against
5 to 9 microseconds for an ordinary regex), so building all 15,088 screens of the whole collection when the templates are
read would take about 20 seconds, whereas an extraction only needs the screens of the rules it tests.

Testing a line against a rule proceeds:

1. If the rule has a screen and `screen.IsMatch(line)` is false, the rule does not match. This takes time linear in
   the line, never exponential, and for most rule/line pairs it is the only work done.
2. Otherwise run the extractor on the line. If it does not match (it cannot, if the screen accepted), the rule does not
   match. If it matches, the captures of §4.4 are taken **from this match**.

**What this guarantees.** Both regexes are built from the same text, and the two engines agree on *whether* such a text
matches a line (checked below on every pair of the whole collection). For a rule that has a screen, the backtracking
engine is therefore run only on lines that the rule matches: a line that the rule does not match is never evaluated by it,
whatever the pattern, so the pairs on which the backtracking engine alone would take seconds (four in the whole
collection, below) cost one linear-time call. What stays unbounded is the time the extractor takes on a line that the rule
*does* match, and every evaluation of a rule without a screen; both are bounded only by the match timeout (§4.5).

The **captures always come from the backtracking extractor.** Both engines agree on *whether* a line matches, but they can
disagree on *where* captures start and end in ambiguous patterns (for example a lazy capture followed by optional trailing
text, or alternatives that overlap). The recorded outputs the bundled templates must reproduce were produced with
backtracking semantics (leftmost, first alternative preferred, greedy or lazy as written), so extraction follows them.

*Evidence, measured over the whole collection that the converter reads (release v9.3.0, before the bundle is trimmed to the platforms of the built-in drivers) with the wrapped pattern for both engines: 15,088 rules;
15,026 build with `NonBacktracking`, 62 (in 23 templates) do not (the committed bundle holds 8,865 rules, those added by hand included, 51 of them without a screen, in 20 templates). Over 4,676,722 (rule, line) pairs taken from all recorded
outputs (every rule of a template against every line of that template's recorded inputs), the two engines never disagreed on
whether a rule matches; the capture boundaries differed in 636 of the 370,036 successful matches (for example `RTR2` against
`RTR2 ` and `10.192.0.129` against `10.192.0.129/27`), which is why captures are never taken from the screen. Four pairs run
for more than 2 seconds on the backtracking engine alone, all four on rules that do not match their line and whose pattern
nests unbounded quantifiers (`{{FEATURE}}:\s{{STATE}}` on a 62-character line; `(\s*-*)*\s*$`, a pattern of 10 rules of the collection, on three indented lines); the
screen rejects each of them at once. The slowest backtracking extraction of a line that the screen had accepted took 130 ms
in a cold process.* Three vectors in Appendix E show the effect on small cases (E.TX1005, E.SCREEN-1, E.SCREEN-2).

### 4.4 Mapping captures to fields

After a successful match of the extractor, for each referenced field `F`: if group `F` took part, its text (the last
iteration if the reference sits inside a repeated group, as the platform defines) is the capture, possibly empty;
otherwise the capture is *absent*. §3.4 says what assignment does with it. Nothing else is read from the match.

### 4.5 Timeouts

The extractor and the screen of a rule are built with the template's match timeout (default 2 seconds, §7). A
`RegexMatchTimeoutException` ends the extraction as a failure with TX1005 (the diagnostic names the rule's template
line and the input line number; it does not echo the line). There is no retry and no per-extraction budget. The timeout bounds a
single match; it is a safety net for accidental blow-ups, not a defence against hostile patterns.

### 4.6 Culture and environment

No operation consults the current culture, the environment, the clock or any global setting. Two extractions of the same
text with the same template give the same result on any machine and in any order.
