# TextExtract — test vectors

## Appendix D: semantic test vectors

Small normative examples, one behaviour each, for the authors of tests. Each vector is a heading `### D.n`, then in order
a `textextract` fence (the template), a `text` fence (the input; an `escaped` fence holds the input on one line with `\r`,
`\n`, `\t` and `\\` standing for carriage return, line feed, tab and backslash), the expected records as one JSON object per
line, and a `Statistics:` line; D.17 and D.18 (a failed result) use the form of the vectors of Appendix E, and D.19 and D.20 are
described in their text. Every vector is normative. D.1 to D.16, D.19, D.21 and D.22 to D.30 have an equivalent legacy-format template, a mechanical
conversion; D.31 uses `placeholder ""`, which the legacy format cannot express. D.32 to D.43 are written for format version 2
(typed values: D.32 to D.38, D.42 and D.43; the example check: D.39 to D.41) and have no equivalent in the legacy format. D.34
reuses the template and the input of D.33, D.39 to D.41 show the diagnostics of `CheckExamples` instead of records, D.42 is a
set of tables (its text says how to read them), and D.43 is a template set, as D.19.
Records are shown as one JSON object per line, fields in declaration order; lists are JSON arrays.

### D.1 An absent capture overwrites the field, even a carried one

```textextract
textextract 1

field NAME  `\S+`
field PORT  `\d+`  carry

at-end discard

state Start
  match `host\s+{{NAME}}(\s+port\s+{{PORT}})?` then emit
```

Input:

```text
host a port 22
host b
host c port 80
```

Records:

```text
{"NAME": "a", "PORT": "22"}
{"NAME": "b", "PORT": ""}
{"NAME": "c", "PORT": "80"}
```

`PORT` is carried, yet line 2 (no port) assigns it the empty text, so the second record has an empty `PORT` instead of `22`.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0.

### D.2 `carry`, `reset` and `reset-all`

```textextract
textextract 1

field SITE  `\S+`  carry
field HOST  `\S+`

state Start
  match `site\s+{{SITE}}`
  match `host\s+{{HOST}}` then emit
  match `clear` then reset
  match `wipe` then reset-all
```

Input:

```text
site east
host a
clear
host b
wipe
host c
```

Records:

```text
{"SITE": "east", "HOST": "a"}
{"SITE": "east", "HOST": "b"}
{"SITE": "", "HOST": "c"}
```

`reset` keeps the carried `SITE` (the record for `host b` still has `east`); `reset-all` clears it (the record for `host c` has an empty `SITE`).

Statistics: `LinesRead` 6, `LinesUnmatched` 0, `RuleMatches` 6, `RecordsEmitted` 3, `RecordsSuppressed` 0.

### D.3 `collect`: lists accumulate, are copied at `emit`, and a carried list keeps growing

```textextract
textextract 1

field TAG   `\S+`  collect carry
field HOST  `\S+`

at-end discard

state Start
  match `tag\s+{{TAG}}`
  match `host\s+{{HOST}}` then emit
```

Input:

```text
tag a
tag b
host x
host y
tag c
host z
```

Records:

```text
{"TAG": ["a", "b"], "HOST": "x"}
{"TAG": ["a", "b"], "HOST": "y"}
{"TAG": ["a", "b", "c"], "HOST": "z"}
```

The first two rows keep `["a", "b"]` although the carried list grows to `["a", "b", "c"]` afterwards: rows hold snapshots.

Statistics: `LinesRead` 6, `LinesUnmatched` 0, `RuleMatches` 6, `RecordsEmitted` 3, `RecordsSuppressed` 0.

### D.4 `placeholder` stands in for an absent captured item

```textextract
textextract 1

field HOST  `\S+`
field NOTE  `\S+`  collect placeholder "None"
field OTHER `\S+`  collect

state Start
  match `host\s+{{HOST}}(\s+note\s+{{NOTE}})?(\s+other\s+{{OTHER}})?` then emit
```

Input:

```text
host a note n1 other o1
host b
```

Records:

```text
{"HOST": "a", "NOTE": ["n1"], "OTHER": ["o1"]}
{"HOST": "b", "NOTE": ["None"], "OTHER": []}
```

For `host b` neither optional group takes part: `NOTE` gets the placeholder item, `OTHER` (no placeholder) stays empty.

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.5 `required` on a scalar and on a list

```textextract
textextract 1

field A   `\S*`
field B   `\S+`  collect required
field C   `\S+`  required

state Start
  match `a\s+{{A}}`
  match `b\s+{{B}}`
  match `c\s+{{C}}`
  match `go` then emit
```

Input:

```text
a 1
c x
go
a 2
b y
c z
go
b q
go
go
```

Records:

```text
{"A": "2", "B": ["y"], "C": "z"}
```

The first `go` finds content but no `B` (not satisfied, suppressed). The second is complete. The third has `B` but no `C` (suppressed). The last `go` finds an empty pending record: nothing happens and nothing is counted.

Statistics: `LinesRead` 10, `LinesUnmatched` 0, `RuleMatches` 10, `RecordsEmitted` 1, `RecordsSuppressed` 2.

### D.6 An empty capture is not content

```textextract
textextract 1

field A  `\S*`
field B  `\S*`

state Start
  match `x\s*{{A}}\s*{{B}}` then emit
```

Input:

```text
x
x 1
x  2
```

Records:

```text
{"A": "1", "B": ""}
{"A": "2", "B": ""}
```

Line 1 captures two empty texts: no content, no record. Line 2 captures `A=1` and an empty `B`. In line 3 the first group captures `2` (the leading blanks are consumed by `\s*`), the second is empty.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.7 `backfill` acts when the text is assigned, not when a record is emitted

```textextract
textextract 1

field HOST   `\S+`
field TOTAL  `\d+`  backfill

at-end discard

state Start
  match `host\s+{{HOST}}` then emit
  match `total\s+{{TOTAL}}`
```

Input:

```text
host a
host b
total 7
```

Records:

```text
{"HOST": "a", "TOTAL": "7"}
{"HOST": "b", "TOTAL": "7"}
```

Both rows receive `7` when line 3 is read. The pending record that holds `TOTAL=7` is dropped by `at-end discard`; the back-fill had already happened.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.8 `backfill` walks back only as far as the empty cells reach

```textextract
textextract 1

field HOST   `\S+`
field TOTAL  `\d+`  backfill

state Start
  match `host\s+{{HOST}}` then emit
  match `total\s+{{TOTAL}}` then reset
```

Input:

```text
host a
total 1
host b
host c
total 2
```

Records:

```text
{"HOST": "a", "TOTAL": "1"}
{"HOST": "b", "TOTAL": "2"}
{"HOST": "c", "TOTAL": "2"}
```

`total 1` fills the first row. `total 2` fills the rows of `host c` and `host b` and stops at the first row, which already holds `1`. The `reset` keeps the assigned `TOTAL` out of the next record.

Statistics: `LinesRead` 5, `LinesUnmatched` 0, `RuleMatches` 5, `RecordsEmitted` 3, `RecordsSuppressed` 0.

### D.9 `fall-through`: one line, several rules; `emit` inside the chain

```textextract
textextract 1

field A  `\d+`
field B  `\d+`
field C  `\d+`

state Start
  match `x\s+{{A}}` then emit, fall-through
  match `x\s+\d+\s+{{B}}` then fall-through
  match `x\s+\d+\s+\d+\s+{{C}}`
```

Input:

```text
x 1 2 3
x 4
```

Records:

```text
{"A": "1", "B": "", "C": ""}
{"A": "4", "B": "2", "C": "3"}
```

On line 1 the first rule assigns `A`, emits a record that holds only `A`, and hands the line on; the next rules assign `B` and `C` to the following record. Line 2 emits that record with its own `A`.

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 4, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.10 `goto`, and a state without rules

```textextract
textextract 1

field N  `\d+`

state Start
  match `go\s+{{N}}` then goto Skip
  match `n\s+{{N}}` then emit

state Skip
```

Input:

```text
n 1
go 2
n 3
n 4
```

Records:

```text
{"N": "1"}
{"N": "2"}
```

After `go 2` the state `Skip` has no rules: lines 3 and 4 are dropped (two unmatched lines) and reading continues to the end; the pending record `N=2` is then emitted by the default `at-end emit`.

Statistics: `LinesRead` 4, `LinesUnmatched` 2, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.11 `stop` drops the pending record and skips `at-end`

```textextract
textextract 1

field N  `\d+`

state Start
  match `n\s+{{N}}` then emit
  match `v\s+{{N}}`
  match `end` then stop
```

Input:

```text
n 1
v 2
end
n 3
```

Records:

```text
{"N": "1"}
```

`stop` on line 3: the pending `N=2` is dropped and `n 3` is never read. With `then finish` instead of `then stop` the result is the records `1` and `2`.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 1, `RecordsSuppressed` 0.

### D.12 `finish` ends reading and applies `at-end`

```textextract
textextract 1

field N  `\d+`

state Start
  match `n\s+{{N}}` then emit
  match `v\s+{{N}}`
  match `end` then finish
```

Input:

```text
n 1
v 2
end
n 3
```

Records:

```text
{"N": "1"}
{"N": "2"}
```

Same input as before: `finish` performs the end-of-input handling at once, so the pending `N=2` is emitted; `n 3` is not read.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.13 `at-end discard` against the default

```textextract
textextract 1

field N  `\d+`

at-end discard

state Start
  match `n\s+{{N}}`
```

Input:

```text
n 1
```

Records: none.

No record: the pending record is never emitted. Without the `at-end` line the record `{"N": "1"}` appears.

Statistics: `LinesRead` 1, `LinesUnmatched` 0, `RuleMatches` 1, `RecordsEmitted` 0, `RecordsSuppressed` 0.

### D.14 A pattern matches from the start of the line; each alternative of a top-level alternation is anchored

```textextract
textextract 1

field W  `\w+`

state Start
  match `a|b{{W}}`
```

Input:

```text
ax
zb1
b1
zzz
```

Records:

```text
{"W": "1"}
```

`ax` matches the first alternative (nothing captured); `b1` matches the second and captures `1`; `zb1` and `zzz` match nothing (the second alternative is not searched later in the line). The pending record is emitted at the end.

Statistics: `LinesRead` 4, `LinesUnmatched` 2, `RuleMatches` 2, `RecordsEmitted` 1, `RecordsSuppressed` 0.

### D.15 Line splitting: CR LF, a lone CR, no final newline, an empty line

```textextract
textextract 1

field L  `.*`

state Start
  match `{{L}}` then emit
```

Input (an escaped string; `\r` is CR, `\n` is LF, `\t` is tab, `\\` is a backslash):

```text escaped
one\r\ntwo\rthree\n\nfive
```

Records:

```text
{"L": "one"}
{"L": "two"}
{"L": "three"}
{"L": "five"}
```

Five lines: `one`, `two`, `three`, the empty line and `five`. The empty line captures an empty text, which is not content, so four records result.

Statistics: `LinesRead` 5, `LinesUnmatched` 0, `RuleMatches` 5, `RecordsEmitted` 4, `RecordsSuppressed` 0.

### D.16 A field reference sits in a repeated group: the last capture wins

```textextract
textextract 1

field D  `\d`

state Start
  match `n(\s+{{D}})+` then emit
```

Input:

```text
n 1 2 3
n
```

Records:

```text
{"D": "3"}
```

The first line captures `3`, the last iteration. The line `n` does not match (the group needs at least one iteration).

Statistics: `LinesRead` 2, `LinesUnmatched` 1, `RuleMatches` 1, `RecordsEmitted` 1, `RecordsSuppressed` 0.

### D.17 `abort` fails the extraction and returns no records

```textextract
textextract 1

field N  `\d+`

state Start
  match `n\s+{{N}}` then emit
  match `.` then abort "unexpected text"
```

Input:

```text
n 1
oops
n 2
```

Result: failed (`Records` empty).

Diagnostics: `TX1001 2:0`.

- `TX1001 2:0` `Extraction aborted by the rule at template line 7 in state 'Start' (unexpected text): input line 2 is 'oops'.`

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 1, `RecordsSuppressed` 0 (the record
emitted on line 1 is counted but not returned).

### D.18 A limit fails the extraction

The template and input of D.17 without the `abort` rule, with the extraction limit `MaxRecords = 1`:

```textextract
textextract 1

field N  `\d+`

state Start
  match `n\s+{{N}}` then emit
```

```text
n 1
n 2
```

Options: `MaxRecords = 1`.

Result: failed (`Records` empty).

Diagnostics: `TX1004 2:0`.

- `TX1004 2:0` `More than 1 records were produced.`

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 1, `RecordsSuppressed` 0.

### D.19 A template set joins on the key fields

Two templates, run over the same text. The first (base) has the `key` field `ID` and `NAME`; the second has the `key` field `ID`
and a `collect` field `IP`.

```textextract set
textextract 1

field ID    `\d+`  key
field NAME  `\S+`

state Start
  match `host\s+{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1

field ID  `\d+`  key
field IP  `\S+`  collect

state Start
  match `ip\s+{{ID}}\s+{{IP}}` then emit
```

Input (the same text for both templates):

```text
host 1 a
host 2 b
host 1 c
ip 1 10.0.0.1
ip 3 10.0.0.3
ip 1 10.0.0.9
```

The first template yields `(1, a)`, `(2, b)`, `(1, c)`; the second yields `(1, [10.0.0.1])`, `(3, [10.0.0.3])`, `(1, [10.0.0.9])`.
The set `Create("hosts", [first, second])` has the columns `ID`, `NAME`, `IP` and the records:

```text
{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"]}
{"ID": "2", "NAME": "b", "IP": ""}
{"ID": "1", "NAME": "c", "IP": ["10.0.0.1"]}
```

Base rows keep their order; the first partner for key `1` is used for both rows with that key (the later `10.0.0.9` is
ignored); key `2` has no partner, so `IP` is the empty text (not an empty list); the partner `3` has no base row and is dropped.

### D.20 Catalog lookup

```text
catalog 1
entry `cisco_ios` `sh(o(w)?)? ver(s(i(o(n)?)?)?)?` uses cisco_ios_show_version
entry `cisco_ios` `show` uses cisco_ios_show_general
entry `(a|b)_os` `show ip route$` uses ab_show_ip_route
```

`Find` returns the entry whose `Position` (its 0-based index in file order) is shown, or none:

| Platform | Command | Entry found (`Position`) | Why |
|---|---|---|---|
| `cisco_ios` | `show version` | 0 | |
| `cisco_ios` | `sh ver` | 0 | The abbreviation pattern accepts it. |
| `cisco_ios` | `show versionx` | 0 | The command pattern matches from the start; trailing characters are ignored. |
| `cisco_ios` | `show vlan` | 1 | The entry at position 0 does not match; the entry at position 1 matches the prefix `show`. First match wins. |
| `cisco_ios_xe` | `show version` | none | The platform pattern must match the whole platform name. |
| `a_os` | `show ip route` | 2 | |
| `b_os` | `show ip route` | 2 | |
| `a_os` | `show ip route vrf x` | none | The `$` ends the pattern. |
| `cisco_ios` | `SHOW VERSION` | none | Matching is case-sensitive. |
| `cisco_ios` | ` show version` | none | No trimming: a leading space defeats the start-anchored match. |

### D.21 A quantifier after a reference: zero iterations leave the capture absent

```textextract
textextract 1

field A  `\d+`
field B  `\d+`  carry

at-end discard

state Start
  match `a{{A}}x{{B}}*;` then emit
```

Input:

```text
a1x22;
a2x;
a3x7;
```

Records:

```text
{"A": "1", "B": "22"}
{"A": "2", "B": ""}
{"A": "3", "B": "7"}
```

`{{B}}*` applies to the capture group of `B`. On line 2 it matches zero times, the group does not take part and `B` is assigned the empty text although it is carried (§3.4); on line 3 it matches once.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0.

### D.22 `required` on a list: one non-empty item is enough, wherever it stands

```textextract
textextract 1

field TAG   `\S*`  collect required
field HOST  `\S+`

state Start
  match `tag\s*{{TAG}}`
  match `go\s+{{HOST}}` then emit
```

Input:

```text
tag a
tag
go h1
tag
tag b
go h2
tag
tag
go h3
go h4
```

Records:

```text
{"TAG": ["a", ""], "HOST": "h1"}
{"TAG": ["", "b"], "HOST": "h2"}
```

A `tag` line with nothing after it appends an empty item (the group took part and matched the empty text). `h1` has the items `a` and the empty text, `h2` the empty text and `b`: both satisfy `required`, the empty items are kept in the row. `h3` has only empty items and `h4` none: each has content (`HOST`) but is not satisfied, so each is suppressed.

Statistics: `LinesRead` 10, `LinesUnmatched` 0, `RuleMatches` 10, `RecordsEmitted` 2, `RecordsSuppressed` 2.

### D.23 `required` counts carried cells

```textextract
textextract 1

field SITE  `\S+`  carry required
field HOST  `\S+`

state Start
  match `site\s+{{SITE}}`
  match `host\s+{{HOST}}` then emit
  match `wipe` then reset-all
```

Input:

```text
host a
site east
host b
host c
wipe
host d
```

Records:

```text
{"SITE": "east", "HOST": "b"}
{"SITE": "east", "HOST": "c"}
```

`host a` finds `SITE` still empty: not satisfied, suppressed. After `site east` the carried cell satisfies `required` for `host b`, and, because `emit` does not clear carried cells, for `host c` too. `wipe` clears the carried cell, so `host d` is suppressed again.

Statistics: `LinesRead` 6, `LinesUnmatched` 0, `RuleMatches` 6, `RecordsEmitted` 2, `RecordsSuppressed` 2.

### D.24 A list of empty items is not content

```textextract
textextract 1

field L  `\S*`  collect

state Start
  match `l\s*{{L}}`
  match `go` then emit
```

Input:

```text
l
l
go
l x
l
go
```

Records:

```text
{"L": ["x", ""]}
```

The first `go` finds two empty items: the pending record has no content, so nothing is emitted and nothing is counted as suppressed. The second finds `x` and an empty item: the row keeps both.

Statistics: `LinesRead` 6, `LinesUnmatched` 0, `RuleMatches` 6, `RecordsEmitted` 1, `RecordsSuppressed` 0.

### D.25 A carried cell gives the pending record content at the end of the input

```textextract
textextract 1

field SITE  `\S+`  carry
field HOST  `\S+`

state Start
  match `site\s+{{SITE}}`
  match `host\s+{{HOST}}` then emit
```

Input:

```text
site east
host a
```

Records:

```text
{"SITE": "east", "HOST": "a"}
{"SITE": "east", "HOST": ""}
```

After the `emit` of `host a` the carried `SITE` remains, and a non-empty carried cell is content: the end-of-input `emit` adds a second record. `at-end discard` would prevent it (§3.7).

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.26 `placeholder` replaces an absent group only

```textextract
textextract 1

field HOST  `\S+`
field NOTE  `\S*`  collect placeholder "None"

state Start
  match `host\s+{{HOST}}(\s+note\s*{{NOTE}})?` then emit
```

Input:

```text
host a note n1
host b note
host c
```

Records:

```text
{"HOST": "a", "NOTE": ["n1"]}
{"HOST": "b", "NOTE": [""]}
{"HOST": "c", "NOTE": ["None"]}
```

On `host b note` the group of `NOTE` took part and matched the empty text: the item is the empty text, not the placeholder. Only on `host c`, where the group did not take part, is the placeholder appended.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0.

### D.27 `required` is not satisfied by an assigned empty text

```textextract
textextract 1

field A  `\S*`  required
field B  `\S+`

state Start
  match `a\s*{{A}}`
  match `b\s+{{B}}`
  match `go` then emit
```

Input:

```text
a
b x
go
a 1
b y
go
```

Records:

```text
{"A": "1", "B": "y"}
```

In the first record `A` was assigned, but with the empty text: the record has content (`B`) and `A` is not satisfied, so it is suppressed. In the second `A` is `1`.

Statistics: `LinesRead` 6, `LinesUnmatched` 0, `RuleMatches` 6, `RecordsEmitted` 1, `RecordsSuppressed` 1.

### D.28 `fall-through` on the last rule of a state

```textextract
textextract 1

field A  `\d+`

state Start
  match `a{{A}}` then emit, fall-through
```

Input:

```text
a1
zzz
a2
```

Records:

```text
{"A": "1"}
{"A": "2"}
```

The only rule of the state fires on `a1`, emits, and hands the line on, but there is no next rule: the line is consumed and counts as matched (it is not unmatched, and it is not offered to another state). `zzz` matches nothing.

Statistics: `LinesRead` 3, `LinesUnmatched` 1, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.29 A `placeholder` item is content

```textextract
textextract 1

field L  `\S+`  collect placeholder "None"

state Start
  match `item(\s+{{L}})?` then emit
```

Input:

```text
item a
item
```

Records:

```text
{"L": ["a"]}
{"L": ["None"]}
```

On the second line the group of `L` did not take part, so the item `None` is appended. It is an item of non-empty text like any other: the pending record has content and is emitted, although nothing else was captured.

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.30 A `placeholder` item satisfies `required`

```textextract
textextract 1

field HOST  `\S+`
field TAG   `\S+`  collect required placeholder "None"

state Start
  match `host\s+{{HOST}}(\s+tag\s+{{TAG}})?` then emit
```

Input:

```text
host a tag x
host b
```

Records:

```text
{"HOST": "a", "TAG": ["x"]}
{"HOST": "b", "TAG": ["None"]}
```

For `host b` the group of `TAG` did not take part and the item `None` is appended. A list holds an item of non-empty text, so `required` is satisfied and the record is emitted.

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.31 An empty `placeholder` is neither content nor satisfies `required`

```textextract
textextract 1

field HOST  `\S+`
field TAG   `\S+`  collect required placeholder ""

state Start
  match `host\s+{{HOST}}(\s+tag\s+{{TAG}})?` then emit
  match `tag(\s+{{TAG}})?` then emit
```

Input:

```text
host a tag x
host b
tag
```

Records:

```text
{"HOST": "a", "TAG": ["x"]}
```

For `host b` the empty placeholder is appended: the record has content (`HOST`) but `TAG` holds only an empty item, so it is not satisfied and is suppressed. For the line `tag` the only thing appended is the empty placeholder: no content, so nothing is emitted and nothing is counted as suppressed.

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 1, `RecordsSuppressed` 1.

### D.32 A field with `as TYPE` converts the text it captured

Vectors D.32 to D.43 are written for format version 2 (§5, §2.5.5). In a record, a typed integer, byte count or Boolean is written
as a JSON number or Boolean, every other typed cell as its canonical text in a JSON string, and a cell without a typed value (an
empty cell, or a text that was not valid) as the text it holds (§5.3). The text of a typed cell is always the captured text.

```textextract
textextract 2

field IFACE `\S+`
field MTU   `\d+`  as int
field ADMIN `\S+`  as bool

state Start
  match `{{IFACE}}\s+{{MTU}}\s+{{ADMIN}}\s*$` then emit
```

Input:

```text
Gi0/1 1500 true
Gi0/2 9000 False
```

Records:

```text
{"IFACE": "Gi0/1", "MTU": 1500, "ADMIN": true}
{"IFACE": "Gi0/2", "MTU": 9000, "ADMIN": false}
```

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.33 A text that is not valid stays a text; one warning per field

```textextract
textextract 2

field IFACE `\S+`
field MTU   `\S+`  as int

state Start
  match `{{IFACE}}\s+{{MTU}}\s*$` then emit
```

Input:

```text
Gi0/1 1500
Gi0/3 jumbo
Gi0/4 jumbo
```

Records:

```text
{"IFACE": "Gi0/1", "MTU": 1500}
{"IFACE": "Gi0/3", "MTU": "jumbo"}
{"IFACE": "Gi0/4", "MTU": "jumbo"}
```

Diagnostics: `TX1101 0:0`.

- `TX1101 0:0` `Field 'MTU' has 2 values that are not a valid int; they stay texts, the first in record 2.`

The warning is made when the result is built (§5.2), so it has no input line. Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0.

### D.34 Strict mode fails the extraction

The template and the input of D.33, with `ExtractOptions.StrictTypes` set; the same compiled template serves D.33 and D.34.

Records: none (the extraction failed).

Diagnostics: `TX1102 0:0`.

- `TX1102 0:0` `Record 2 holds a value that is not a valid int for field 'MTU'.`

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0. The first cell that is not valid is the first in record order and then in field order.

### D.35 An empty or absent capture is not converted and not reported

```textextract
textextract 2

field IFACE `\S+`
field MTU   `\d+`  as int

state Start
  match `{{IFACE}}(\s+{{MTU}})?\s*$` then emit
```

Input:

```text
Gi0/1 1500
Gi0/2
```

Records:

```text
{"IFACE": "Gi0/1", "MTU": 1500}
{"IFACE": "Gi0/2", "MTU": ""}
```

The empty text is not content (§3.5) and has no typed value; there is no diagnostic. Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.36 `carry` and `backfill` keep the typed value; `int` and `uint` accept leading zeros

Carry:

```textextract
textextract 2

field VLAN `\d+`  as int  carry
field PORT `\S+`

at-end discard

state Start
  match `vlan\s+{{VLAN}}\s*$`
  match `port\s+{{PORT}}\s*$` then emit
```

Input:

```text
vlan 10
port a
port b
vlan 020
port c
```

Records:

```text
{"VLAN": 10, "PORT": "a"}
{"VLAN": 10, "PORT": "b"}
{"VLAN": 20, "PORT": "c"}
```

The text of the cell of the third record is `020`; its typed value is 20. Statistics: `LinesRead` 5, `LinesUnmatched` 0, `RuleMatches` 5, `RecordsEmitted` 3, `RecordsSuppressed` 0.

Backfill:

```textextract
textextract 2

field PORT  `\S+`
field TOTAL `\d+`  as uint  backfill

at-end discard

state Start
  match `port\s+{{PORT}}\s*$` then emit
  match `total\s+{{TOTAL}}\s*$`
```

Input:

```text
port a
port b
total 02
```

Records:

```text
{"PORT": "a", "TOTAL": 2}
{"PORT": "b", "TOTAL": 2}
```

A back-filled cell receives the text `02`, and its typed value follows from it. Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.37 A template set joins on the text of the key, not on the typed value

```textextract set
textextract 2

field ID   `\d+`  as int  key
field NAME `\S+`

state Start
  match `n\s+{{ID}}\s+{{NAME}}\s*$` then emit
```

```textextract set
textextract 2

field ID    `\d+`  as int  key
field COLOR `\S+`

state Start
  match `m\s+{{ID}}\s+{{COLOR}}\s*$` then emit
```

Input:

```text
n 007 a
m 7 b
```

Records:

```text
{"ID": 7, "NAME": "a", "COLOR": ""}
```

`007` and `7` are the same integer but different texts, so the rows do not join (§3.11). With `m 007 b` as the second line the record is `{"ID": 7, "NAME": "a", "COLOR": "b"}`. Diagnostics: none. Statistics (sums over the two templates): `LinesRead` 4, `LinesUnmatched` 2, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.38 A template of version 1 and a template of version 2 in one set

```textextract set
textextract 1

field ID   `\d+`  key
field NAME `\S+`

state Start
  match `n\s+{{ID}}\s+{{NAME}}\s*$` then emit
```

```textextract set
textextract 2

field ID    `\d+`  key
field SPEED `\d+`  as uint

state Start
  match `s\s+{{ID}}\s+{{SPEED}}\s*$` then emit
```

Input:

```text
n 1 a
s 1 100
```

Records:

```text
{"ID": "1", "NAME": "a", "SPEED": 100}
```

Diagnostics: none. Statistics (sums over the two templates): `LinesRead` 4, `LinesUnmatched` 2, `RuleMatches` 2, `RecordsEmitted` 2, `RecordsSuppressed` 0.

### D.39 An example passes (`CheckExamples`)

```textextract
textextract 2

field IFACE `\S+`
field MTU   `\d+`  as int

state Start
  match `{{IFACE}}\s+{{MTU}}\s*$` then emit

example "one"
  input `Gi0/1 1500`
  expect IFACE "Gi0/1", MTU 1500
```

`CheckExamples()` returns no diagnostic. The same example with `MTU "01500"` also passes: a typed field is compared by typed value (canonical text), so `01500` and `1500` are the same. With `field MAC `\S+` as mac`, the input `aa:bb:cc:dd:ee:ff` and `expect MAC "AABB.CCDD.EEFF"` pass.

### D.40 An example fails

The template of D.39 with the last line `  expect IFACE "Gi0/1", MTU 9000` (the `example` is at line 9).

`CheckExamples()` returns `TX1111 9:1`, a warning.

- `TX1111 9:1` `Example 'one': record 1, field 'MTU' expects 9000 and the input gives 1500.`

Two more failures, on the same template:

- the example with a second line `  expect IFACE "Gi0/2", MTU 1`: `TX1110 9:1`, ``Example 'one' expects 2 records and the input gives 1.``
- `CheckExamples` with `MaxRecords = 1` and, in place of the example `one`, an example `two` (also at line 9) whose input gives two records: `TX1112 9:1`, ``Example 'two': the extraction failed with TX1004.``

An example whose extraction fails does not also report TX1110 or TX1111. `Parse` never reports any of the three: a template with a failing example is a valid template.

### D.41 Two examples, one of which fails: one diagnostic per failed example

The template of D.39 followed by a second example at line 12:

```textextract
example "two"
  input `Gi0/2 2`
  expect IFACE "Gi0/2", MTU 3
```

`CheckExamples()` returns exactly one diagnostic, for the second example: `TX1111 12:1`, ``Example 'two': record 1, field 'MTU' expects 3 and the input gives 2.`` Each failing example gives its own diagnostic, and the examples are checked in the order of the file.

### D.42 Typed texts: the valid and the invalid texts of every type

Each line of a fence is a text that a field declared `as TYPE` captures; the text is written in double quotes, so that a space at its start or end is visible. A line `valid "TEXT" "CANONICAL"` gives the typed value with that canonical text (§5.1). A line `invalid "TEXT"` is not valid: the cell stays the text, one warning TX1101 reports it, and under `StrictTypes` it fails the extraction with TX1102. No text is trimmed, and the empty text is never converted.

#### Y.int

```text
valid   "0"                    "0"
valid   "7"                    "7"
valid   "-12"                  "-12"
valid   "007"                  "7"
valid   "+5"                   "5"
valid   "-0"                   "0"
valid   "+0"                   "0"
valid   "-007"                 "-7"
valid   "9223372036854775807"  "9223372036854775807"
valid   "-9223372036854775808" "-9223372036854775808"
invalid "9223372036854775808"
invalid "-9223372036854775809"
invalid "1,234"
invalid "1.50"
invalid "1e3"
invalid "0x1F"
invalid "--1"
invalid "+-1"
invalid "+"
invalid "-"
invalid "NaN"
invalid "true"
invalid " 5"
invalid "5 "
invalid "5_0"
```

#### Y.uint

```text
valid   "0"                    "0"
valid   "4294967297"           "4294967297"
valid   "007"                  "7"
valid   "00"                   "0"
valid   "18446744073709551615" "18446744073709551615"
invalid "-1"
invalid "+1"
invalid "18446744073709551616"
invalid "1.0"
invalid "1,000"
invalid " 1"
invalid "1 "
invalid "0x10"
```

#### Y.bool

```text
valid   "true"     "true"
valid   "TRUE"     "true"
valid   "True"     "true"
valid   "tRuE"     "true"
valid   "yes"      "true"
valid   "Yes"      "true"
valid   "on"       "true"
valid   "ON"       "true"
valid   "enabled"  "true"
valid   "Enabled"  "true"
valid   "false"    "false"
valid   "False"    "false"
valid   "FALSE"    "false"
valid   "no"       "false"
valid   "NO"       "false"
valid   "off"      "false"
valid   "Off"      "false"
valid   "disabled" "false"
valid   "DISABLED" "false"
invalid "1"
invalid "0"
invalid "t"
invalid "y"
invalid "n"
invalid "up"
invalid "down"
invalid "null"
invalid "truee"
invalid " true"
invalid "true "
invalid "enable"
invalid "disable"
```

#### Y.ipv4

```text
valid   "192.0.2.1"       "192.0.2.1"
valid   "0.0.0.0"         "0.0.0.0"
valid   "255.255.255.255" "255.255.255.255"
valid   "10.0.0.10"       "10.0.0.10"
valid   "1.2.3.4"         "1.2.3.4"
invalid "192.0.2"
invalid "1.2.3"
invalid "1.2.3."
invalid "1.2.3.4.5"
invalid "256.0.0.1"
invalid "01.2.3.4"
invalid "192.0.2.01"
invalid "1.2.3.00"
invalid "::1"
invalid " 1.2.3.4"
invalid "1.2.3.4 "
invalid "1..3.4"
invalid "1.2.3.-4"
invalid "a.b.c.d"
invalid "1.2.3.4/24"
invalid "1.2.3.+4"
invalid "0x1.2.3.4"
```

#### Y.ipv6

```text
valid   "2001:db8::1"                             "2001:db8::1"
valid   "2001:0DB8:0000:0000:0000:0000:0000:0001" "2001:db8::1"
valid   "::"                                      "::"
valid   "::1"                                     "::1"
valid   "fe80::1"                                 "fe80::1"
valid   "FE80::1"                                 "fe80::1"
valid   "1:2:3:4:5:6:7:8"                         "1:2:3:4:5:6:7:8"
valid   "2001:db8:0:0:1:0:0:1"                    "2001:db8::1:0:0:1"
valid   "1:0:0:2:0:0:0:3"                         "1:0:0:2::3"
valid   "1:0:2:0:3:0:4:0"                         "1:0:2:0:3:0:4:0"
valid   "2001:db8::"                              "2001:db8::"
valid   "0:0:0:0:0:0:0:0"                         "::"
valid   "1:0:0:0:0:0:0:0"                         "1::"
valid   "1:2:3:4:5:6:7::"                         "1:2:3:4:5:6:7:0"
valid   "1::3:4:5:6:7:8"                          "1:0:3:4:5:6:7:8"
valid   "::ffff:192.0.2.1"                        "::ffff:192.0.2.1"
valid   "::FFFF:C000:201"                         "::ffff:192.0.2.1"
valid   "64:ff9b::192.0.2.33"                     "64:ff9b::c000:221"
invalid "2001:db8::1::2"
invalid "2001:db8:::1"
invalid "fe80::1%eth0"
invalid "2001:db8::/32"
invalid "12345::1"
invalid "g::1"
invalid "1:2:3:4:5:6:7"
invalid "1:2:3:4:5:6:7:8:9"
invalid ":1:2:3:4:5:6:7"
invalid "1:2:3:4:5:6:7:"
invalid ":1"
invalid "1:"
invalid "::1.2.3"
invalid "::ffff:192.0.2.01"
invalid " ::1"
invalid "::1 "
invalid "1:2:3:4:5:6:7:8::"
```

#### Y.mac

```text
valid   "aa:bb:cc:dd:ee:ff" "aa:bb:cc:dd:ee:ff"
valid   "AA-BB-CC-DD-EE-FF" "aa:bb:cc:dd:ee:ff"
valid   "aabb.ccdd.eeff"    "aa:bb:cc:dd:ee:ff"
valid   "AABB.CCDD.EEFF"    "aa:bb:cc:dd:ee:ff"
valid   "00:1A:2b:3C:4d:5E" "00:1a:2b:3c:4d:5e"
invalid "aa:bb:cc:dd:ee"
invalid "aa:bb-cc:dd-ee:ff"
invalid "aabbccddeeff"
invalid "aa:bb:cc:dd:ee:fg"
invalid "a:b:c:d:e:f"
invalid "aabb.ccdd"
invalid "aa:bb:cc:dd:ee:ff:00"
invalid "aa.bb.cc.dd.ee.ff"
invalid "aabb:ccdd:eeff"
invalid " aa:bb:cc:dd:ee:ff"
```

#### Y.duration

```text
valid   "00:12:44"   "00:12:44"
valid   "0:00:01"    "00:00:01"
valid   "00:00:00"   "00:00:00"
valid   "1:05:00"    "01:05:00"
valid   "100:00:00"  "4.04:00:00"
valid   "1w2d"       "9.00:00:00"
valid   "1w"         "7.00:00:00"
valid   "3d04h"      "3.04:00:00"
valid   "1h30m"      "01:30:00"
valid   "5m30s"      "00:05:30"
valid   "90s"        "00:01:30"
valid   "0s"         "00:00:00"
valid   "250ms"      "00:00:00.2500000"
valid   "1m30s500ms" "00:01:30.5000000"
valid   "5m5ms"      "00:05:00.0050000"
invalid "12:44"
invalid "1:5:00"
invalid "01:2:03"
invalid "0:60:00"
invalid "0:00:60"
invalid "1:00:00:00"
invalid "1d2w"
invalid "1d1d"
invalid "2m1h"
invalid "5 m"
invalid "1 h"
invalid "-1h"
invalid "1.5h"
invalid "1h30"
invalid "ms"
invalid "d"
invalid "1H"
invalid "9999999999:00:00"
invalid "99999999999d"
```

#### Y.bytes

```text
valid   "0"                    "0"
valid   "512"                  "512"
valid   "1500"                 "1500"
valid   "007"                  "7"
valid   "512B"                 "512"
valid   "0 B"                  "0"
valid   "10K"                  "10240"
valid   "10 KB"                "10240"
valid   "10KiB"                "10240"
valid   "2M"                   "2097152"
valid   "2 MiB"                "2097152"
valid   "1G"                   "1073741824"
valid   "1GiB"                 "1073741824"
valid   "1TB"                  "1099511627776"
valid   "18446744073709551615" "18446744073709551615"
valid   "16777215T"            "18446742974197923840"
invalid "1.5G"
invalid "10k"
invalid "10 kb"
invalid "10 PB"
invalid "K"
invalid "-1"
invalid "+1"
invalid "10  K"
invalid "10 K B"
invalid "1,024"
invalid "18446744073709551616"
invalid "16777216T"
invalid "18014398509481984T"
invalid " 10"
invalid "10 "
```

### D.43 A template set: each template converts its own result

```textextract set
textextract 1

field ID   `\d+`  key
field NAME `\S+`

state Start
  match `n\s+{{ID}}\s+{{NAME}}\s*$` then emit
```

```textextract set
textextract 2

field ID    `\d+`  key
field SPEED `\S+`  as uint

state Start
  match `s\s+{{ID}}\s+{{SPEED}}\s*$` then emit
```

The two templates are named `t1` and `t2` in the set.

Input:

```text
n 1 a
s 1 100
s 9 fast
```

Records:

```text
{"ID": "1", "NAME": "a", "SPEED": 100}
```

Diagnostics: `TX1101 0:0`, with `Source` `t2`.

- `t2: TX1101 0:0` `Field 'SPEED' has 1 values that are not a valid uint; they stay texts, the first in record 2.`

The second template converts its own records before the join (§3.11): `fast` is the second of its two records, which the join drops because no row of the first template has the key `9`, and it is still reported, with the number of the record in the result of its own template. Statistics (sums over the two templates): `LinesRead` 6, `LinesUnmatched` 3, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0.

With `ExtractOptions.StrictTypes` the same set fails: `Succeeded` is false, `Records` is empty, and the only diagnostic is `t2: TX1102 0:0` ``Record 2 holds a value that is not a valid uint for field 'SPEED'.`` The statistics are those above: the failing template is counted.

## Appendix E: diagnostic test vectors

Complete inputs, with the exact diagnostics they produce, for the examples of §6, for the error-recovery model of §6.1.1, for
the run-time limits of §7 and for the importer of [converter §3](converter-spec.md#3-the-importer). They are normative like the vectors of Appendix D, and each lists *all*
diagnostics of its input, so that cascades are part of the vector.

Conventions, so that a test project can extract the vectors mechanically:

- A vector is a heading `#### E.<id>`: the code it illustrates (a suffix `.a`, `.b`... distinguishes variants), or a name
  for a scenario (`RECOVERY-1`.., `SCREEN-1`, `SETRUN-1`.., `LIBRARY-1`.., `BOM-1`, `NAMES-1`, `SCAN-1`.., `IMPORT-1`..,
  `IMPORT-ORDER-1`.., `GOLDEN-TEMPLATE`, `GOLDEN-INDEX`, `VERSION-1`.., `PIN-1`.., `TYPE-1`.., `EXAMPLE-1`.., `FLIP-1`).
- Fences: `textextract` is a template; `textextract set` a template of a set, in order; `textextract source:NAME` the text
  that a library's template source returns for the name `NAME` (and `null` for every other name); `catalog` a catalog;
  `legacy` and `legacy-index` legacy inputs; `text` an input (`text escaped` holds it on one line, with `\r`, `\n`, `\t` and
  `\\` standing for carriage return, line feed, tab and backslash; it has a final line feed only when it ends with `\n`);
  `converted` the exact expected text of a conversion. A fence whose info string has the word `markers` uses `<SP>` and `<TAB>` for a space and a tab (they would not survive
  in a document). In every fence of this appendix `<NUL>` stands for the character U+0000 and `<BOM>` for U+FEFF. A fence
  holds its lines each ended by LF.
- `Options:` lists the option values that differ from the defaults, as `Name = value`: limits of `TemplateLimits`,
  `ExtractLimits` or `CatalogOptions`; `MatchTimeout`; for the importer vectors `IncludeNotice = false` (the notice is
  not the point of the vector) unless the vector says otherwise, and `Limits.X` or `CatalogLimits.X` for a limit of the
  importer's options. A limit of 1 is used where a count must be exceeded.
- `Diagnostics:` is the full list of the diagnostics of the result, in the order returned, each as `CODE line:column`
  (`Line` and `Column` of §6.1). A `(Source X)` marks the `Source` of a set or library diagnostic. For an extraction the
  list is the diagnostics of the `ExtractResult`; for a template, catalog or conversion it is the list of the parse or
  conversion result (for a conversion that succeeded, the importer's own diagnostics are followed by those of the
  verification parse, whose positions refer to the converted text).
- Where a message is shown it is exact. Run-time vectors also list the five statistics.
- The other lines of a vector have one form each: `Names: ...` is the `templateNames` argument of `Create`, in order, or says
  that no names are given; `Input given as a TextReader`, alone or at the end of the `Options:` line, means
  that the input is delivered to the reader form of `Extract` (a set: the reader form of the set) and not as a string;
  `Find(PLATFORM, COMMAND)` is the library call, followed by `Succeeded true|false` and, when the set was built, its name;
  `Read-time diagnostics of the template:` is the diagnostics of `Parse` for the vector's template, in the same form as
  `Diagnostics:`; `Result:` says whether the call succeeded and whether `Records` or `Text` is then empty or null. A bullet
  that pairs a code with a message gives the exact message of the diagnostic at that place of the list.
- Further forms. `Text: empty.` stands for the fence of a vector whose text is the empty string (no character at all, not even
  a line terminator). A `Records:` line is followed by a fence (info `text`) with the expected records, one JSON object per
  line as in Appendix D; in such a vector the first `text` fence is the input and the second one the records. A library
  vector can list `Calls, in order:`, each as ``- `Call`: `Succeeded` true|false, diagnostics ...`` (the diagnostics as in a
  `Diagnostics:` line, `none` if there are none; for a lookup, `, the set is named N` follows `Succeeded true`) or, for a call
  during which the source throws, `the source throws; the exception reaches the caller (no result)`; a sentence before the list
  names the template for which the source throws on its first call; the line `Names the source received, in order:` lists the
  names with which the template source was called, the throwing call included. `(Source "")` marks a `Source` that is the
  empty text. `Lines read from the reader: N.` gives the number of lines that were taken from the reader before the call
  ended, for a reader that hands out one line for each read (after a TX1002 the rest of the reader is unread).
- Three vectors, E.TX1005, E.SCREEN-1 and E.SCREEN-2, depend on how the platform's regex engine behaves under a timeout; they were
  checked on the target platform. All others are independent of the regex engine except that the regular expressions in
  them must be accepted or refused as stated.

### E.1 Reading a template

#### E.TX0001

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
```

Options: `MaxTemplateChars = 20`.

Diagnostics: `TX0001 1:1`.

#### E.TX0002.a

```textextract
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0002 1:1`.

#### E.TX0002.b

Text: empty.

Diagnostics: `TX0002 1:1`, `TX0109 1:1`, `TX0204 1:1`.

Empty text: a missing header, no field and no state.

#### E.TX0002.c

```textextract
field OK `y`
textextract 1
state S
  match `{{OK}}`
```

Diagnostics: `TX0002 1:1`.

A header that comes later is still accepted: no TX0009.

#### E.TX0003.a

```textextract
textextract 4
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

#### E.TX0003.b

```textextract
textextract
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:12`.

A missing version: the position is the first column after the keyword.

#### E.TX0003.c

```textextract
textextract `1`
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` ``Format version '`1`' is not supported; this engine reads versions 1 to 3.``

A version written as a literal is not the word `1`; the message shows the token as written, delimiters included.

#### E.TX0004

```textextract
textextract 1
field OK `y`
field A = `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0004 3:9`.

#### E.TX0004.b

```textextract
textextract 1
field OK `y`
field A `😀` =
state S
  match `{{OK}}`
```

Diagnostics: `TX0004 3:14`.

- `TX0004 3:14` `Unexpected character '=' (U+003D); patterns go in backticks and strings in double quotes.`

Columns count UTF-16 units: the supplementary character U+1F600 inside the literal takes two, so the `=` is at column 14.

#### E.TX0004.c

```textextract
textextract 1
field OK `y`
field 😀 `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0004 3:7`.

- `TX0004 3:7` `Unexpected character '😀' (U+1F600); patterns go in backticks and strings in double quotes.`

A supplementary character is one character: it is shown whole, with all the digits of its code point.

#### E.TX0004.d

```textextract
textextract 1
field OK `y`
field A <NUL> `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0004 3:9`.

- `TX0004 3:9` `Unexpected character '?' (U+0000); patterns go in backticks and strings in double quotes.`

A control character is shown as `?`.

#### E.TX0005

```textextract
textextract 1
field OK `y`
field A `x<NUL>y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0005 3:11`.

`<NUL>` stands for the character U+0000.

#### E.TX0005.b

```textextract
textextract 1
field OK `y`
field A `x<NUL>
state S
  match `{{OK}}`
```

Diagnostics: `TX0005 3:11`.

The literal is never closed, but the control character is met first when the line is read from left to right: TX0005, not TX0006.

#### E.TX0006

```textextract
textextract 1
field OK `y`
field A `x
state S
  match `{{OK}}`
```

Diagnostics: `TX0006 3:9`.

#### E.TX0007

```textextract
textextract 1
field OK `y`
field A `x` collect placeholder "None
state S
  match `{{OK}}`
```

Diagnostics: `TX0007 3:33`.

#### E.TX0008

```textextract
textextract 1
field OK `y`
field A `x` collect placeholder "a\nb"
state S
  match `{{OK}}`
```

Diagnostics: `TX0008 3:35`.

#### E.TX0008.b

```textextract
textextract 1
field OK `y`
field A `x` collect placeholder "a\nb
state S
  match `{{OK}}`
```

Diagnostics: `TX0008 3:35`.

The string is never closed, but the bad escape is met first: TX0008, not TX0007.

#### E.TX0009

```textextract
textextract 1
textextract 1
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0009 2:1`.

#### E.TX0010

```textextract
textextract 1
field OK `y`
`x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0010 3:1`.

#### E.TX0010.v2

```textextract
textextract 2
field OK `y`
`x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0010 3:1`.

- `TX0010 3:1` `A line must start with a keyword: textextract, field, at-end, state, match.`

The list of keywords is the same under both headers: `example`, `input` and `expect` are not in it.

#### E.TX0011

```textextract
textextract 1
field OK `y`
feild A `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0011 3:1`.

#### E.TX0012.a

```textextract
textextract 1
field OK `y`
at-end emit extra
state S
  match `{{OK}}`
```

Diagnostics: `TX0012 3:13`.

The directive takes effect: the template has `at-end emit`.

#### E.TX0012.b

```textextract
textextract 1
field OK `y`
field A `x` collect "text"
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0012 3:21`.

A string that does not follow `placeholder` ends the scan of the options; the field stays declared.

#### E.TX0012.c

```textextract
textextract 1
field OK `y`
field A `x` collect `y`
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0012 3:21`.

A pattern where an option is expected ends the scan of the options; the field stays declared.

#### E.TX0012.d

```textextract
textextract 1
field OK `y`
field A `x` collect, carry
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0012 3:20`.

A comma where an option is expected: the scan stops there, so `carry` is not read.

#### E.TX0101

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
field B `y`
```

Diagnostics: `TX0101 5:1`.

#### E.TX0102

```textextract
textextract 1
field OK `y`
field A
state S
  match `{{OK}}`
```

Diagnostics: `TX0102 3:1`.

#### E.TX0103

```textextract
textextract 1
field OK `y`
field 1A `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0103 3:7`.

#### E.TX0103.b

```textextract
textextract 1
field OK `y`
field nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn `y`
field nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn `y`
state S
  match `{{OK}}{{nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn}}`
```

Diagnostics: `TX0103 4:7`.

The default limit is 64 characters: the field of 64 characters is accepted (and used by the rule), the one of 65 is rejected. The rejected field is unreferenced; a reference to it would be TX0306.

#### E.TX0104

```textextract
textextract 1
field OK `y`
field ok `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0104 3:7`.

#### E.TX0105

```textextract
textextract 1
field OK `y`
field A `x` filldown
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0105 3:13`.

The field stays declared, so the rule that uses it is fine.

#### E.TX0106

```textextract
textextract 1
field OK `y`
field A `x` carry carry
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0106 3:19`.

#### E.TX0106.b

```textextract
textextract 1
field OK `y`
field A `x` collect placeholder "a" placeholder "b"
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0106 3:37`.

The repeated `placeholder` is ignored together with its string: nothing else is reported.

#### E.TX0107

```textextract
textextract 1
field OK `y`
field A `x` collect placeholder
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0107 3:21`.

#### E.TX0107.b

```textextract
textextract 1
field OK `y`
field A `x` collect placeholder placeholder "None"
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0107 3:21`.

The first `placeholder` has no string right after it and is ignored: it is not recorded, so the second is not a repetition (no TX0106) and takes effect.

#### E.TX0108.a

```textextract
textextract 1
field OK `y`
field A `x` backfill required
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0108 3:13`.

#### E.TX0108.b

```textextract
textextract 1
field OK `y`
field A `x` collect backfill required key
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0108 3:21`, `TX0108 3:21`, `TX0108 3:21`, `TX0108 3:39`.

- `TX0108 3:21` `'backfill' cannot be combined with 'collect'.`
- `TX0108 3:21` `'backfill' cannot be combined with 'required'.`
- `TX0108 3:21` `'backfill' cannot be combined with 'key'.`
- `TX0108 3:39` `'key' cannot be combined with 'collect'.`

Several pairs: one diagnostic per pair, at the option named first. Diagnostics with the same line, column and code keep the order in which the checks run: here `backfill` is checked against `collect`, `required`, `key` (in that order), then `key` against `collect`.

#### E.TX0108.c

```textextract
textextract 1
field OK `y`
field A `x` placeholder "None"
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0108 3:13`.

- `TX0108 3:13` `'placeholder' can only be used together with 'collect'.`

`placeholder` without `collect`: the position is `placeholder` and the message has its own wording.

#### E.TX0109

```textextract
textextract 1
state S
  match `x`
```

Diagnostics: `TX0109 1:1`.

#### E.TX0110

```textextract
textextract 1
field OK `y`
field A `x`
state S
  match `{{OK}}{{A}}`
```

Options: `MaxFields = 1`.

Diagnostics: `TX0110 3:1`.

Reading stops at the second field: nothing after it is examined (the unused-field check does not run).

#### E.TX0111

```textextract
textextract 1
field OK `y`
field emit `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0111 3:7`.

#### E.TX0112

```textextract
textextract 1
field OK `y`
field A `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0112 3:7`.

#### E.TX0113

```textextract
textextract 1
field OK `y`
field A ``
state S
  match `{{OK}}{{A}}`
```

Diagnostics: `TX0113 3:9`.

The field is accepted, so the reference in the rule resolves; no TX0301 follows.

#### E.TX0114

```textextract
textextract 1
field OK `y`
at-end keep
state S
  match `{{OK}}`
```

Diagnostics: `TX0114 3:1`.

#### E.TX0115

```textextract
textextract 1
field OK `y`
at-end emit
at-end discard
state S
  match `{{OK}}`
```

Diagnostics: `TX0115 4:1`.

#### E.TX0115.b

```textextract
textextract 1
field OK `y`
at-end emit
at-end discard extra
state S
  match `{{OK}}`
```

Diagnostics: `TX0115 4:1`.

Extra tokens are reported only for a directive that takes effect: the second `at-end` is dropped with TX0115 alone.

#### E.TX0201

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
state
```

Diagnostics: `TX0201 5:1`.

#### E.TX0202

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
state Bad-Name
  match `{{OK}}`
```

Diagnostics: `TX0202 5:7`.

The rules under a rejected state header are read and checked normally.

#### E.TX0202.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
state nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn
  match `{{OK}}`
```

Diagnostics: `TX0202 5:7`.

A state name of 65 characters: more than 64. The rule under the rejected header is read and checked normally.

#### E.NAMES-1

```textextract
textextract 1
field OK `y`
state 80211n
  match `{{OK}}` then goto nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn
state nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn
  match `{{OK}}`
```

Diagnostics: none.

A state name may start with a digit, and a name of exactly 64 characters is accepted.

#### E.TX0203

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
state S
  match `{{OK}}`
```

Diagnostics: `TX0203 5:7`.

#### E.TX0204

```textextract
textextract 1
field OK `y`
```

Diagnostics: `TX0204 1:1`, `TX0112 2:7`.

#### E.TX0205

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
state T
  match `{{OK}}`
```

Options: `MaxStates = 1`.

Diagnostics: `TX0205 5:1`.

Reading stops at the second state; nothing after it is examined (state T would otherwise be reported unreachable).

#### E.TX0206

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
state Orphan
  match `{{OK}}`
```

Diagnostics: `TX0206 5:7`.

#### E.TX0206.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
state T
  match `{{OK}}` then goto T
```

Diagnostics: none.

A `goto` of the state itself counts as a goto to the state: no warning (the check is about declarations, not reachability).

#### E.TX0210

```textextract
textextract 1
field OK `y`
match `{{OK}}`
state S
  match `{{OK}}`
```

Diagnostics: `TX0210 3:1`.

#### E.TX0211

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match
```

Diagnostics: `TX0211 5:3`.

#### E.TX0212

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` emit
```

Diagnostics: `TX0212 5:18`.

#### E.TX0213.a

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then record
```

Diagnostics: `TX0213 5:23`.

#### E.TX0213.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then
```

Diagnostics: `TX0213 5:18`.

`then` with nothing after it: the position is `then`.

#### E.TX0213.c

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then `x`
```

Diagnostics: `TX0213 5:23`.

- `TX0213 5:23` ``Unknown action '`x`'; actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort.``

A literal where an action is expected: the message shows it as written.

#### E.TX0214

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then goto
```

Diagnostics: `TX0214 5:23`.

#### E.TX0215.a

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then emit,
```

Diagnostics: `TX0215 5:27`.

A trailing comma: the position is the comma.

#### E.TX0215.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then emit goto S
```

Diagnostics: `TX0215 5:28`.

A missing comma: the position is the second action.

#### E.TX0215.c

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then emit,, stop
```

Diagnostics: `TX0215 5:28`.

A doubled comma: the position is the second comma.

#### E.TX0216

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then emit, reset
```

Diagnostics: `TX0216 5:29`.

#### E.TX0217

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then emit, abort
```

Diagnostics: `TX0217 5:3`.

#### E.TX0218

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}`
```

Options: `MaxRules = 1`.

Diagnostics: `TX0218 5:3`.

#### E.TX0219

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}`
```

Options: `MaxRulesPerState = 1`.

Diagnostics: `TX0219 5:3`.

#### E.TX0220

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}` then goto Nowhere
```

Diagnostics: `TX0220 4:28`.

#### E.TX0220.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}(` then goto Nowhere
```

Diagnostics: `TX0301 5:9`, `TX0220 5:29`.

The `goto` check and the pattern checks of a rule are independent: both are reported, in position order.

#### E.TX0301.a

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}(`
```

Diagnostics: `TX0301 5:9`.

#### E.TX0301.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `a)|(b`
```

Diagnostics: `TX0301 5:9`.

Unbalanced parentheses are rejected because the literal must compile on its own: wrapped in the anchor it would compile and the second alternative would no longer be anchored.

#### E.TX0301.c

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `(?#{{OK}}`
```

Diagnostics: `TX0301 5:9`.

On its own the literal is a valid comment group; but in the expanded pattern the comment swallows the group of `OK`, so the rule would never capture it: rejected.

#### E.TX0302

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
```

Options: `MaxPatternChars = 5`.

Diagnostics: `TX0112 2:7`, `TX0302 4:9`.

The rule literal `{{OK}}` has 6 characters. The rule is not scanned, so `OK` is also reported unused.

#### E.TX0302.b

```textextract
textextract 1
field A `abcdef`
state S
  match `{{A}}`
```

Options: `MaxPatternChars = 5`.

Diagnostics: `TX0302 2:9`.

The field pattern has 6 characters; the rule literal `{{A}}` has 5. The field is accepted and the rule that uses it is scanned but not expanded: no other diagnostic.

#### E.TX0303

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
```

Options: `MaxExpandedPatternChars = 3`.

Diagnostics: `TX0303 4:9`.

The expanded text is `(?<OK>y)`, 8 characters.

#### E.TX0304.a

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `(?<extra>y){{OK}}`
```

Diagnostics: `TX0304 5:9`.

#### E.TX0304.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `(?<OK>y){{OK}}`
```

Diagnostics: `TX0304 5:9`.

The name of the author-written group does not matter, not even when it equals a referenced field.

#### E.TX0305

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}} {{ 1 }}`
```

Diagnostics: `TX0305 5:9`.

#### E.TX0305.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{1A}}`
```

Diagnostics: `TX0305 5:9`.

A name that does not start with a letter or underscore is not a field name shape: malformed, not unknown.

#### E.SCAN-1

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `[{{]`
```

Diagnostics: none.

Inside a character class `{{` is an ordinary pair of characters: it is not a reference, malformed or otherwise.

#### E.SCAN-2

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `[]{{OK}}]`
  match `[^]{{OK}}]`
```

Diagnostics: none.

A `]` that comes first in a class (after an optional `^`) is a member, not the end: both classes run on to the second `]`, so `{{OK}}` inside them is not a reference. The field is used by the rule of the base template.

#### E.TX0306.a

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}} {{MISSING}}`
```

Diagnostics: `TX0306 5:9`.

#### E.TX0306.b

```textextract
textextract 1
field Vlan `\d+`
state S
  match `{{VLAN}}`
```

Diagnostics: `TX0112 2:7`, `TX0306 4:9`.

References are case-sensitive; the field `Vlan` is then also unused.

#### E.TX0306.c

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA}}`
```

Diagnostics: `TX0306 5:9`.

- `TX0306 5:9` `Field 'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA...' is not declared.`

A well-formed name that is too long to be a field name is unknown; the name in the message is cut to 64 characters.

#### E.TX0307

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}} {{OK}}`
```

Diagnostics: `TX0307 5:9`.

#### E.TX0308

```textextract
textextract 1
field OK `y`
field B `{{OK}}`
state S
  match `{{OK}}{{B}}`
```

Diagnostics: `TX0308 3:9`.

#### E.TX0309

```textextract
textextract 1
field OK `y`
field B `(x`
state S
  match `{{OK}}{{B}}`
```

Diagnostics: `TX0309 3:9`.

The rule that uses `B` is scanned but not expanded: there is no TX0301 cascade.

#### E.TX0310

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}(?=\s)`
```

Diagnostics: `TX0310 5:9`.

#### E.TX0310.b

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}(?#a(?=b)`
```

Diagnostics: `TX0310 5:9`.

The scan for unsupported constructs knows nothing of regular-expression comments: the `(?=` inside the comment is reported, and the rule runs without a screen.

#### E.BOM-1

```textextract
<BOM>textextract 4
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

`<BOM>` stands for the character U+FEFF. A leading byte-order mark is ignored: the columns of the first line count from the character after it.

#### E.FLIP-1

This vector is a procedure over data and has no fence. It applies to every template of the bundle, which are enumerated through
the catalogs of the bundle (one in each folder) and the source that their libraries read with, never through a folder,
because the location of a bundle can change; the templates that the curated fixtures reach are among them.

1. Read the template text as it is. Result A.
2. Replace the header line `textextract 1` by `textextract 2` and nothing else. Result B.

A and B are the same in everything but the format version of the template: `Succeeded`, every diagnostic (code, severity, line,
column and message), the fields (name, pattern, every option), the key field names, the states, the rules (patterns after
expansion, actions, targets), the end-of-input policy and the rule counts. The extraction of every curated fixture by B gives
the records that A gives. B is compared with a committed dump of A, taken before the engine read version 2; the dump holds no
version line. The flip applies to templates that are valid in version 1: for a template that is invalid, the diagnostics may
differ, in the wording of TX0105 (§6.2) and in the code of a line that uses `as`, `example`, `input` or `expect`, which version 1
reads as an unknown option or keyword and version 2 reads as a type annotation or an example block.

#### E.VERSION-1

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: none.

A header of version 1 is accepted: no diagnostics, `FormatVersion` is 1.

#### E.VERSION-2

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: none.

A header of version 2 is accepted: no diagnostics, `FormatVersion` is 2.

#### E.VERSION-3

```textextract
textextract 4
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '4' is not supported; this engine reads versions 1 to 3.`

The version after the range is refused.

#### E.VERSION-4

```textextract
textextract 0
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '0' is not supported; this engine reads versions 1 to 3.`

Versions are counted from 1.

#### E.VERSION-5

```textextract
textextract 02
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '02' is not supported; this engine reads versions 1 to 3.`

`02` is a word but not the plain decimal word `2`.

#### E.VERSION-6

```textextract
textextract `2`
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` ``Format version '`2`' is not supported; this engine reads versions 1 to 3.``

A pattern literal is not the word `2`; the message shows the token as written, delimiters included.

#### E.VERSION-7

```textextract
textextract `1`
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` ``Format version '`1`' is not supported; this engine reads versions 1 to 3.``

As E.TX0003.c with the message of the range reader.

#### E.VERSION-8

```textextract
textextract
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:12`.

- `TX0003 1:12` `Format version '' is not supported; this engine reads versions 1 to 3.`

A missing version: the position is the first column after the keyword.

#### E.VERSION-9.a

```textextract
textextract 10
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '10' is not supported; this engine reads versions 1 to 3.`

#### E.VERSION-9.b

```textextract
textextract 1a
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '1a' is not supported; this engine reads versions 1 to 3.`

#### E.VERSION-9.c

```textextract
textextract one
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version 'one' is not supported; this engine reads versions 1 to 3.`

#### E.VERSION-9.d

```textextract
textextract -1
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '-1' is not supported; this engine reads versions 1 to 3.`

#### E.VERSION-9.e

```textextract
textextract "2"
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '"2"' is not supported; this engine reads versions 1 to 3.`

A string literal is not the word `2` either.

#### E.VERSION-10

```textextract
textextract 2.0
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0004 1:14`, `TX0002 2:1`.

`.` is not a character of a template (a lexical error, the line is dropped), so the header line does not count and the first directive that remains is `field`. In a catalog `1.0` is one word and is TX2011.

#### E.VERSION-11

```textextract
<BOM>textextract 4
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`.

- `TX0003 1:13` `Format version '4' is not supported; this engine reads versions 1 to 3.`

`<BOM>` stands for the character U+FEFF. A leading byte-order mark is ignored: the columns of the first line count from the character after it.

#### E.VERSION-12

```textextract
<BOM>textextract 2
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: none.

A leading byte-order mark before the header of version 2.

#### E.VERSION-13

```textextract
textextract 4
include common
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`, `TX0011 2:1`.

The rest of a text after a refused header is read by the rules of version 1.

#### E.VERSION-14

```textextract
textextract 4
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0003 1:13`, `TX0105 3:15`, `TX0105 3:18`.

- `TX0003 1:13` `Format version '4' is not supported; this engine reads versions 1 to 3.`
- `TX0105 3:15` `'as' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`
- `TX0105 3:18` `'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`

A refused header does not switch the words of version 2 on: the option `as` is unknown and so is the word after it.

#### E.VERSION-15

```textextract
example "e"
textextract 2
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0002 1:1`, `TX0011 1:1`.

A header that is not the first directive is accepted (as E.TX0002.c), and the version in force starts after it; the line before it was read by the rules of version 1, where `example` is an unknown keyword.

#### E.VERSION-16.a

```textextract
textextract 2
textextract 1
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0009 2:1`.

- `TX0009 2:1` `The header 'textextract 2' appears more than once.`

`<header>` is the first header line as written. The version in force stays 2: the second header line is dropped.

#### E.VERSION-16.b

```textextract
textextract 1
textextract 2
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0009 2:1`.

- `TX0009 2:1` `The header 'textextract 1' appears more than once.`

#### E.VERSION-16.c

```textextract
textextract 4
textextract 2
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0003 1:13`, `TX0009 2:1`.

- `TX0003 1:13` `Format version '4' is not supported; this engine reads versions 1 to 3.`
- `TX0009 2:1` `The header 'textextract 4' appears more than once.`

#### E.VERSION-16.d

```textextract
textextract 2 extra
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0012 1:15`.

- `TX0012 1:15` `Unexpected 'extra'; the line should end here.`

The header takes effect: version 2 is in force.

#### E.VERSION-16.e

```textextract
textextract 2
textextract 1
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0009 2:1`.

- `TX0009 2:1` `The header 'textextract 2' appears more than once.`

The second header changes nothing: version 2 stays in force, so `as` is an option.

#### E.VERSION-16.f

```textextract
textextract 1
textextract 2
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0009 2:1`, `TX0105 4:15`, `TX0105 4:18`.

- `TX0009 2:1` `The header 'textextract 1' appears more than once.`
- `TX0105 4:15` `'as' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`
- `TX0105 4:18` `'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`

Version 1 stays in force, so `as` is an unknown option.

#### E.VERSION-17

```textextract
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0002 1:1`.

- `TX0002 1:1` `The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.`

The message of a missing header names every version.

#### E.PIN-1

```textextract
textextract 1
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0105 3:15`, `TX0105 3:18`.

- `TX0105 3:15` `'as' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`
- `TX0105 3:18` `'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`

Under header 1 the option `as` is unknown, and so is the word after it. The field is accepted and the scan goes on. Unchanged by version 2.

#### E.PIN-2

```textextract
textextract 1
field OK `y`
field N `\d+` type int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0105 3:15`, `TX0105 3:20`.

- `TX0105 3:15` `'type' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`
- `TX0105 3:20` `'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder.`

`type` is reserved and has no meaning in either version.

#### E.PIN-3

```textextract
textextract 1
example "e"
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0011 2:1`.

- `TX0011 2:1` `Unknown keyword 'example'.`

Under header 1, `example` at the start of a line is an unknown keyword, as before.

#### E.PIN-4.a

```textextract
textextract 1
input `y`
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0011 2:1`.

- `TX0011 2:1` `Unknown keyword 'input'.`

#### E.PIN-4.b

```textextract
textextract 1
expect OK "y"
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0011 2:1`.

- `TX0011 2:1` `Unknown keyword 'expect'.`

#### E.PIN-5.a

```textextract
textextract 1
type OK int
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0011 2:1`.

- `TX0011 2:1` `Unknown keyword 'type'.`

#### E.PIN-5.b

```textextract
textextract 2
type OK int
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0011 2:1`.

- `TX0011 2:1` `Unknown keyword 'type'.`

`type` has no meaning under header 2 either.

#### E.PIN-5.c

```textextract
textextract 2
as OK int
field OK `y`
state S
  match `{{OK}}`
```

Diagnostics: `TX0011 2:1`.

- `TX0011 2:1` `Unknown keyword 'as'.`

`as` is the word of an option, never the start of a line.

#### E.PIN-6.a

```textextract
textextract 1
field example `x`
field input `y`
field expect `z`
state example
  match `{{example}}{{input}}{{expect}}`
```

Diagnostics: none.

`example`, `input` and `expect` are not reserved: each is a valid field name or state name, under header 1 and under header 2. The reserved list, and with it the converter application, is unchanged.

#### E.PIN-6.b

```textextract
textextract 2
field example `x`
field input `y`
field expect `z`
state example
  match `{{example}}{{input}}{{expect}}`
```

Diagnostics: none.

#### E.PIN-7.a

```textextract
textextract 2
field OK `y`
field as `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0111 3:7`.

- `TX0111 3:7` `'as' is a reserved word and cannot be used as a name.`

`as` stays reserved in every version.

#### E.PIN-7.b

```textextract
textextract 2
field OK `y`
field type `x`
state S
  match `{{OK}}`
```

Diagnostics: `TX0111 3:7`.

- `TX0111 3:7` `'type' is a reserved word and cannot be used as a name.`

`type` stays reserved in every version.

#### E.TX0401.a

```textextract
textextract 2
field OK `y`
field N `\d+` as integer
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0401 3:18`.

- `TX0401 3:18` `'integer' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes.`

The option is ignored and the field is accepted.

#### E.TX0401.b

```textextract
textextract 2
field OK `y`
field N `\d+` as carry
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0401 3:18`.

- `TX0401 3:18` `'carry' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes.`

The word after `as` is its operand even when it is an option word: `carry` is consumed and not recorded.

#### E.TX0401.c

```textextract
textextract 2
field OK `y`
field N `\d+` as INT
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0401 3:18`.

Type names are lower case.

#### E.TX0401.d

```textextract
textextract 2
field OK `y`
field N `\d+` as foo as int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0401 3:18`.

An `as` that was ignored because of its operand is not recorded, so a later `as` is the first one, not a repetition (TX0106): the field is typed `int`.

#### E.TX0402.a

```textextract
textextract 2
field OK `y`
field N `\d+` as
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0402 3:15`.

- `TX0402 3:15` `'as' must be followed by a type name.`

At `as`; the option is ignored and the field is accepted.

#### E.TX0402.b

```textextract
textextract 2
field OK `y`
field N `\d+` as `x`
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0402 3:15`, `TX0012 3:18`.

A pattern literal after `as` is not an operand: the scan of the options ends at it, as for `placeholder`.

#### E.TX0402.c

```textextract
textextract 2
field OK `y`
field N `\d+` as "int"
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0402 3:15`, `TX0012 3:18`.

A string is not an operand either: the type name is a word, not a string.

#### E.TX0106.as

```textextract
textextract 2
field OK `y`
field N `\d+` as int as uint
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0106 3:22`.

- `TX0106 3:22` `Option 'as' is given twice.`

The second `as` is ignored, and so is the word after it.

#### E.TX0108.d

```textextract
textextract 2
field OK `y`
field N `\d+` collect as int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0108 3:23`.

- `TX0108 3:23` `'as' cannot be combined with 'collect'.`

At `as`; the field is accepted. A typed list does not exist.

#### E.TX0108.e

```textextract
textextract 2
field OK `y`
field N `\d+` collect as integer
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0401 3:26`.

The unknown type name is not recorded, so no TX0108 follows.

#### E.TX0105.v2

```textextract
textextract 2
field OK `y`
field N `\d+` type int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: `TX0105 3:15`, `TX0105 3:20`.

- `TX0105 3:15` `'type' is not a field option; the options are carry, backfill, collect, required, key, placeholder and as.`
- `TX0105 3:20` `'int' is not a field option; the options are carry, backfill, collect, required, key, placeholder and as.`

In a file of version 2 the message of TX0105 ends `..., key, placeholder and as.`; `type` is an unknown option under both headers.

#### E.TYPE-1

```textextract
textextract 2
field A `x` as int
field B `x` as uint
field C `x` as bool
field D `x` as ipv4
field E `x` as ipv6
field F `x` as mac
field G `x` as duration
field H `x` as bytes
field I `x` as int key required
field J `x` as uint carry
field K `x` as ipv6 backfill
state S
  match `{{A}}{{B}}{{C}}{{D}}{{E}}{{F}}{{G}}{{H}}{{I}}{{J}}{{K}}`
```

Diagnostics: none.

Every type name is accepted, in any combination that is not forbidden. `FieldDefinition.Type` of A to H is `Int`, `UInt`, `Bool`, `IPv4`, `IPv6`, `Mac`, `Duration`, `Bytes`.

#### E.TYPE-2

```textextract
textextract 2
field OK `y`
field N `[a-z]+` as int
state S
  match `{{OK}}{{N}}`
```

Diagnostics: none.

The type and the pattern need not agree at read time: the conversion is judged on the captured text at run time (D.33).

#### E.TYPE-3

```textextract
textextract 2
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}`
```

Diagnostics: `TX0112 3:7`.

- `TX0112 3:7` `Field 'N' is never referenced by a rule; its value is always empty.`

`as` does not count as a use of the field.

#### E.EXAMPLE-1

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
```

Diagnostics: none.

A valid example block: no diagnostics, `ExampleCount` is 1, `FormatVersion` is 2.

#### E.TX0501.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example
  input `y`
  expect OK "y"
```

Diagnostics: `TX0501 5:1`.

- `TX0501 5:1` `Expected: example "NAME".`

The line opens an invalid example: lines 6 and 7 are still read and checked, and nothing of it is recorded, so no TX0503 follows.

#### E.TX0501.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example `e`
  input `y`
  expect OK "y"
```

Diagnostics: `TX0501 5:1`.

A pattern literal is not a name.

#### E.TX0012.example

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e" x
  input `y`
  expect OK "y"
```

Diagnostics: `TX0012 5:13`.

- `TX0012 5:13` `Unexpected 'x'; the line should end here.`

The example takes effect.

#### E.TX0012.input

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y` x
  expect OK "y"
```

Diagnostics: `TX0012 6:13`.

- `TX0012 6:13` `Unexpected 'x'; the line should end here.`

The `input` line takes effect.

#### E.TX0503.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
  input `y`
```

Diagnostics: `TX0503 5:3`.

- `TX0503 5:3` `An input or expect line must follow an example line.`

The line is dropped.

#### E.TX0503.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
  expect OK "y"
```

Diagnostics: `TX0503 5:3`.

The same for `expect`.

#### E.TX0504.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input y
  expect OK "y"
```

Diagnostics: `TX0504 6:3`.

- `TX0504 6:3` ``Expected: input `TEXT`.``

A word is not a literal. The line is dropped and the example stays open.

#### E.TX0504.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input
  expect OK "y"
```

Diagnostics: `TX0504 6:3`.

#### E.TX0505.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect
```

Diagnostics: `TX0505 7:3`.

- `TX0505 7:3` `Expected: expect NAME VALUE[, NAME VALUE ...]; a VALUE is an integer, true, false or a "string".`

At the keyword; the line is dropped.

#### E.TX0505.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK
```

Diagnostics: `TX0505 7:3`.

A name without a value.

#### E.TX0505.c

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect "OK" "y"
```

Diagnostics: `TX0505 7:3`.

A string where a field name is expected.

#### E.TX0505.d

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK up
```

Diagnostics: `TX0505 7:3`.

A bare word is a value only when it is an integer, `true` or `false`; any other text is written as a string, `"up"`.

#### E.TX0505.e

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK True
```

Diagnostics: `TX0505 7:3`.

A Boolean is written bare in lower case; `"True"` as a string is the text `True`.

#### E.TX0506.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y",
```

Diagnostics: `TX0506 7:16`.

- `TX0506 7:16` `Cells are separated by single commas, and the line must not start or end with a comma.`

A trailing comma: at the comma.

#### E.TX0506.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y" OK "z"
```

Diagnostics: `TX0506 7:17`.

Two cells without a comma between them: at the first token of the second.

#### E.TX0506.c

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y",, OK "z"
```

Diagnostics: `TX0506 7:17`.

A doubled comma: at the second comma.

#### E.TX0506.d

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect , OK "y"
```

Diagnostics: `TX0506 7:10`.

A leading comma: at the comma.

#### E.TX0506.e

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y" "z"
```

Diagnostics: `TX0506 7:17`.

A token that is not a comma after a complete cell: at that token, whatever it is.

#### E.TX0507.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect NOPE "y"
```

Diagnostics: `TX0507 7:10`.

- `TX0507 7:10` `Field 'NOPE' is not declared.`

Found by the checks after the last line. Names are matched exactly, as for references.

#### E.TX0507.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect ok "y"
```

Diagnostics: `TX0507 7:10`.

- `TX0507 7:10` `Field 'ok' is not declared.`

The spelling must be that of the declaration.

#### E.TX0508

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y", OK "z"
```

Diagnostics: `TX0508 7:18`.

- `TX0508 7:18` `Field 'OK' is given twice in one expect line; only a list field takes several items.`

At the second name.

#### E.TX0509.a

```textextract
textextract 2
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}{{N}}`
example "e"
  input `y5`
  expect OK "y", N "abc"
```

Diagnostics: `TX0509 8:20`.

- `TX0509 8:20` `The text for field 'N' is not a valid int.`

At the value.

#### E.TX0509.b

```textextract
textextract 2
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}{{N}}`
example "e"
  input `y5`
  expect OK "y", N 5
  expect OK "y", N 007
  expect OK "y", N -5
  expect OK "y", N "+5"
  expect OK "y", N ""
```

Diagnostics: none.

Every form is valid for an `int` field: a bare integer (leading zeros allowed, an optional `-`), a string that holds a plus sign (a bare `+5` is not a word, TX0004, so it is written as a string), and the empty string, which expects the empty text. An address or a duration is written as a string, because a dot and a colon are not word characters.

#### E.TX0509.c

```textextract
textextract 2
field OK `y`
field N `\d+` as int
state S
  match `{{OK}}{{N}}`
example "e"
  input `y5`
  expect OK "y", N true
```

Diagnostics: `TX0509 8:20`.

A bare Boolean is its own text, `true`, and is converted with the type of the field like any value: it is not an `int`.

#### E.TX0510.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
field B `z`
```

Diagnostics: `TX0510 8:1`.

- `TX0510 8:1` `A field line cannot follow an example.`

The line is dropped.

#### E.TX0510.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
state T
```

Diagnostics: `TX0510 8:1`.

- `TX0510 8:1` `A state line cannot follow an example.`

#### E.TX0510.c

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
  match `y`
```

Diagnostics: `TX0510 8:3`.

- `TX0510 8:3` `A match line cannot follow an example.`

#### E.EXAMPLE-2

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
at-end discard
```

Diagnostics: none.

`at-end` may follow an example.

#### E.EXAMPLE-2.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
at-end discard
  expect OK "y"
```

Diagnostics: none.

An `at-end` line does not end the example: the `expect` line after it still belongs to it, so there is no TX0503.

#### E.EXAMPLE-3

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
example "e"
example ""
  input ``
```

Diagnostics: none.

Several examples, a repeated name, an empty name and an empty block. Names need not be unique and may be empty; an example without an `expect` line expects no record; an empty literal is an empty line. `ExampleCount` is 3.

#### E.EXAMPLE-4

```textextract
textextract 2
field OK `y`
field U `z`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y", U "z"
```

Diagnostics: `TX0112 3:7`.

- `TX0112 3:7` `Field 'U' is never referenced by a rule; its value is always empty.`

A reference in an `expect` line is not a use of the field.

#### E.EXAMPLE-5

```textextract
textextract 2
field OK `y`
field L `\S+` collect
state S
  match `{{OK}}{{L}}`
example "e"
  input `ya`
  expect OK "y", L "a", L "b"
```

Diagnostics: none.

A `collect` field is given once per item.

#### E.EXAMPLE-6

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `{{NOPE}} ( ``x`
  expect OK "y"
```

Diagnostics: none.

The text of an `input` line is taken literally: it is not scanned for references, not compiled, and a doubled backtick is one backtick.

#### E.EXAMPLE-7.a

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
```

Options: `MaxTemplateChars = 91`.

Diagnostics: `TX0001 1:1`.

The text of the examples counts toward `MaxTemplateChars`: the limit is one less than the length of the text of this vector.

#### E.EXAMPLE-7.b

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
```

Options: `MaxTemplateChars = 92`.

Diagnostics: none.

A text exactly as long as the limit is read.

#### E.EXAMPLE-7.c

```textextract
textextract 2
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
```

Options: `MaxRules = 1`, `MaxRulesPerState = 1`.

Diagnostics: none.

The lines of an example are not rules.

#### E.EXAMPLE-8

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
example "e"
  input `y`
  expect OK "y"
```

Diagnostics: `TX0011 5:1`, `TX0011 6:3`, `TX0011 7:3`.

- `TX0011 5:1` `Unknown keyword 'example'.`
- `TX0011 6:3` `Unknown keyword 'input'.`
- `TX0011 7:3` `Unknown keyword 'expect'.`

Under header 1 the whole block is read as unknown keywords; no example is recorded. Unchanged by version 2.

### E.2 Error recovery

#### E.RECOVERY-1

```textextract
textextract 1
# the field A keeps its place although its option is unknown
field A `x` bogus
field B = `y`
field C `c`
state S
  match `{{A}}{{B}}`
  match `{{C}}` then goto T
  match `{{A}}` goto U
state T
  match `{{A}}`
state U
  match `{{A}}`
```

Diagnostics: `TX0105 3:13`, `TX0004 4:9`, `TX0306 7:9`, `TX0212 9:17`, `TX0206 12:7`.

Field A stays declared (TX0105), so its references resolve. Field B is dropped with its line (TX0004), so the rule that references it reports TX0306. The rule with `goto` instead of `then` is dropped (TX0212): its goto does not count, which makes state U unreachable (TX0206); the other rule makes state T reachable.

#### E.RECOVERY-2

```textextract
textextract 1
field A `x`
field ALT `y`
state Bad-Name
  match `{{A}}` then goto Next
  match `{{ALT}}(`
state Next
  match `{{A}}` then goto Bad
state Other
  match `{{A}}` then goto Bad-Name
```

Diagnostics: `TX0202 4:7`, `TX0301 6:9`, `TX0220 8:27`, `TX0206 9:7`, `TX0220 10:27`.

A rejected state header opens an invalid state: its rules are read and checked (the TX0301 below), its goto counts (state Next is reachable), but it cannot be a goto target (TX0220 on the last line) and is not reported unreachable.

#### E.RECOVERY-3

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}`
  match `{{OK}}`
  match `[`
```

Options: `MaxRulesPerState = 3`.

Diagnostics: `TX0219 7:3`.

Reading stops at the fourth rule of the state. The unbalanced class of the last rule is never examined, and the checks that run after the last line (unused field, unreachable state, pattern checks) do not run.

#### E.RECOVERY-4

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `{{OK}}` then goto Missing
  match `(`
```

Diagnostics: `TX0220 5:28`, `TX0301 6:9`.

Errors that need the whole template (TX0220) and pattern errors are all reported in one pass.

### E.3 Extraction: limits, aborts, timeouts and the screen

#### E.TX1001.a

```textextract
textextract 1
field N `\d+`
state Start
  match `.` then abort
```

Input:

```text
oops
```

Result: failed (`Records` empty).

Diagnostics: `TX1001 1:0`.

- `TX1001 1:0` `Extraction aborted by the rule at template line 4 in state 'Start': input line 1 is 'oops'.`

Statistics: `LinesRead` 1, `LinesUnmatched` 0, `RuleMatches` 1, `RecordsEmitted` 0, `RecordsSuppressed` 0.

A bare `abort`: the message has no text part.

#### E.TX1001.b

```textextract
textextract 1
field N `\d+`
state Start
  match `.` then abort ""
```

Input:

```text
oops
```

Result: failed (`Records` empty).

Diagnostics: `TX1001 1:0`.

- `TX1001 1:0` `Extraction aborted by the rule at template line 4 in state 'Start': input line 1 is 'oops'.`

Statistics: `LinesRead` 1, `LinesUnmatched` 0, `RuleMatches` 1, `RecordsEmitted` 0, `RecordsSuppressed` 0.

An empty string is the same as no string.

#### E.TX1001.c

```textextract
textextract 1
field N `\d+`
state Start
  match `.` then abort "mmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmm"
```

Input:

```text escaped
xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\ttab\n
```

Result: failed (`Records` empty).

Diagnostics: `TX1001 1:0`.

- `TX1001 1:0` `Extraction aborted by the rule at template line 4 in state 'Start' (mmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmm...): input line 1 is 'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx...'.`

Statistics: `LinesRead` 1, `LinesUnmatched` 0, `RuleMatches` 1, `RecordsEmitted` 0, `RecordsSuppressed` 0.

Template text and the excerpt are cut to 64 characters followed by `...`; the tab in the input is shown as `?`.

#### E.TX1002.a

```textextract
textextract 1
field N `\d+`
state Start
  match `{{N}}` then emit
```

Input:

```text
1
2
3
4
5
6
7
8
9
```

Options: `MaxInputChars = 10`.

Result: failed (`Records` empty).

Diagnostics: `TX1002 0:0`.

- `TX1002 0:0` `The input exceeds 10 characters.`

Statistics: `LinesRead` 0, `LinesUnmatched` 0, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

A string of 18 characters: the check precedes the first line, `Line` is 0, no line is read.

#### E.TX1002.b

```textextract
textextract 1
field N `\d+`
state Start
  match `{{N}}` then emit
```

Input:

```text
11
22
33
44
55
```

Options: `MaxInputChars = 10`, as a `TextReader`.

Result: failed (`Records` empty).

Diagnostics: `TX1002 4:0`.

- `TX1002 4:0` `The input exceeds 10 characters.`

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0.

Lines read from the reader: 4.

The same limit on a `TextReader`: each line read counts its length plus one, so 3 + 3 + 3 = 9 is within the limit and the fourth line (12 > 10) is the one that fails. The fourth line is not examined. The boundary itself is pinned by E.TX1002.c and E.TX1002.d.

#### E.TX1002.c

```textextract
textextract 1
field N `\d+`
state Start
  match `{{N}}` then emit
```

Input:

```text escaped
1234567890
```

Options: `MaxInputChars = 10`.

Result: succeeded.

Diagnostics: none.

Statistics: `LinesRead` 1, `LinesUnmatched` 0, `RuleMatches` 1, `RecordsEmitted` 1, `RecordsSuppressed` 0.

Records:

```text
{"N": "1234567890"}
```

A string of exactly 10 characters, with no final newline, is within the limit. (Contrast with the next vector.)

#### E.TX1002.d

```textextract
textextract 1
field N `\d+`
state Start
  match `{{N}}` then emit
```

Input:

```text escaped
1234567890
```

Options: `MaxInputChars = 10`, as a `TextReader`.

Result: failed (`Records` empty).

Diagnostics: `TX1002 1:0`.

- `TX1002 1:0` `The input exceeds 10 characters.`

Statistics: `LinesRead` 0, `LinesUnmatched` 0, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

Lines read from the reader: 1.

The same text on a `TextReader`: the line counts its length plus one, 11 > 10, so the reader fails where the string passed. The line is not examined.

#### E.TX1003

```textextract
textextract 1
field N `\d+`
state Start
  match `{{N}}` then emit
```

Input:

```text
1
abcdefgh
```

Options: `MaxLineChars = 5`.

Result: failed (`Records` empty).

Diagnostics: `TX1003 2:0`.

- `TX1003 2:0` `Input line 2 has 8 characters; the limit is 5.`

Statistics: `LinesRead` 1, `LinesUnmatched` 0, `RuleMatches` 1, `RecordsEmitted` 1, `RecordsSuppressed` 0.

#### E.TX1004.a

```textextract
textextract 1
field N `\d+`
state Start
  match `{{N}}` then emit
```

Input:

```text
1
2
```

Options: `MaxRecords = 1`.

Result: failed (`Records` empty).

Diagnostics: `TX1004 2:0`.

- `TX1004 2:0` `More than 1 records were produced.`

Statistics: `LinesRead` 2, `LinesUnmatched` 0, `RuleMatches` 2, `RecordsEmitted` 1, `RecordsSuppressed` 0.

The second `emit` would add record number 2: the run fails, the record already emitted is counted but not returned.

#### E.TX1004.b

```textextract
textextract 1
field N `\d+`
state Start
  match `n\s+{{N}}` then emit
  match `v\s+{{N}}`
```

Input:

```text
n 1
n 2
v 3
```

Options: `MaxRecords = 2`.

Result: failed (`Records` empty).

Diagnostics: `TX1004 0:0`.

- `TX1004 0:0` `More than 2 records were produced.`

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 2, `RecordsSuppressed` 0.

The record that would be added by the end-of-input handling is the third: `Line` is 0.

#### E.TX1005

```textextract
textextract 1
field X `(a|aa)+`
state S
  match `{{X}}(?=b)`
```

Input:

```text
aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaac
```

Options: `MatchTimeout = 250 ms`.

Result: failed (`Records` empty).

Diagnostics: `TX1005 1:0`.

Read-time diagnostics of the template: `TX0310 4:9`.

- `TX1005 1:0` `Matching input line 1 against the rule at template line 4 exceeded 250 ms.`

Statistics: `LinesRead` 1, `LinesUnmatched` 0, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

A rule with a look-ahead has no screen, and `(a|aa)+` backtracks exponentially on a line of 50 `a` followed by `c` (the number of ways to split them grows like a Fibonacci number, far beyond what 250 ms allow). The read-time diagnostics are listed under the template.

#### E.SCREEN-1

```textextract
textextract 1
field X `(a|aa)+`
state S
  match `{{X}}b`
```

Input:

```text
aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaac
```

Options: `MatchTimeout = 250 ms`.

Result: succeeded.

Diagnostics: `TX1010 0:0`.

- `TX1010 0:0` `1 lines were read but no rule matched any of them.`

Statistics: `LinesRead` 1, `LinesUnmatched` 1, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

The same line and nearly the same rule without the look-ahead: the screen (linear time) rejects the line at once, so the backtracking engine is never run and nothing times out.

#### E.SCREEN-2

```textextract
textextract 1
field OK `y`
state S
  match `{{OK}}`
  match `(\s*-*)*\s*$`
```

Input:

```text
                                        x
```

Options: `MatchTimeout = 250 ms`.

Result: succeeded.

Diagnostics: `TX1010 0:0`.

- `TX1010 0:0` `1 lines were read but no rule matched any of them.`

Statistics: `LinesRead` 1, `LinesUnmatched` 1, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

The rule can match the empty text at the end of any line, so a screen built from the pattern alone would accept the line and the backtracking engine would be run on it, where the nested quantifiers time out on the 40 blanks. The screen is built from the anchored pattern `\A(?:...)` (section 4.2, step 4): it requires the match to start at the first character, rejects the line at once, and nothing times out. The input is 40 spaces followed by `x`.

#### E.TX1010

```textextract
textextract 1
field V `\S+`
state Start
  match `Version:\s+{{V}}`
```

Input:

```text
Router> show clock
12:00:00
```

Result: succeeded.

Diagnostics: `TX1010 0:0`.

- `TX1010 0:0` `2 lines were read but no rule matched any of them.`

Statistics: `LinesRead` 2, `LinesUnmatched` 2, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

Two lines are read, no rule matches; the extraction succeeds with no records.

#### E.BOM-2

```textextract
textextract 1
field V `\S+`
state Start
  match `host\s+{{V}}` then emit
```

Input:

```text
<BOM>host a
host b
```

Result: succeeded.

Diagnostics: none.


Statistics: `LinesRead` 2, `LinesUnmatched` 1, `RuleMatches` 1, `RecordsEmitted` 1, `RecordsSuppressed` 0.

Records:

```text
{"V": "b"}
```

`<BOM>` stands for the character U+FEFF. Extraction input is never altered: the mark is part of the first line, which therefore does not match.

### E.4 Template sets

#### E.TX2001

Result: no set (`Succeeded` false).

Diagnostics: `TX2001 0:0`.

`TemplateSet.Create("x", [])`

#### E.TX2002

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field CODE `\d+`
field IP `\S+`
state Start
  match `{{CODE}}\s+{{IP}}` then emit
```

Names: `first`, `second`.

Result: no set (`Succeeded` false).

Diagnostics: `TX2002 0:0 (Source second)`.

#### E.TX2002.b

```textextract set
textextract 1
field CODE `\d+`
state Start
  match `{{CODE}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field IP `\S+`
state Start
  match `{{ID}}\s+{{IP}}` then emit
```

Names: `first`, `second`.

Result: no set (`Succeeded` false).

Diagnostics: `TX2002 0:0 (Source first)`.

The first template has no key field. It is reported; there is then no key set to compare the others with, so TX2003 cannot arise.

#### E.TX2002.c

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field CODE `\d+`
field IP `\S+`
state Start
  match `{{CODE}}\s+{{IP}}` then emit
```

Names: none (no names are given).

Result: no set (`Succeeded` false).

Diagnostics: `TX2002 0:0`.

- `TX2002 0:0` `Template '#2' declares no key field, but sets of several templates join their rows on key fields.`

A set created without names: `Source` is null and the message calls the template by its position, counted from 1, as `#2`.

#### E.TX2002.d

```textextract set
textextract 1
field CODE `\d+`
field NAME `\S+`
state Start
  match `{{CODE}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field IP `\S+`
state Start
  match `{{ID}}\s+{{IP}}` then emit
```

```textextract set
textextract 1
field SLOT `\d+` key
field PORT `\S+`
state Start
  match `{{SLOT}}\s+{{PORT}}` then emit
```

Names: `first`, `second`, `third`.

Result: no set (`Succeeded` false).

Diagnostics: `TX2002 0:0 (Source first)`.

The first template has no key field and the others declare different key names (`ID`, `SLOT`): only the first is reported. When the first template has no key, nothing is compared with it, and so no template is compared at all.

#### E.TX2002.e

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field CODE `\d+`
field NAME `\S+`
state Start
  match `{{CODE}}\s+{{NAME}}` then emit
```

Names: `first`, `second`.

Result: no set (`Succeeded` false).

Diagnostics: `TX2002 0:0 (Source second)`.

The second template has no key field and repeats the field `NAME`. When the validation fails no column is computed, so TX2004 is not reported.

#### E.TX2003

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field SLOT `\d+` key
state Start
  match `{{ID}}\s+{{SLOT}}` then emit
```

Names: `first`, `second`.

Result: no set (`Succeeded` false).

Diagnostics: `TX2003 0:0 (Source second)`.

#### E.TX2004

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

Names: `first`, `second`.

Result: the set is created.

Diagnostics: `TX2004 0:0 (Source second)`.

The set is created (a warning does not fail it).

#### E.SETRUN-1

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field IP `\S+`
state Start
  match `{{ID}}\s+{{IP}}` then emit
  match `x` then abort "boom"
```

Names: `first`, `second`.

Input:

```text
1 a
x
```

Result: failed (`Records` empty).

Diagnostics: `TX1001 2:0 (Source second)`.

- `TX1001 2:0` `Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 2 is 'x'.`

Statistics: `LinesRead` 4, `LinesUnmatched` 1, `RuleMatches` 3, `RecordsEmitted` 2, `RecordsSuppressed` 0.

The second template fails: the set fails with its diagnostic, `Source` names the template, the records are empty, and the statistics are the sums over the templates that ran (a template after the failing one would not run).

#### E.SETRUN-2

```textextract set
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field IP `\S+`
state Start
  match `{{ID}}\s+{{IP}}` then emit
  match `x` then abort "boom"
```

Names: `first`, `second`.

Input:

```text
x
```

Result: failed (`Records` empty).

Diagnostics: `TX1010 0:0 (Source first)`, `TX1001 1:0 (Source second)`.

- `TX1010 0:0` `1 lines were read but no rule matched any of them.`

- `TX1001 1:0` `Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 1 is 'x'.`

Statistics: `LinesRead` 2, `LinesUnmatched` 1, `RuleMatches` 1, `RecordsEmitted` 0, `RecordsSuppressed` 0.

The diagnostics of a failed set are cumulative, in template order: the warning of the first template (nothing matched) is kept, and the error of the failing template comes last.

#### E.SETRUN-3

```textextract set
textextract 1
field ID `\d+` key
state Start
  match `{{ID}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field TAG `\S*`
state Start
  match `{{ID}}\s*{{TAG}}` then emit
```

Names: `first`, `second`.

Input:

```text
11
22
33
44
55
```

Options: `MaxInputChars = 10`, as a `TextReader`.

Result: failed (`Records` empty).

Diagnostics: `TX1002 4:0`.

- `TX1002 4:0` `The input exceeds 10 characters.`

Statistics: `LinesRead` 0, `LinesUnmatched` 0, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

Lines read from the reader: 4.

A set of two or more templates reads and buffers a `TextReader` before any template runs, counting as a single template does (length plus one per line): the fourth line (12 > 10) fails the set. No template ran, so the statistics are zero and the diagnostic has no `Source`.

#### E.SETRUN-4

```textextract set
textextract 1
field ID `\d+` key
state Start
  match `{{ID}}` then emit
```

Names: `only`.

Input:

```text
11
22
33
44
55
```

Options: `MaxInputChars = 10`, as a `TextReader`.

Result: failed (`Records` empty).

Diagnostics: `TX1002 4:0 (Source only)`.

- `TX1002 4:0` `The input exceeds 10 characters.`

Statistics: `LinesRead` 3, `LinesUnmatched` 0, `RuleMatches` 3, `RecordsEmitted` 3, `RecordsSuppressed` 0.

A set of one template behaves exactly like that template: it streams the reader (three lines are examined) and the diagnostic names the template.

#### E.SETRUN-5

```textextract set
textextract 1
field ID `\d+` key
state Start
  match `{{ID}}` then emit
```

```textextract set
textextract 1
field ID `\d+` key
field TAG `\S*`
state Start
  match `{{ID}}\s*{{TAG}}` then emit
```

Names: `first`, `second`.

Input:

```text
11
22
33
44
55
```

Options: `MaxInputChars = 10`.

Result: failed (`Records` empty).

Diagnostics: `TX1002 0:0 (Source first)`.

- `TX1002 0:0` `The input exceeds 10 characters.`

Statistics: `LinesRead` 0, `LinesUnmatched` 0, `RuleMatches` 0, `RecordsEmitted` 0, `RecordsSuppressed` 0.

The same input as a string: the check precedes the first line (`Line` 0), and the first template reports it.

### E.5 Catalogs and the library

#### E.TX2010.a

```catalog
entry `p` `c` uses t
```

Diagnostics: `TX2010 1:1`.

#### E.TX2010.b

Text: empty.

Diagnostics: `TX2010 1:1`.

Empty text: no header.

#### E.TX2011

```catalog
catalog 2
entry `p` `c` uses t
```

Diagnostics: `TX2011 1:9`.

#### E.TX2012.a

```catalog
catalog 1
entry `a` `b`
```

Diagnostics: `TX2012 2:1`.

#### E.TX2012.b

```catalog
catalog 1
entry `a` `b` uses t,
```

Diagnostics: `TX2012 2:1`.

A trailing comma.

#### E.TX2012.c

```catalog
catalog 1
entry `a` `b` uses t0, t1, t2, t3, t4, t5, t6, t7, t8, t9, t10, t11, t12, t13, t14, t15, t16
```

Diagnostics: `TX2012 2:1`.

Seventeen names: more than 16.

#### E.TX2012.d

```catalog
catalog 1
entry `a` `b` uses nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn
```

Diagnostics: `TX2012 2:1`.

A template name of 129 characters: more than 128.

#### E.TX2013

```catalog
catalog 1
entry `(` `show` uses t
```

Diagnostics: `TX2013 2:7`.

#### E.TX2016

```catalog
catalog 1
entry `a` `b` uses t
entry `c` `d` uses u
```

Options: `MaxEntries = 1`.

Diagnostics: `TX2016 3:1`.

#### E.TX0004.cat

```catalog
catalog 1
entry `a` `b` uses bad/name
```

Diagnostics: `TX0004 2:23`.

A template name is a word of letters, digits, `_`, `-` and `.`; any other character is a lexical error.

#### E.TX0009.cat

```catalog
catalog 1
catalog 1
entry `a` `b` uses t
```

Diagnostics: `TX0009 2:1`.

#### E.TX2014

```catalog
catalog 1
entry `p` `c` uses present, missing
```

```textextract source:present
textextract 1
field ID `\d+`
state Start
  match `{{ID}}` then emit
```

The source returns `null` for every other name. `Find(`p`, `c`)`:

`Succeeded` false.

Diagnostics: `TX2014 2:0 (Source missing)`.

#### E.TX2015

```catalog
catalog 1
entry `p` `c` uses broken
```

```textextract source:broken
textextract 1
field ID `\d+`
```

The source returns `null` for every other name. `Find(`p`, `c`)`:

`Succeeded` false.

Diagnostics: `TX2015 2:0 (Source broken)`, `TX0204 1:1 (Source broken)`, `TX0112 2:7 (Source broken)`.

#### E.LIBRARY-1

```catalog
catalog 1
entry `p` `c` uses good_a, good_b
```

```textextract source:good_a
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract source:good_b
textextract 1
field ID `\d+` key
field IP `\S+`
state Start
  match `{{ID}}\s+{{IP}}` then emit
```

The source returns `null` for every other name. `Find(`p`, `c`)`:

`Succeeded` true, the set is named `good_a:good_b`.

Diagnostics: none.

A successful lookup: the set is named `good_a:good_b`.

#### E.LIBRARY-2

```catalog
catalog 1
entry `p` `c` uses good_a, good_b
```

```textextract source:good_a
textextract 1
field ID `\d+` key
field NAME `\S+`
field UNUSED `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

```textextract source:good_b
textextract 1
field ID `\d+` key
field NAME `\S+`
state Start
  match `{{ID}}\s+{{NAME}}` then emit
```

The source returns `null` for every other name. `Find(`p`, `c`)`:

`Succeeded` true, the set is named `good_a:good_b`.

Diagnostics: `TX0112 4:7 (Source good_a)`, `TX2004 0:0 (Source good_b)`.

A successful lookup keeps every warning and information of its templates (`Source` is the template name) followed by the warnings of the set (TX2004 here); the set is still returned.

#### E.LIBRARY-3

```catalog
catalog 1
entry `p` `c` uses present
```

```textextract source:present
textextract 1
field ID `\d+`
field UNUSED `\S+`
state Start
  match `{{ID}}` then emit
```

```textextract source:broken
textextract 1
field ID `\d+`
```

The source returns `null` for every other name. Calls, in order:

- `GetTemplate("absent")`: `Succeeded` false, diagnostics `TX2014 0:0 (Source absent)`.
- `GetTemplate("a/b")`: `Succeeded` false, diagnostics `TX2014 0:0 (Source a/b)`.
- `GetTemplate("present")`: `Succeeded` true, diagnostics `TX0112 3:7 (Source present)`.
- `GetTemplate("present")`: `Succeeded` true, diagnostics `TX0112 3:7 (Source present)`.
- `GetTemplate("broken")`: `Succeeded` false, diagnostics `TX0204 1:1 (Source broken)`, `TX0112 2:7 (Source broken)`.
- `GetTemplate("..")`: `Succeeded` false, diagnostics `TX2014 0:0 (Source ..)`.
- `GetTemplate("")`: `Succeeded` false, diagnostics `TX2014 0:0 (Source "")`.

Names the source received, in order: `absent`, `present`, `broken`.

A name the source lacks, and a name outside the template-name syntax (`a/b`, `..`, the empty name), give a failed result whose only diagnostic is TX2014 at 0:0 with `Source` = the name; the source is not asked about a name outside the syntax. A name that parses returns its own diagnostics with `Source` = the name, and is read once however often it is asked for. A template that does not parse returns its own diagnostics and no TX2015 (that code belongs to a lookup).

#### E.LIBRARY-4

```catalog
catalog 1
entry `p` `c` uses flaky
```

```textextract source:flaky
textextract 1
field ID `\d+`
state Start
  match `{{ID}}` then emit
```

The source returns `null` for every other name. It throws an exception the first time it is asked for `flaky`. Calls, in order:

- `Find("p", "c")`: the source throws; the exception reaches the caller (no result).
- `Find("p", "c")`: `Succeeded` true, the set is named `flaky`, diagnostics none.
- `Find("p", "c")`: `Succeeded` true, the set is named `flaky`, diagnostics none.

Names the source received, in order: `flaky`, `flaky`.

The exception reaches the caller and nothing is cached, so the next lookup asks the source again and succeeds. A successful lookup is cached: the third lookup does not ask the source.

### E.6 The importer

These vectors specify the importer of the converter application ([converter §3](converter-spec.md#3-the-importer)); the importer's tests are in the test project of that
application.

#### E.TX3002

```legacy
Value A (\S+)

Start
  ^a ${A}

Value B (\S+)
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3002 6:1`.

#### E.TX3002.b

```legacy
Value A (\S+)

Start
  ^a ${A}
Value
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3002 5:1`.

The position is checked first: a Value line after a state header is TX3002 even when it is also malformed.

#### E.TX3003.a

```legacy
Value A

Start
  ^a
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3003 1:1`.

#### E.TX3003.b

```legacy
Value A(\S+)

Start
  ^a
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3003 1:1`.

The name is stuck to the `(`: no word starts with `(`.

#### E.TX3004

```legacy
Value Bogus A (\S+)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3004 1:1`.

The rejected value `A` is remembered, so the reference in the rule is not reported again.

#### E.TX3004.b

```legacy
Value Key,Key,Bogus A (\S+)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3004 1:1`.

An unknown option is reported before a repeated one, wherever they stand.

#### E.TX3005

```legacy
Value Key,Key A (\S+)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3005 1:1`.

#### E.TX3006.a

```legacy
Value A (\S+

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3006 1:1`.

#### E.TX3006.b

```legacy
Value A (?:\S+)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3006 1:1`.

A non-capturing group is not a value.

#### E.TX3007

```legacy
Value A (\S+)
Value a (\d+)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3007 2:1`.

#### E.TX3008

```legacy
Value 1A (\S+)

Start
  ^a ${1A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3008 1:1`.

#### E.TX3008.b

```legacy
Value nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn (\S+)
Value nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn (\S+)

Start
  ^a ${nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3008 2:1`.

Value names of at most 64 characters are valid: the first is accepted (and used), the second, of 65, is not.

#### E.TX3008.c

```legacy
Value KEY (\S+)
Value key (\S+)

Start
  ^a ${KEY}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3008 2:1`.

The second name is reserved (`key`, lower case) and also equal to the first ignoring case: the name is checked before the duplicate, so only TX3008 is reported. This is the only way for one name to be both.

#### E.TX3010

```legacy
Value A (\S+)

Start
  ^a ${A}
Other
  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3010 5:1`.

#### E.TX3011

```legacy
Value A (\S+)

Start
  ^a ${A}

Not A Name
  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3011 6:1`.

The rule under the rejected header is read and checked; it adds nothing.

#### E.TX3012

```legacy
Value A (\S+)

Start
  ^a ${A}

Start
  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3012 6:1`.

#### E.TX3012.b

```legacy
Value A (\S+)

Start
  ^a ${A}

EOF

EOF
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3012 8:1`.

`EOF` and `End` are names like the others for the duplicate check.

#### E.TX3013

```legacy
Value A (\S+)

Start
  ^a ${A}

EOF
  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3013 7:1`.

#### E.TX3013.b

```legacy
Value A (\S+)

Start
  ^a ${A}

EOF
  b ${B} ->Record
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3013 7:1`.

The rule is rejected for its place before anything else on the line is examined.

#### E.TX3014

```legacy
Value A (\S+)

Begin
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3014 1:1`.

#### E.TX3015

```legacy
Value A (\S+)

Other
  ^b

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3015 6:1`.

#### E.TX3016

```legacy
Start
  ^a
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3016 1:1`.

#### E.TX3016.b

```legacy
Value Bogus A (\S+)
Value 1B (\S+)

Start
  ^a
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3004 1:1`, `TX3008 2:1`.

Both Value lines are rejected, each with its own code; they are Value lines all the same, so TX3016 is not reported.

#### E.TX3020

```legacy
Value A (\S+)

Start
  ^a ${A}

  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3020 6:1`.

#### E.TX3020.b

```legacy
Value A (\S+)

Start
  ^a ${A}

  ^b ${A} -> Recrod
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3020 6:1`.

The position is the first check of a rule line.

#### E.TX3021

```legacy
Value A (\S+)

Start
  a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3021 4:1`.

#### E.TX3022

```legacy
Value A (\S+)

Start
  ^a ${A} ->Record
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3022 4:1`.

#### E.TX3023

```legacy
Value A (\S+)

Start
  ^a ${A} -> Next -> Record
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3023 4:1`.

#### E.TX3024

```legacy
Value A (\S+)

Start
  ^a ${A} -> Recrod now
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3024 4:1`.

#### E.TX3025.a

```legacy
Value A (\S+)

Start
  ^a $A
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3025 4:1`.

#### E.TX3025.b

```legacy
Value A (\S+)

Start
  ^a \${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3025 4:1`.

A reference directly after a backslash would silently become an escaped brace: rejected.

#### E.TX3026.a

```legacy
Value A (\S+)

Start
  ^a ${B}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3026 4:1`.

#### E.TX3026.b

```legacy
Value NAME (\S+)

Start
  ^a ${name}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3026 4:1`.

Value names are matched exactly, including case.

#### E.TX3028

```legacy
Value A (\S+)

Start
  ^a ${A} -> Continue Other

Other
  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3028 4:1`.

#### E.TX3029.a

```legacy
Value A (\S+)

Start
  ^a ${A}(?P<x>b)
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3029 4:1`.

#### E.TX3029.b

```legacy
Value A (\S+)(?P<n>x)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3029 1:1`.

In a value, the diagnostic is at the Value line.

#### E.TX3029.c

```legacy
Value A (\S+)
Value B ([${A}])

Start
  ^[${A}]
  ^x[^a-c${A}]
  ^[]${A}]
  ^\[${A}]
  ^[$${A}]
  ^[a]${A}[b]
  ^[${C}]
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3029 5:1`, `TX3029 6:1`, `TX3029 7:1`, `TX3026 11:1`.

No converted text is produced. TX3029 and TX3026 are errors, reported at column 1 of the legacy line. Lines 5 to 7 each hold a field reference inside a character class of a rule pattern (an optional `^` and a `]` that comes first are members of the class, as in §2.6): TX3029, because the converted `[{{A}}]` would be read as a class of ordinary characters. Lines 8 to 10 are accepted: an escaped `[` opens no class (line 8), `$$` is a literal dollar so that line 9 holds no reference, and on line 10 the reference stands between two classes. The body of Value B holds the text `${A}` inside a class and is accepted: a value body has no reference syntax ([converter §3.3](converter-spec.md#33-converting-a-template)). On line 11 the reference check comes first: the undeclared value is TX3026, not TX3029.

#### E.TX3050

```legacy
Value A (\S+)

Start
  ^a ${A}-> Record
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3050 4:1`.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `a {{A}}-> Record`
```

#### E.TX3050.b

```legacy
Value A (\S+)

Start
  ^a-> x ${A}-> Record
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3050 4:1`.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `a-> x {{A}}-> Record`
```

Two arrows without whitespace before them, both followed by whitespace and a word: one warning for the rule line. The rule has no arrow, hence no action.

#### E.TX3050.c

```legacy
Value A (\S+)

Start
  ^a-> x ${A} -> Record
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: none.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `a-> x {{A}}` then emit
```

The rule has an arrow (a whitespace-preceded `->`, here followed by the action `Record`): the other `->` is plain pattern text and there is no warning.

#### E.TX3050.d

```legacy
Value A (\S+)

Start
  ^a ${A}->Record
  ^b ${A}->
  ^c ${A}-> (x)
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: none.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `a {{A}}->Record`
  match `b {{A}}->`
  match `c {{A}}-> (x)`
```

No warning when the `->` is not followed by one or more blanks and then a word: here it is followed directly by a word (`->Record`), by nothing, or by a blank and a character that is not a letter, a digit or an underscore. All three rules are pattern text with no action.

#### E.TX3050.e

```legacy
Value A (\S+)

Start
  ^a-> x ${B}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3026 4:1`, `TX3050 4:1`.

The warning is found at the arrow check, before the undeclared reference is, and is kept. The diagnostics are sorted by line, column and code, so it follows the error of its line.

#### E.TX3051

```legacy
Value A (\S+)

Start
  ^a{,3}${A}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3051 4:1`.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `a{0,3}{{A}}`
```

#### E.TX3051.b

```legacy
Value A (\d{,2})

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3051 1:1`.

Converted text:

```converted
textextract 1

field A `\d{0,2}`

state Start
  match `a {{A}}`
```

The rewrite applies to every regular expression the importer writes: here a value body (reported at its Value line).

#### E.TX3051.c

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, p, show a{,3}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3051 2:1`.

Converted text:

```converted
catalog 1

entry `p` `show a{0,3}` uses x
```

And to the platform and command patterns of the index.

#### E.TX3051.d

```legacy
Value A (\S+)
Value B (\d{,2})(?P<y>x)

Start
  ^a{,3}${C}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3029 2:1`, `TX3026 5:1`.

Both lines fail a check (the untranslatable construct of the second Value line, the undeclared value of the rule), so neither the rewrite of `{,2}` and `{,3}` (TX3051) nor the repeated suffix (TX3052) is reported.

#### E.TX3051.e

```legacy
Value A (\S+)

Start
  ^[a{,3}]${A}
  ^[]{,3}]${A}
  ^[^]{,3}]${A}
  ^\[{,3}${A}
  ^b{,2}${A}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3051 7:1`, `TX3051 8:1`.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `[a{,3}]{{A}}`
  match `[]{,3}]{{A}}`
  match `[^]{,3}]{{A}}`
  match `\[{0,3}{{A}}`
  match `b{0,2}{{A}}`
```

Inside a character class `{,3}` is ordinary text (a `]` that comes first in a class, after an optional `^`, is a member). An escaped `[` opens no class, so the fourth rule is rewritten, and so is the fifth.

#### E.TX3051.f

```legacy
Value A ([a{,2}]x{,2})
Value B (\S+)(?=[b{,3}]|z{,4})

Start
  ^a ${A}${B}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3051 1:1`, `TX3051 2:1`, `TX3052 2:1`, `TX0310 7:9`.

Converted text:

```converted
textextract 1

field A `[a{,2}]x{0,2}`
field B `\S+`

state Start
  match `a {{A}}{{B}}(?=[b{,3}]|z{0,4})`
```

The class rule holds for a value body and for the suffix of a value as well: `{,2}` and `{,3}` inside a class stay, the ones outside are rewritten (reported at the Value line, once per occurrence).

#### E.TX3051.g

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, p, show [b{,3}]x{,2}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3051 2:1`.

Converted text:

```converted
catalog 1

entry `p` `show [b{,3}]x{0,2}` uses x
```

And for the command pattern of an index (a platform pattern cannot hold the quantifier: its comma would end the field): the one outside the class is rewritten and reported.

#### E.TX3052

```legacy
Value A (\S+)(?=\s)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: `TX3052 1:1`, `TX0310 6:9`.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `a {{A}}(?=\s)`
```

#### E.TX3003.c

```legacy
Value

Start
  ^a
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3003 1:1`.

`Value` alone on a line is a malformed Value line, not a state header.

#### E.TX3010.b

```legacy
Value A (\S+)

Start
  ^a ${A}
# a note
Other
  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3010 6:1`.

Comment lines do not end a block.

#### E.TX3010.c

```legacy
Value A (\S+)

Start
Other
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3010 4:1`.

A header directly after another header (an empty state) needs a blank line too.

#### E.TX3010.d

```legacy
Value A (\S+)

Start
  ^a ${A}
Not A Name
  ^b
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3010 5:1`.

One error per line: the header is also an invalid state, but only TX3010 is reported for the line. The rule under it is checked and not written.

#### E.TX3010.e

```legacy
Value A (\S+)
Start
  ^a ${A}
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: none.

Converted text:

```converted
textextract 1

field A `\S+`
state Start
  match `a {{A}}`
```

A state header that directly follows the last Value line is not TX3010: the rule is about the separation from the previous state, and the Value lines are not a state.

#### E.TX3011.b

```legacy
Value A (\S+)

Start
  ^a ${A}

Not A Name
  ^b
  ^c

  ^d
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3011 6:1`, `TX3020 10:1`.

The rules under the rejected header are checked (no TX3020 for them), but a blank line ends the block of an invalid state too: the last rule is TX3020.

#### E.TX3011.c

```legacy
Value A (\S+)

Start
  ^a ${A}

nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn
  ^b

nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn
  ^c
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3011 9:1`.

A state name of 64 characters is valid, one of 65 is not.

#### E.IMPORT-1

```legacy
Value Required A (\S+)
Value List B (\S+)

Start
  ^a ${A} -> Next End
  ^b ${B} -> Error ""
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: none.

Converted text:

```converted
textextract 1

field A `\S+` required
field B `\S+` collect placeholder "None"

state Start
  match `a {{A}}` then stop
  match `b {{B}}` then abort
```

`Next End` is `stop`; an empty quoted `Error` text is a bare `abort`.

#### E.IMPORT-2

```legacy
Value A (\S+)

Start
  ^a ${A} ->
  ^b ${A} -> 
```

Options: `IncludeNotice = false`.

Result: succeeded.

Diagnostics: none.

Converted text:

```converted
textextract 1

field A `\S+`

state Start
  match `a {{A}}`
  match `b {{A}}`
```

An arrow with nothing after it is a rule without action.

#### E.IMPORT-3

```legacy
Value A (\S+)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`, `Limits.MaxTemplateChars = 20`.

Result: failed (`Text` null).

Diagnostics: `TX0001 1:1`.

A legacy text longer than the limit is rejected before anything is examined: the reader's TX0001, at 1:1.

#### E.IMPORT-4

```legacy
Start
  ^a ${A}
```

Options: `IncludeNotice = false`, `Limits.MaxTemplateChars = 10`.

Result: failed (`Text` null).

Diagnostics: `TX0001 1:1`.

The text is also defective (no Value line, an undeclared reference), but the size limit is checked before anything is examined: only the reader's TX0001.

#### E.IMPORT-5

```legacy-index
Template, Hostname, Platform
x.textfsm, .*, p, c
```

Options: `IncludeNotice = false`, `CatalogLimits.MaxCatalogChars = 20`.

Result: failed (`Text` null).

Diagnostics: `TX0001 1:1`.

The same for an index: the header is also defective, yet only TX0001 is reported.

#### E.IMPORT-6

```legacy
Value nnnnnnnnnnnnnnnnnnnn (\S+)

Start
  ^a ${nnnnnnnnnnnnnnnnnnnn}
```

Options: `IncludeNotice = false`, `Limits.MaxNameChars = 10`.

Result: failed (`Text` null).

Diagnostics: `TX0109 1:1`, `TX0103 3:7`, `TX0306 6:9`.

The importer's own name checks use the fixed limit of 64: a Value name of 20 characters passes them although the limit of the options is 10. The verification parse of the produced text applies the options: the field is rejected (TX0103), the template is left without a field (TX0109) and the rule that references the name finds it unknown (TX0306); the positions refer to the produced text.

#### E.IMPORT-7

```legacy
Value A (\S+)

Start
  ^a ${A}
```

Options: `IncludeNotice = false`, `Limits.MaxTemplateChars = 59`.

Result: failed (`Text` null).

Diagnostics: `TX0001 1:1`.

The legacy text (31 characters) is under the limit and is converted. The produced text has 60 characters, and the verification parse, which applies the same limit, reports the reader's TX0001 for it (`The text has 60 characters; the limit is 59.`) and nothing else.

#### E.IMPORT-ORDER-1

```legacy
Value A (\S+)

Start
  ^a $A -> Recrod now
  b ${A} ->Record
  ^c ${A} -> Next -> Record
  ^d $A ->Record
  ^e ${B} (?P<x>z)
  ^f (?P<x>z) ${B}
  ^g(?P<x>z)
  ^h ${A} -> Continue Other
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3024 4:1`, `TX3021 5:1`, `TX3023 6:1`, `TX3022 7:1`, `TX3026 8:1`, `TX3026 9:1`, `TX3029 10:1`, `TX3028 11:1`.

One error per line, each line having two defects. Line 4: the action (TX3024) is checked before the pattern (TX3025). Line 5: the shape (TX3021) before the arrow (TX3022). Line 6: two arrows. Line 7: the arrow (TX3022) before the pattern. Lines 8 and 9: the first reference problem in the text (TX3026) before an untranslatable construct (TX3029), wherever the construct stands. Line 10: only the construct. Line 11: a well-formed action that is not allowed here (`Continue` with a state) is TX3028, not TX3024.

#### E.IMPORT-ORDER-2

```legacy
Value Bogus A (\S+
Value 1B (\S+
Value Key,Key,Bogus C (\S+)
Value 1D (?P<x>\S+)
Value E (\S+)
Value e (\S+)(?P<y>x)
Value F (\S+)(?P<y>x)

Start
  ^a ${E}
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3004 1:1`, `TX3006 2:1`, `TX3004 3:1`, `TX3006 4:1`, `TX3007 6:1`, `TX3029 7:1`.

One error per Value line, in the order shape, options, regex, name, translatability: line 1 options before regex; line 2 regex before name; line 3 an unknown option before a repeated one; line 4 regex before name; line 6 a duplicate name (TX3007) before the construct; line 7 only the construct.

#### E.TX3101.a

```legacy-index
Template, Hostname, Platform
x.textfsm, .*, p, c
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3101 1:1`.

#### E.TX3101.b

```legacy-index
# only a comment
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3101 1:1`.

#### E.TX3101.c

```legacy-index
x.textfsm, .*, p
x.textfsm, .*, p, c
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3101 1:1`.

The first line that is neither blank nor a comment is always taken for the header. When it is not one it is reported and consumed: it is not also read as an entry (that would add TX3102).

#### E.TX3102

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, p
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3102 2:1`.

#### E.TX3103

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, core-.*, p, c
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3103 2:1`.

#### E.TX3104

```legacy-index
Template, Hostname, Platform, Command
bad name.textfsm, .*, p, c
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3104 2:1`.

#### E.TX3104.b

```legacy-index
Template, Hostname, Platform, Command
nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn.textfsm, .*, p, c
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3104 2:1`.

A name of 129 characters: more than 128.

#### E.TX3105.a

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, p, sh[[ow
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3105 2:1`.

#### E.TX3105.b

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, p, sh[[]]
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3105 2:1`.

#### E.TX3105.c

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, p, sh]]ow
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3105 2:1`.

A `]]` that closes nothing is the same error.

#### E.TX3106

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, p, show (?P<v>\S+)
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3106 2:1`.

#### E.TX3106.b

```legacy-index
Template, Hostname, Platform, Command
x.textfsm, .*, (?P<a>x), show (?P<v>\S+)
```

Options: `IncludeNotice = false`.

Result: failed (`Text` null).

Diagnostics: `TX3106 2:1`.

Both patterns are untranslatable: the platform pattern is examined first and only it is reported.

### E.7 Golden conversions

#### E.GOLDEN-TEMPLATE

```legacy markers
# Golden sample: a comment in column 1
Value Filldown HOST (\S+)
Value Required,List IP (\d+\.\d+\.\d+\.\d+)
Value Key NAME (\w+)
# Value DISABLED (\S+)
Value STATE (up|down)<SP><SP><SP>

Start
  # an indented comment
  ^host ${HOST}<SP>
  ^name ${NAME}\s{,3}$$ -> Continue
  ^ip ${IP} -> Continue.Record
  ^\{${HOST}} -> Next
  ^x{${NAME}}`<SP><SP>
<TAB>^state ${STATE} -> Record Done
  ^clear -> Clearall
  ^bad -> Error "no \good\ path"
  ^halt -> End
  ^done -> EOF
<SP><TAB>
End

Done
  ^.+ -> Error

EOF
```

Options: `SourcePath = ntc_templates/templates/golden.textfsm`, `UpstreamTag = v9.3.0`, `IncludeNotice = true`.

Result: succeeded.

Diagnostics: `TX3051 11:1`.

Converted text (exactly; every line ends with LF, the last one included):

```converted
# Converted from ntc_templates/templates/golden.textfsm of the ntc-templates project, release v9.3.0.
# Changed: converted to the TextExtract template syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.

textextract 1

# Golden sample: a comment in column 1
field HOST `\S+` carry
field IP `\d+\.\d+\.\d+\.\d+` required collect placeholder "None"
field NAME `\w+` key
# Value DISABLED (\S+)
field STATE `up|down`

state Start
  # an indented comment
  match `host {{HOST}}`
  match `name {{NAME}}\s{0,3}$` then fall-through
  match `ip {{IP}}` then emit, fall-through
  match `\{{{HOST}}}`
  match `x\{{{NAME}}}```
  match `state {{STATE}}` then emit, goto Done
  match `clear` then reset-all
  match `bad` then abort "no \\good\\ path"
  match `halt` then stop
  match `done` then finish


state Done
  match `.+` then abort

at-end discard
```

#### E.GOLDEN-INDEX

```legacy-index markers
# Golden sample: a comment in column 1
<SP><SP><TAB># an indented comment<SP><SP>
Template, Hostname, Platform, Command

quark_sw_dump_flash.textfsm, .*, quark_sw, dump[[ing]] fl[[ash]]
a.textfsm:b.textfsm:c.textfsm, .*^, (hp|aruba)_procurve, show arp$
```

Options: `SourcePath = ntc_templates/templates/index`, `UpstreamTag = v9.3.0`, `IncludeNotice = true`.

Result: succeeded.

Diagnostics: none.

Converted text (exactly; every line ends with LF, the last one included):

```converted
# Converted from ntc_templates/templates/index of the ntc-templates project, release v9.3.0.
# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.

catalog 1

# Golden sample: a comment in column 1
# an indented comment

entry `quark_sw` `dump(i(n(g)?)?)? fl(a(s(h)?)?)?` uses quark_sw_dump_flash
entry `(hp|aruba)_procurve` `show arp$` uses a, b, c
```
