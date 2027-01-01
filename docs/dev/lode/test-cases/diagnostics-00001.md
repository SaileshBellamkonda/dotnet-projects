# Test cases: diagnostics

A clause names a chapter and section of `docs/guide/lode/` by number, a diagnostic code of chapter 08 or a section of
[the specification internals](../spec-internals.md) (`INT`). Unless a case says otherwise, the reader has the data
profile and defaults. In inputs `⏎` is LF, `␍` is CR and `⇥` is a tab. Positions are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-DIAG-001 Catalogue of codes, severities and messages

- Clause: 08 §1 to §8, §12; INT Code ranges
- Input: Every code constant of the library.
- Expected: The constants are exactly the codes of chapter 08, each once, with the severity and the message template of
  its table. Only GBLD0024, GBLD0515, GBLD0601 and GBLD0602 are Warnings; all others are Errors.

## TC-DIAG-002 Members of a diagnostic

- Clause: 08 §1; INT Diagnostic shape
- Preconditions: A source name `doc.lode` is given to the reader.
- Input: `a: 1⏎a: 2`.
- Expected: Code GBLD0302, severity Error, message `duplicate key a`, line 2, column 1, byte offset 5, excerpt `a: 2`,
  source `doc.lode`.

## TC-DIAG-003 Columns count UTF-16 code units

- Clause: 08 §9
- Input: `a: "😀" x`, and `a:⇥⇥^`.
- Expected: GBLD0203 at 1:9 with byte offset 10, and GBLD0101 at 1:5.

## TC-DIAG-004 CR LF line endings

- Clause: 08 §9
- Input: `a: 1␍⏎a: 2`.
- Expected: GBLD0302 at 2:1, byte offset 6, excerpt `a: 2`.

## TC-DIAG-005 Excerpt bound

- Clause: 08 §10
- Input: `a: ^` followed by 200 `x`; then `a: ^` followed by 78 `x`, U+1F600 and `y`.
- Expected: The first excerpt has 80 code units starting with `^`. The second has 79, without half a surrogate pair.

## TC-DIAG-006 Excerpt replaces control and bidi characters

- Clause: 08 §10
- Input: `a: ^⇥` followed by U+202E.
- Expected: GBLD0101 with the excerpt `^??`.

## TC-DIAG-007 Long placeholders are cut

- Clause: 08 §10
- Input: A document that writes a key of 100 `k` twice.
- Expected: The message is `duplicate key ` followed by 64 `k` and `...`.

## TC-DIAG-008 Bidi control lint

- Clause: 02 §1; 08 §8; GBLD0601
- Input: `// ‮x⏎a: "⁦y"`, where the two characters are U+202E and U+2066.
- Expected: Data `{a: "⁦y"}` and two GBLD0601 warnings, at 1:4 and 2:5.

## TC-DIAG-009 Order and warnings before an error

- Clause: 08 §11
- Input: `// ‮⏎a: ^`, where the comment holds U+202E.
- Expected: GBLD0601 at 1:4, then GBLD0101 at 2:4, and no data.

## TC-DIAG-010 Dropped diagnostics

- Clause: 08 §11; 05 §2; GBLD0024
- Preconditions: `MaxDiagnostics` is 2.
- Input: A document of two lines: `//`, a space and three U+200E, then `a: 1`.
- Expected: GBLD0601 at 1:4 and at 1:5, then GBLD0024 without a position (line 0, column 0, offset -1, empty excerpt).
  The read succeeds.

## TC-DIAG-011 An error replaces a kept warning

- Clause: 08 §11
- Preconditions: `MaxDiagnostics` is 1.
- Input: A document of two lines: `//`, a space and one U+200E, then `a: ^`.
- Expected: Exactly GBLD0101 at 2:4 and then GBLD0024; the read fails.

## TC-BASE-001 Severity members

- Clause: INT Diagnostic shape
- Input: The values of `LodeDiagnosticSeverity`.
- Expected: `Info`, `Warning`, `Error` in ascending order.

## TC-BASE-002 The core has no dependencies

- Clause: 11 §5; GoldBull design: foundation project without references
- Input: The built core assembly, its dependency manifest and its project file.
- Expected: Only base class library assemblies of the shared framework, no other product, no package, project or
  framework reference.

## TC-BASE-003 The core is safe to trim and publish ahead of time

- Clause: 11 §5
- Input: The metadata of the core assembly.
- Expected: No reflection, emit, expression tree, serializer or loader types, no activation by name, no
  `RequiresUnreferencedCode` or `RequiresDynamicCode` member, and the trimmable and AOT markers.

## TC-BASE-004 The core has no static mutable state

- Clause: GoldBull design
- Input: Every static field of the core assembly.
- Expected: Each is constant or read-only, and none is a concurrent collection, `StringBuilder` or `Random`.

## TC-BASE-005 The generator adds nothing without serializable types

- Clause: 11 §2
- Input: A compilation with one empty class.
- Expected: No generated tree, no diagnostic and no exception.
