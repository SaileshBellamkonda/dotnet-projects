# Test cases: documents, separators, blocks and keys

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Unless a case
says otherwise, the reader has the data profile and defaults. In inputs `⏎` is LF. Positions are line:column. Expected
maps are written as `{key: value}` in entry order.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-GRAM-001 Empty documents

- Clause: 03 §1; 04 §1
- Input: zero bytes, `⏎⏎`, `// only a comment`, and `{}`.
- Expected: An empty map for each.

## TC-GRAM-002 Root that is a single value

- Clause: 03 §1; 04 §1
- Input: `42`, `"a"`, `[1]`, `{a: 1}`, `@Off`, `null`.
- Expected: Integer 42, String `a`, a one element List, `{a: 1}`, Tagged `Off` without payload, Null.

## TC-GRAM-003 Content after a root value

- Clause: 03 §1; GBLD0201
- Input: `42⏎a: 1`.
- Expected: GBLD0201 at 2:1.

## TC-GRAM-004 Entry detection after the first token

- Clause: 03 §1
- Input: `"k": 1`, `a.b: 1`, `a "x" { }`, `a { }`.
- Expected: `{k: 1}`, `{a: {b: 1}}`, `{a: {x: {}}}`, `{a: {}}`.

## TC-GRAM-005 Line endings and semicolons separate entries

- Clause: 03 §2
- Input: `a: 1⏎b: 2`, `a: 1;b: 2`, `a: 1;⏎b: 2;`, `a: 1⏎;⏎b: 2⏎⏎`.
- Expected: `{a: 1, b: 2}` for each.

## TC-GRAM-006 Empty entry

- Clause: 03 §2; GBLD0204
- Input: `a: 1;;b: 2`, `;a: 1`, `a: 1⏎;⏎;b: 2`.
- Expected: GBLD0204 at 1:6, 1:1 and 3:1.

## TC-GRAM-007 Missing separator

- Clause: 03 §2; GBLD0203
- Input: `a: 1 b: 2`, `a: {x: 1} b: 2`, `[1 2]`, `a: [1] b: 2`.
- Expected: GBLD0203 at 1:6, 1:11, 1:4 and 1:8.

## TC-GRAM-008 Line ending before an entry is complete

- Clause: 03 §2, §7.3
- Input: `timeout:⏎  30s`, `timeout⏎: 30s`, `service "billing"⏎{⏎  port: 8080⏎}`.
- Expected: `{timeout: 30s}` twice and `{service: {billing: {port: 8080}}}`.

## TC-GRAM-009 A value does not continue on the next line

- Clause: 03 §2
- Input: `port: 8080⏎  + 1`.
- Expected: An error on line 2, column 3, with code GBLD0201.

## TC-GRAM-010 Compact form

- Clause: 03 §2
- Input: `name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"]`.
- Expected: `{name: "api", listen: {host: "0.0.0.0", port: 8080}, tags: ["a", "b"]}`.

## TC-GRAM-011 List separators

- Clause: 03 §4
- Input: `[1,2,]`, `[⏎1⏎2⏎]`, `[1⏎,⏎2]`, `[]`, `[⏎]`.
- Expected: `[1, 2]` three times and two empty lists.

## TC-GRAM-012 Empty element

- Clause: 03 §2, §4; GBLD0204
- Input: `[1,,2]`, `[,1]`.
- Expected: GBLD0204 at 1:4 and 1:2.

## TC-GRAM-013 Unexpected token

- Clause: 08 §4; GBLD0201
- Input: `a: }`, `a 1`, `{a: 1]`.
- Expected: GBLD0201 at 1:4, 1:3 and 1:6.

## TC-GRAM-014 Unexpected end of input

- Clause: 08 §4, §9, §10; GBLD0202
- Input: `a:`, `a: {`, `[1,`.
- Expected: GBLD0202 at 1:3, 1:5 and 1:4, each with an empty excerpt.

## TC-GRAM-015 Block and labelled block

- Clause: 03 §3, §7.5
- Input: `listen { host: "h"; port: 1 }⏎k "a" "b" { v: 1 }`.
- Expected: `{listen: {host: "h", port: 1}, k: {a: {b: {v: 1}}}}`.

## TC-GRAM-016 Label needs a space

- Clause: 03 §3; GBLD0201
- Input: `a"x" { }`.
- Expected: GBLD0201 at 1:2.

## TC-GRAM-017 Dotted and quoted keys

- Clause: 03 §3, §7.5
- Input: `log.level: "info"⏎"a.b": 1`.
- Expected: `{log: {level: "info"}, "a.b": 1}`.

## TC-GRAM-018 Whitespace around the dot of a key

- Clause: 03 §3; GBLD0205
- Input: `a .b: 1`, `a. b: 1`.
- Expected: GBLD0205 at 1:2 and at 1:3.

## TC-GRAM-019 Implied maps merge in first appearance order

- Clause: 03 §7.5; 04 §2
- Input: `service "a" {}⏎x: 1⏎service "b" {}⏎log.level: "i"⏎log.file: "f"`.
- Expected: `{service: {a: {}, b: {}}, x: 1, log: {level: "i", file: "f"}}`.

## TC-GRAM-020 Duplicate keys

- Clause: 03 §7.5; 04 §2; GBLD0302
- Input: Four documents: `a: 1⏎a: 2`; `service "a" {}⏎service "a" {}`; `{a: 1; a: 2}`;
  `a: 1⏎"a": 2`.
- Expected: GBLD0302 on the second key: 2:1 (message `duplicate key a`), 2:1, 1:8 and 2:1, in the order of the
  inputs.

## TC-GRAM-021 Adding to a complete key

- Clause: 03 §7.5; GBLD0302
- Input: `log: {level: "i"}⏎log.file: "f"`, `log.level: "i"⏎log: {file: "f"}`, `a: {}⏎a "b" {}`, `a.b: 1⏎a.b.c: 2`.
- Expected: GBLD0302 at 2:1 for each, the start of the later key path.

## TC-GRAM-022 Removed entry and duplicates

- Clause: 02 §3
- Input: `a: 1⏎/- a: 2`.
- Expected: `{a: 1}`, no diagnostics.

## TC-GRAM-023 Reader stops at the first error

- Clause: 08 §11; 05 §3
- Input: `a: 1abc⏎b: "x`.
- Expected: Exactly one diagnostic, GBLD0112 at 1:4, and no data.

## TC-GRAM-024 Full-profile constructs in a data document

- Clause: 05 §1.1; 03 §8; GBLD0301
- Input: `retries: (1 + 2)`, `let a: 1`, `import "x" as y`, `type T: int`, `a: t"x"`, `...x`, `port: other`,
  `port: $.other`, `$`.
- Expected: GBLD0301 at the first token of each construct: 1:10, 1:1, 1:1, 1:1, 1:4, 1:1, 1:7, 1:7 and 1:1.
