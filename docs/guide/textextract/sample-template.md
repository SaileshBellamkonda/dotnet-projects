# TextExtract — Sample template

## Appendix B: a complete sample template

A realistic multi-state case: an imaginary `show lldp neighbors detail` command. It shows a preamble state, a state with
a rule per line kind, a list (`collect`), two fields filled from one line with `fall-through`, a required field, a back-filled
total, explicit `emit` on the separator line, a trailing record emitted by a rule on the footer line, a final state that
aborts on unexpected text, and `at-end discard`. It is *verified*.

```textextract
textextract 1

# Parses the output of an imaginary "show lldp neighbors detail" command.
# One record per neighbor; the entry count printed at the end is copied into every record.

field LOCAL_INTF   `\S+`           required
field CHASSIS_ID   `[0-9a-f.]+`
field PORT_ID      `\S+`
field PORT_DESC    `.*`
field SYSTEM_NAME  `\S+`
field CAPABILITIES `[A-Z,]+`
field MGMT_ADDRS   `[0-9a-f:.]+`  collect
field AGE_DAYS     `\d+`
field AGE_HOURS    `\d+`
field TOTAL        `\d+`           backfill

# Every record is emitted explicitly, so nothing is left to the end of the input.
at-end discard

state Start
  match `Capability codes:`
  match `\s+\(\w\)`
  match `Local interface:\s+{{LOCAL_INTF}}` then goto Neighbor

state Neighbor
  match `Local interface:\s+{{LOCAL_INTF}}`
  match `Chassis id:\s+{{CHASSIS_ID}}`
  match `Port id:\s+{{PORT_ID}}`
  match `Port description:\s+{{PORT_DESC}}`
  match `System name:\s+{{SYSTEM_NAME}}`
  match `System capabilities:\s+{{CAPABILITIES}}`
  # One line, two fields: the first rule hands the line on to the second.
  match `Last change:.*?{{AGE_DAYS}}\s+days?` then fall-through
  match `Last change:.*?{{AGE_HOURS}}\s+hours?`
  match `Management addresses:`
  match `\s+IPv?6?:\s+{{MGMT_ADDRS}}`
  match `-{5,}` then emit
  match `Total entries displayed:\s+{{TOTAL}}` then emit, goto Footer

state Footer
  match `.` then abort "unexpected text after the entry count"
```

Input:

```text
Capability codes:
    (R) Router, (B) Bridge, (T) Telephone
Local interface: Gi1/0/1
Chassis id: 1a2b.3c4d.5e01
Port id: Gi0/1
Port description: uplink to core
System name: dist-sw-01
System capabilities: B,R
Last change: 2 days, 5 hours ago
Management addresses:
    IP: 10.0.0.1
    IPv6: 2001:db8::1
------------------------------------------------
Local interface: Gi1/0/2
Chassis id: 1a2b.3c4d.5e02
Port id: Gi0/7
System name: ap-17
System capabilities: T
Last change: 5 hours ago
Management addresses:
    IP: 10.0.9.17
Total entries displayed: 2
```

Expected records (lists in brackets; `PORT_DESC` and `AGE_DAYS` of the second record are empty strings):

```text
{"LOCAL_INTF": "Gi1/0/1", "CHASSIS_ID": "1a2b.3c4d.5e01", "PORT_ID": "Gi0/1", "PORT_DESC": "uplink to core", "SYSTEM_NAME": "dist-sw-01", "CAPABILITIES": "B,R", "MGMT_ADDRS": ["10.0.0.1", "2001:db8::1"], "AGE_DAYS": "2", "AGE_HOURS": "5", "TOTAL": "2"}
{"LOCAL_INTF": "Gi1/0/2", "CHASSIS_ID": "1a2b.3c4d.5e02", "PORT_ID": "Gi0/7", "PORT_DESC": "", "SYSTEM_NAME": "ap-17", "CAPABILITIES": "T", "MGMT_ADDRS": ["10.0.9.17"], "AGE_DAYS": "", "AGE_HOURS": "5", "TOTAL": "2"}
```

Statistics: `LinesRead` 22, `LinesUnmatched` 0, `RuleMatches` 23 (the `Last change` line of the first neighbor fires two rules),
`RecordsEmitted` 2, `RecordsSuppressed` 0. Diagnostics: none.

Walkthrough of the points the sample exists for:

- Line 3 (`Local interface: Gi1/0/1`) is consumed by the `Start` rule that also changes state; from line 4 on the `Neighbor`
  rules apply. The preamble lines before it are consumed by the first two `Start` rules.
- The `-----` line emits the first record. Because `LOCAL_INTF` is `required`, a stray separator without a preceding
  `Local interface:` line could never produce a record.
- The footer line emits the second record (there is no separator after the last neighbor), then moves to `Footer`; its
  assignment of `TOTAL` back-fills the first record at that moment.
- `at-end discard` documents that no record is left to the end of the input.
