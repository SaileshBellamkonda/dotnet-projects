# Test cases: compact and sorted forms

A clause names a chapter and section of `docs/guide/lode/` by number. The input of a case is a Lode document that is
read first, and the expected text is the bytes written.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-CANON-001 Compact form

- Clause: 09 §4.3
- Input: The pretty text `name: "api"`, `listen { host: "0.0.0.0"; port: 8080 }`, `tags: ["a", "b"]`,
  `shape: @Circle({ r: 2.5 })`, `off: @Off`, one entry per line.
- Expected: `name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"];shape:@Circle({r:2.5});off:@Off`, with no
  trailing separator and no line ending.

## TC-CANON-002 Compact roots and empty values

- Clause: 09 §4.2, §4.3
- Input: `{}`, `[]`, `a: {}`, `42`, `@N(null)`.
- Expected: `{}`, `[]`, `a:{}`, `42`, `@N(null)`.

## TC-CANON-003 Compact scalars

- Clause: 09 §4.1
- Input: `[null, true, 1h30min, 2026-12-12T09:30:00+02:00, @decimal("5"), b""]`.
- Expected: `[null,true,1h30min,2026-12-12T09:30:00+02:00,@decimal("5"),b""]`.

## TC-CANON-004 Sorted option

- Clause: 09 §4.5
- Input: `b:{z:1;a:2};a:[{y:1;x:2}];c:@T({q:1;p:2})`.
- Expected: `a:[{x:2;y:1}];b:{a:2;z:1};c:@T({p:2;q:1})`.

## TC-CANON-005 Sort order is by code point

- Clause: 09 §4.5
- Input: A map with the keys U+FFFD, U+1F600, `a`, `B` and `ab`.
- Expected: The order `B`, `a`, `ab`, U+FFFD, U+1F600.

## TC-CANON-006 Equal values give equal bytes

- Clause: 09 §4.5; 04 §6
- Input: Two documents that differ in entry order, comments, literal spelling (`@hex("0A")` and `b"Cg=="`,
  `90min` and `1h30min`) and layout.
- Expected: Byte-identical compact sorted output.

## TC-CANON-007 Compact output reads back

- Clause: 09 §4
- Input: A document with every value kind.
- Expected: Reading the compact text gives an equal value, and writing it again gives the same bytes.

## TC-CANON-008 Pretty sorted form

- Clause: 09 §4.4, §4.5
- Input: `b:1;a:2`.
- Expected: `a: 2`, LF, `b: 1`, LF.
