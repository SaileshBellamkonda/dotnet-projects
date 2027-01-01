# Test cases: directives and versions

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Unless a case
says otherwise, the reader has the data profile and defaults and implements version 1.0. In inputs `⏎` is LF. Positions
are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-DIR-001 No header

- Clause: 03 §1; 13 §2
- Input: `a: 1`.
- Expected: Version 1.0, no diagnostics.

## TC-DIR-002 Version headers

- Clause: 13 §2
- Input: `%lode 1⏎a: 1`, `%lode 1.0⏎a: 1`.
- Expected: `{a: 1}` with version 1.0 for both.

## TC-DIR-003 Newer minor version

- Clause: 13 §2; 05 §2.4; GBLD0225
- Input: `%lode 1.1⏎a: 1`.
- Expected: GBLD0225 at 1:7 and no data.

## TC-DIR-004 Newer minor version read leniently

- Clause: 13 §2; 08 §8; GBLD0602
- Preconditions: `Lenient` is on.
- Input: `%lode 1.1⏎a: 1`, and `%lode 1.1⏎%future x⏎a: 1`.
- Expected: The first is `{a: 1}` with the warning GBLD0602 at 1:7. The second is GBLD0602 at 1:7 then the
  error GBLD0220 at 2:1.

## TC-DIR-005 Another major version

- Clause: 13 §2; GBLD0226
- Input: `%lode 2⏎a: 1`, with `Lenient` off and on.
- Expected: GBLD0226 at 1:7 both times.

## TC-DIR-006 Malformed version

- Clause: 03 §1; 13 §2; GBLD0224
- Input: `%lode one`, `%lode 01`, `%lode 1.`, `%lode`.
- Expected: GBLD0224 at 1:7 for the first three. The last is GBLD0224 on line 1.

## TC-DIR-007 Profile directive

- Clause: 05 §1.1; GBLD0301
- Input: `%profile data⏎retries: 3`, and `%profile full⏎retries: 3`.
- Expected: The first reads as data. The second is GBLD0301 at 1:1.

## TC-DIR-008 Unknown profile name

- Clause: 03 §1; GBLD0224
- Input: `%profile fast`.
- Expected: GBLD0224 at 1:10.

## TC-DIR-009 Unknown directive

- Clause: 03 §1; GBLD0220
- Input: `%include "a"⏎a: 1`.
- Expected: GBLD0220 at 1:1.

## TC-DIR-010 Directive twice

- Clause: 03 §1; GBLD0221
- Input: `%profile data⏎%profile data`.
- Expected: GBLD0221 at 2:1.

## TC-DIR-011 Directive after the first entry

- Clause: 03 §1; GBLD0222
- Input: `a: 1⏎%profile data`.
- Expected: GBLD0222 at 2:1.

## TC-DIR-012 Version header not first

- Clause: 03 §1; GBLD0223
- Input: `%profile data⏎%lode 1`.
- Expected: GBLD0223 at 2:1.

## TC-DIR-013 Schema directive is recorded and not loaded

- Clause: 07 §8; 05 §1
- Input: `%schema "./a.schema.lode#Config" sha256:` followed by 64 `0`, then `⏎a: 1`.
- Expected: `{a: 1}`; `Utf8LodeReader.SchemaReference` is `./a.schema.lode#Config`, `SchemaPin` is the pin, `Version`
  is 1.0 and `Profile` is data; no file is read and nothing is reported.

## TC-DIR-014 Invalid schema argument

- Clause: 03 §1; GBLD0224
- Input: `%schema a.lode`, and `%schema "a" sha256:abc`.
- Expected: GBLD0224 at 1:9 and at 1:13.

## TC-DIR-015 Comments around directives

- Clause: 03 §1
- Input: `// c⏎%lode 1 // d⏎/* e */⏎a: 1`.
- Expected: `{a: 1}`, no diagnostics.
