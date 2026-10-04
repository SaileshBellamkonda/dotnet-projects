# TextExtract — Semantics

## 3. Semantics

This section is normative. An implementation is correct if, for every template and input, it produces the same records,
statistics and diagnostics as the procedure below.

### 3.1 The machine

A run has this state:

- `current`: the state in which the next line is examined. Initially the first declared state.
- A **cell** per field. A scalar field's cell is a text, initially `""`. A `collect` field's cell is a list of texts,
  initially empty. *Empty* means: a text of length 0; a list with no item **of non-empty text** is also called empty when
  testing content (§3.5).
- `rows`: the emitted records, initially none.
- Counters (§3.10).

Texts are compared ordinally. "Clearing" a cell sets a scalar to `""` and a list to the empty list.

### 3.2 Lines

The input is split into lines at LF, CR LF and lone CR (§2.3.1). The terminator is removed; nothing else is trimmed or skipped (a leading U+FEFF is an ordinary character of the first
line). There is
no phantom empty line after a final terminator: `"a\nb\n"` and `"a\nb"` are both the lines `a`, `b`; `""` has no lines;
`"\n"` is one empty line; `"a\n\n"` is the lines `a` and the empty line. A line is examined exactly once, in order.
Splitting a `TextReader` uses the same definition. The engine does not call `ReadLine` for it: it reads chunks with
`Read(char[], int, int)`, or `ReadAsync(Memory<char>, CancellationToken)`, and splits them itself, with a bound on the length
of a line (§7.3). Only a reader whose first read of characters returns nothing is read line by line instead, with
`ReadLine` or `ReadLineAsync(CancellationToken)` and the same limits; `ReadLine` splits at the same terminators.

### 3.3 Processing a line

Before the first line, a string input longer than the input limit fails (TX1002); for a reader the same limit is checked
as each line is read (§7.3). For each line, until reading stops:

1. If the line is longer than the line limit (§7), the extraction fails (TX1003).
2. `LinesRead` is incremented. Let `rule[1] ... rule[n]` be the rules of `current`, in order, and let `i = 1`.
3. While `i <= n`:
   1. Test `rule[i]` against the line (§4.3). If it does not match, `i = i + 1` and continue the loop.
   2. The rule **fires**: increment `RuleMatches` and remember that the line matched something.
   3. **Assign** the captures of the rule's fields (§3.4).
   4. If the rule has `abort`, the extraction fails (TX1001).
   5. Perform the rule's **record action**, if any: `emit`, `reset` or `reset-all` (§3.5).
   6. Perform the rule's **flow action**, if any (§3.6): `fall-through` sets `i = i + 1` and continues the loop;
      `goto S` sets `current = S` and leaves the loop; `stop` ends the whole run immediately (§3.6); `finish` leaves the
      loop and ends reading (§3.8); without a flow action, the loop is left. In every case where the loop is left the
      line has been consumed.
4. If no rule fired for the line, increment `LinesUnmatched`. The line is dropped without any effect on the cells.
5. Continue with the next line, unless `finish` ended reading.

When reading ends (the last line was processed, or `finish`), the end-of-input handling of §3.8 runs.

The order inside step 3 is significant: **assignment, then record action, then flow**. A rule can therefore assign values
from the current line, emit them in the same step and then change state.

### 3.4 Captures and assignment

A rule's pattern references zero or more fields; each at most once. When the rule fires, every referenced field `F` is
**assigned** (the order among fields does not matter; assignments to different fields are independent). Let `t` be the text
captured by `F`'s group, if the group took part in the match (possibly the empty text), or *absent* if it did not (for
example because the reference sits in an optional part of the pattern that did not match).

- **Scalar field**: the cell becomes `t`, or `""` if absent. This **overwrites** whatever the cell held, including a
  carried value (a rule that references a field states the field's new value, and "not present on this line" is a value).
  If the field is `backfill` and `t` is non-empty, back-fill also runs (§3.7). If the field is typed (`as TYPE`, versions 2 and 3), the typed
  value of the cell is decided when the result is built (§5.2); assignment is unchanged.
- **`collect` field**: if `t` is present, an item `t` is appended (an empty item is appended when the group matched empty).
  If `t` is absent and the field has a `placeholder`, an item with the placeholder text is appended; without a placeholder,
  nothing happens. The placeholder replaces an *absent* group only: a group that took part and matched the empty text
  appends the empty text, whatever the field declares (D.26).

Fields not referenced by the rule keep their cells. Because a later rule on the same line (after `fall-through`) may assign
the same field again, a scalar ends up with the last assignment and a list with all of them.

### 3.5 Record actions

**Content.** A pending record *has content* if at least one scalar cell is non-empty or at least one `collect` cell contains
an item whose text is non-empty. Carried cells count like any other: a non-empty carried cell gives the pending record
content, so a template that carries a field and ends with `at-end emit` emits one more record after its last explicit
`emit` (D.25). A list that holds only empty items has no content (D.24). An item that a `placeholder` appends (§3.4) is an item like any
other: a placeholder text that is not empty gives content (D.29) and satisfies `required` (D.30); the empty placeholder text
is an empty item and does neither (D.31). A record that only holds empty texts has no content. (An empty capture is therefore the
same as no capture; this keeps a blank line from producing an all-empty record.) Typing changes none of this: content, emptiness and
*satisfied* are decided on the text.

**Satisfied.** A record is *satisfied* if every `required` field is non-empty: a scalar with a non-empty text (having been
assigned the empty text does not satisfy it, D.27), or a `collect` cell with at least one item of non-empty text, wherever
that item stands in the list and whatever empty items surround it (D.22). Carried cells count, and an empty carried cell does
not satisfy (D.23).

**`emit`** does the following, in order:

1. If the record has content and is satisfied: append a snapshot of all cells to `rows` (lists are copied, so later
   changes to a carried list do not alter the emitted row) and increment `RecordsEmitted`. If the row count would exceed
   the record limit, the extraction fails instead (TX1004).
2. Otherwise, if the record has content (so it was not satisfied): increment `RecordsSuppressed`. Nothing is added.
3. In every case, clear every cell of every field that is not `carry`. Carried cells keep their values.

**`reset`** clears every non-carried cell and emits nothing. **`reset-all`** clears every cell, carried ones included.

Row cells are texts or lists; a row has one cell per field, in field declaration order, including fields that were never
assigned (`""` or an empty list).

### 3.6 Flow actions

- **`fall-through`**: the line is offered to the next rule of the same state (if any). Used to extract several values from
  one line, or to emit in the middle of a chain of rules. Cannot be combined with `goto`, `stop`, `finish` or `abort`. On the
  last rule of a state there is no next rule: the line is *consumed* (no other rule sees it, and it is not passed to another
  state) and, as a rule fired, it counts as matched.
- **`goto S`**: `S` becomes the current state for the **next** line. `goto` to the current state is allowed and changes
  nothing.
- **`stop`**: reading ends at once. The pending record is **not** emitted and `at-end` is **not** consulted. Use it when
  the remaining text does not belong to this template (for example the next section of a larger output). Rows emitted
  earlier are kept. The run is successful.
- **`finish`**: reading ends at once and the end-of-input handling runs exactly as if the input had ended here (§3.8). Lines
  after the current one are not read.
- **`abort`**: the extraction fails with TX1001; the optional string appears in the message. No partial result is returned
  (§3.10).

The record action of the same rule is performed before `stop`, `finish` or `abort` takes effect, except that `abort` stands
alone.

### 3.7 Field options in detail

**`carry`**. Cells of carried fields are not cleared by `emit` or `reset`, only by `reset-all`. For a scalar this repeats
the value in later records; for a `collect` field the list persists and keeps growing, while each emitted row holds a
snapshot. The initial cell is empty, so a carried field is empty until first assigned. A carried non-empty cell gives a
pending record content, which is why a template that carries a field and also emits explicitly usually wants
`at-end discard` or a `required` field. A carried cell keeps its text, and so its typed value.

**`collect`**. See §3.4 and §3.5. The row cell is the list of items in append order, possibly empty. Order is
significant; duplicates are kept.

**`placeholder "TEXT"`**. See §3.4. It exists so that the output of a template whose optional capture is *absent* can
record that fact in a list. The converted template collection depends on it ([converter §3.3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#33-converting-a-template)).

**`required`**. See §3.5. The check is made at `emit` time only, on the pending cells, including carried ones. A record that
is not satisfied is not emitted, but the clearing of §3.5 still happens.

**`backfill`**. Whenever a scalar `backfill` field is assigned a **non-empty** text `t` (§3.4), the engine walks the already
emitted rows from the newest to the oldest and, for each row whose cell for the field is `""`, sets it to `t`; it stops at
the first row whose cell is not `""`. Back-filling happens at assignment time, not at emit time: the text reaches earlier
rows even if the pending record is later cleared, discarded by `at-end discard` or dropped for a missing required field.
Assigning `""` sets the cell to `""` but leaves the rows alone. A row that already holds a text is never changed. Consequently rows are provisional until the
extraction ends. (The "stop at the first non-empty row" and "fill every empty row" formulations are equivalent: a row that
precedes a non-empty cell was necessarily filled when that cell's text arrived.) A back-filled cell receives the text, and its typed
value follows from it (§5.2).

**`key`**. Used only when templates are combined (§3.11).

**`default "TEXT"`** (version 3). Applied when the result is built, after the run and its back-filling and before typed
conversion (§5.2): every emitted row whose cell for the field is still `""` (never assigned, an absent capture or an empty
capture) receives `TEXT`. A default is not content, never satisfies `required`, and does not touch pending or carried cells,
back-filling, the statistics or whether a record is emitted. Afterwards the cell cannot be told from a capture: its text is
`TEXT`, and a field with a type converts it. Nothing is applied to a failed run. In a template set each template applies its
own defaults to its own result before the join, so a base row without a partner still holds `""` in that template's columns
(§3.11).

### 3.8 End of input

Reading ends when the lines are exhausted or a rule says `finish`. Then, if `at-end` is `emit` (the default), an `emit`
action (§3.5) is performed on the pending record; if it is `discard`, nothing happens. The pending record can be non-empty
for three reasons: values were assigned after the last `emit`, a carried cell still holds a value, or both. A run that ends
through `stop` does not reach this step.

### 3.9 Situations

| Situation | Behaviour |
|---|---|
| A line matches no rule of the current state | It is dropped; `LinesUnmatched` counts it. No diagnostic, unless no line matched at all (TX1010, a warning). |
| Blank input (no characters) | No lines. The end-of-input handling finds an empty pending record. Result: success, no records, no diagnostics. |
| Input of only empty lines | The empty lines are examined like any line (a rule such as `` `\s*$` `` matches them). |
| No final newline | The last line is processed like any other. |
| CRLF line endings | The CR LF pair is one terminator; no captured text ever contains CR. |
| Lone CR | A terminator. |
| VT, FF, FS, GS, RS, NEL, U+2028, U+2029 inside a line | Ordinary characters. |
| A state without rules | Every line read in it is dropped; reading continues to the end of the input; end-of-input handling then applies. |
| `goto` to an undeclared state | Template error TX0220. |
| Empty template text, or only comments | Errors TX0002 (no header), TX0109 (no fields), TX0204 (no states). |
| Header only | Errors TX0109 and TX0204. |
| A rule whose pattern matches the empty string | It matches every line (the pattern is anchored at the start only). |
| A referenced group that took part and matched empty | The field is assigned `""` (scalar) or an empty item (list). |
| A referenced group that did not take part | Scalar: assigned `""`. List: placeholder item if declared, otherwise nothing. |
| Line longer than the limit, input larger than the limit | The extraction fails (TX1003, TX1002). |
| More records than the limit | The extraction fails (TX1004). |
| A match that exceeds the regex timeout | The extraction fails (TX1005). |
| Cancellation | `OperationCanceledException` (not a diagnostic), §8.9. |
| Characters outside the BMP in input | Handled as UTF-16 text; `.` matches one UTF-16 unit, as the platform engine defines. |
| NUL or other control characters in input | Ordinary characters. |

### 3.10 The result

An extraction returns the rows, the diagnostics and the statistics.

- **Success**: no error diagnostic. `Records` holds the rows; diagnostics may contain warnings and infos.
- **Failure** (`abort`, a limit, a timeout, strict mode for typed values): `Succeeded` is false, `Records` is **empty**, and one error diagnostic explains
  why. The statistics still describe the work done up to the failure. (Records are never returned from a failed run: a
  consumer that forgets to check cannot mistake partial data for complete data.)
- A warning at run time never changes the records of a successful run: TX1101 reports what the records already show, a text that
  stayed a text.
- Defaults (version 3) are applied to the rows of a successful run, before typed conversion (§3.7).
- `FailureRuleLine` is the 1-based template line of the rule that failed the run, the `abort` rule of TX1001 or the rule whose
  match timed out for TX1005, and `0` for every other outcome. It is set whether or not drift signals were asked for, so a
  consumer does not have to read a message, which holds device text.
- `MatchedNonBlankLine` is true when at least one rule matched a line that holds a character other than white space; a match of
  an empty line or of a line of white space only does not count. A failed run says what it had seen when it failed.

**Trace.** With `ExtractOptions.Trace` set, `ExtractResult.Trace` holds one entry for each examined line, in order: the line
number, the state current when the line was examined, and the rules that fired, in order. For each fired rule it holds the
template line of the rule, one capture for each field that the rule references (the captured text, or `null` when the group did
not take part; a `placeholder` item is not shown), the record action word and the flow action word (or `""`), and the state that
is current after the rule. A line that no rule matched has an entry without rules, and a line that failed the run (`abort`, a
match timeout, the record limit) is present with the rules that had fired. A line that was never examined (TX1002, TX1003) has
no entry, and neither has the `emit` of the end-of-input handling. A failed run keeps its trace. At most
`ExtractTraceOptions.MaxLines` entries are kept (10,000 by default), those of the first lines; `IsTruncated` says that a later
line was examined. The limit bounds the number of entries and not their size. A trace holds device text: handle it like the
input.

**Drift signals.** With `ExtractOptions.Drift` set, `ExtractResult.Drift` tells whether the input no longer fits the template.
It holds the numbers of the lines for which no rule fired (`UnmatchedLines`, `LinesUnmatched` of the statistics still counts all
of them) and, for a template set, the records of the later templates that no output row takes (`DroppedJoinRecords` and the
total `DroppedJoinRecordCount`). The signals hold line numbers, record numbers and template names only, never input text. Each
list holds at most `ExtractDriftOptions.MaxEntries` entries (100 by default, applied to each list), the first ones;
`IsTruncated` says that an entry was left out. A failed run keeps what it had collected. A stopped or finished run reports only
the lines it examined.

Neither option changes the records, the diagnostics or the statistics.

**Statistics**:

| Counter | Meaning |
|---|---|
| `LinesRead` | Lines examined by step 3 (the line that triggered `finish` counts; lines after it do not). |
| `LinesUnmatched` | Lines for which no rule fired. |
| `RuleMatches` | Total rule firings, counting each firing in a `fall-through` chain. |
| `RecordsEmitted` | Rows added to the output. |
| `RecordsSuppressed` | `emit` actions that found content but an unsatisfied `required` field. |

### 3.11 Template sets

A **template set** runs several templates over the **same text** and joins their records. A set of one template is that
template. The joined result is built like this:

1. **Validation (when the set is created).** If there are two or more templates, every template must declare at least one
   `key` field (TX2002), and all templates must declare the same set of key field names, compared ignoring case
   (TX2003; a template without keys is TX2002 and is not compared; when the first template has no key field, no template
   is compared at all, E.TX2002.d). The key field order of the **first** template defines the key tuple.
   Every diagnostic that these rules produce is reported, in template order, not only the first one.
2. **Base.** Extract with the first template. Its records are the base rows, kept in order, all of them.
3. **Columns.** The result columns are the first template's fields followed, for each later template in order, by that
   template's fields whose names (ignoring case) are not yet present. The key fields of the later templates are the same
   columns as the base's and add nothing. A later *non-key* field that repeats an earlier name is ignored and reported
   (TX2004, a warning): the earlier column wins, even where its cell is empty. A set that fails the validation of step 1 has no
   columns, so TX2004 is not reported for it (E.TX2002.e).
4. **Join.** For each later template `Tk`: extract with it; index its records by the key tuple (the values of the key
   fields, compared ordinally as texts, so two typed key fields join on their captured texts: `007` and `7` do not join although both are
   the integer 7; the empty text is a valid key value); when several records have the same key tuple the
   **first** one is used. Each base row then receives, for each new column of `Tk`, the value from the indexed record with
   its key tuple, or the **empty text** `""` if there is none. (A `collect` column therefore holds a text rather than a
   list in rows without a partner; the cell type is a property of the value, not of the column.) Records of `Tk` whose key
   tuple matches no base row are dropped. A copied cell keeps its typed value (§5.3).
   **Typed fields.** Every template, the first included, converts the typed fields of its own result when that result is
   built (§5.2), before the join. TX1101 and TX1102 therefore belong to the template whose field it is, name it in `Source`,
   and number the records of that template's own result: a record that the join drops later still counts in the number and,
   with `StrictTypes`, still fails the run (D.43).
5. **Failure.** If any template fails, the set fails with that template's diagnostic (TX1102 included); `Records` is empty, and
   the templates after it do not run. The warnings of the templates that ran before it (TX1010 and TX1101) stay in
   `Diagnostics`, in template order, and the error of the failing template comes last.
6. **Statistics** are the sums over the templates that ran (the failing one included).
   `RecordsEmitted` counts what each template emitted, the records of a later template that match no base row included,
   and not the joined rows of the result.
7. **Diagnostics** of a successful run are the run-time warnings (TX1101 and TX1010) of the templates, in template order and, in
   one template, in the order of §6.3, each with `Source` set to the template's name when names were given.

Duplicated key tuples in the base each join independently (they receive the same partner values).

**Trace and drift of a set.** A set concatenates the trace entries of its templates in template order, each with `Source` set to
the template's name, and shares one `MaxLines` budget over them; one `MaxEntries` budget for each of the two drift lists is
shared the same way. A record of a later template is **dropped** when no base row has its key, or when an earlier record of the
same template had the key. The records are judged by their keys, so they are reported also when that template adds no column to
the set. Dropped records are known only when every template succeeded and the records are joined: a failed set has none, and a
set of one template drops none. `MatchedNonBlankLine` of a set answers for its first template, which provides the rows.

**Input.** All templates run over the same text. A set of one template is that template, including its streaming of a
`TextReader`. A set of two or more templates cannot read a `TextReader` more than once, so it reads and buffers the reader
first, counting each line as its length plus one against `MaxInputChars` (§7.3). It stops reading at the first line that
exceeds a limit. Over `MaxInputChars`, the set fails with TX1002 whose `Line` is the number of that line, and no template has
run (all statistics are zero). Over `MaxLineChars`, the templates run over the lines before it, and the first one that reaches
that line fails the set with TX1003. The rest of the reader is not read in either case. Otherwise every template runs over the
lines read. The details are in §8.6.

### 3.12 Worked traces

All three traces are *verified*. "Pending" lists the non-empty cells after the rule has been applied.

#### 3.12.1 A trivial template

```textextract
textextract 1

field UPTIME `.+`

state Start
  match `Uptime:\s+{{UPTIME}}`
```

```text
Router> show version
Uptime: 3 days, 4 hours
Version: 1.2
```

| Line | Text | Rule (template line) | Pending after | Rows |
|---|---|---|---|---|
| 1 | `Router> show version` | none: the pattern must match at the start of the line | none | 0 |
| 2 | `Uptime: 3 days, 4 hours` | 6 fires: `UPTIME` = `3 days, 4 hours` | `UPTIME="3 days, 4 hours"` | 0 |
| 3 | `Version: 1.2` | none | `UPTIME="3 days, 4 hours"` | 0 |
| end | | `at-end emit`: the pending record has content and nothing is required | none (cleared) | 1 |

Result: `{"UPTIME": "3 days, 4 hours"}`. Statistics: `LinesRead` 3, `LinesUnmatched` 2, `RuleMatches` 1, `RecordsEmitted` 1,
`RecordsSuppressed` 0. Because no rule fired on line 1, TX1010 is not raised (another line matched).

#### 3.12.2 Several records

The template of §2.1.

| Line | Text | Rule (template line) | Pending after | Rows |
|---|---|---|---|---|
| 1 | `Interface  Status  VLAN` | 8 fires (no captures, no actions): the line is consumed | none | 0 |
| 2 | `Gi0/1      up      10` | 9 fires: `IFACE`, `STATUS`, `VLAN` assigned; `emit` | none (cleared by emit) | 1 |
| 3 | `Gi0/2      down    20` | 9 fires; `emit` | none | 2 |
| end | | `emit` on an empty pending record: no content, nothing happens | none | 2 |

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 2, `RecordsSuppressed` 0.

#### 3.12.3 Carry, back-fill, a required field and a conditional emit

```textextract
textextract 1

field VRF      `\S+`   carry
field PREFIX   `\S+`   required
field NEXT_HOP `\S+`
field TOTAL    `\d+`   backfill

state Start
  match `VRF:\s+{{VRF}}`
  match `{{PREFIX}}\s+via\s+{{NEXT_HOP}}` then emit
  match `Total routes:\s+{{TOTAL}}`
```

```text
VRF: red
10.1.0.0/16 via 192.0.2.1
10.2.0.0/16 via 192.0.2.2
VRF: blue
10.9.0.0/16 via 192.0.2.9
Total routes: 3
```

| Line | Text | Rule (template line) | Pending after | Rows |
|---|---|---|---|---|
| 1 | `VRF: red` | 9 fires: `VRF` = `red` | `VRF=red` | 0 |
| 2 | `10.1.0.0/16 via 192.0.2.1` | 10 fires: `PREFIX`, `NEXT_HOP`; `emit`: content, `PREFIX` set, so the row is added; non-carried cells cleared | `VRF=red` (carried) | 1 |
| 3 | `10.2.0.0/16 via 192.0.2.2` | 10 fires; `emit` | `VRF=red` | 2 |
| 4 | `VRF: blue` | 9 fires: `VRF` is overwritten | `VRF=blue` | 2 |
| 5 | `10.9.0.0/16 via 192.0.2.9` | 10 fires; `emit` | `VRF=blue` | 3 |
| 6 | `Total routes: 3` | 11 fires: `TOTAL` = `3`, non-empty, so the three emitted rows with an empty `TOTAL` all receive `3` now | `VRF=blue`, `TOTAL=3` | 3 |
| end | | `at-end emit`: the pending record has content (`VRF`, `TOTAL`) but `PREFIX` is empty, so it is **not satisfied**: suppressed, then non-carried cells cleared | `VRF=blue` | 3 |

Result:

```text
{"VRF": "red", "PREFIX": "10.1.0.0/16", "NEXT_HOP": "192.0.2.1", "TOTAL": "3"}
{"VRF": "red", "PREFIX": "10.2.0.0/16", "NEXT_HOP": "192.0.2.2", "TOTAL": "3"}
{"VRF": "blue", "PREFIX": "10.9.0.0/16", "NEXT_HOP": "192.0.2.9", "TOTAL": "3"}
```

Statistics: `LinesRead` 6, `LinesUnmatched` 0, `RuleMatches` 6, `RecordsEmitted` 3, `RecordsSuppressed` 1. Without
`required` on `PREFIX` there would be a fourth record `{"VRF": "blue", "PREFIX": "", "NEXT_HOP": "", "TOTAL": "3"}`.
