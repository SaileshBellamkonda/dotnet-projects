# Test cases: encoding, comments, names, numbers and strings

A clause names a chapter and section of `docs/guide/lode/` by number (`02 §6.1`), a diagnostic code of chapter 08, a
section of [the specification internals](../spec-internals.md) (`INT`), or `GoldBull design` for behaviour of our own.
Unless a case says otherwise, the reader has the data profile and default limits and options. In inputs `⏎` is LF, `␍`
is CR, `⇥` is a tab and `‹XX›` is one raw byte in hexadecimal. Positions are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-LEX-001 Invalid UTF-8

- Clause: 02 §1; 08 §9, §10; GBLD0001
- Input: `a: "‹FF›"`, then `a: "‹ED›‹A0›‹80›"` (an encoded surrogate).
- Expected: GBLD0001 at 1:5 with byte offset 4 and an empty excerpt, and no data. The position is that of the
  first byte of the ill-formed sequence (`FF`, and `ED` in the second input).

## TC-LEX-002 Byte order mark

- Clause: 02 §1; GBLD0002
- Input: the bytes `‹EF›‹BB›‹BF›` followed by `a: 1`.
- Expected: GBLD0002 at 1:1, byte offset 0.

## TC-LEX-003 Noncharacters

- Clause: 02 §1; GBLD0003
- Input: `a: "x"` with U+FFFF, then U+FDD0, in place of `x`; then `//`, a space and U+1FFFE.
- Expected: GBLD0003 each time: at 1:5 for the two strings and 1:4 in the comment.

## TC-LEX-004 Literal control characters

- Clause: 02 §1; GBLD0004
- Input: `a: "‹01›"`, `a: 1 // ‹7F›`, and `a: ‹0C›1`.
- Expected: GBLD0004 at 1:5, 1:9 and 1:4.

## TC-LEX-005 Carriage return without line feed

- Clause: 02 §2; GBLD0005
- Input: `a: 1␍b: 2`, and `a: 1␍⏎b: 2`.
- Expected: The first is GBLD0005 at 1:5. The second is the map `{a: 1, b: 2}`.

## TC-LEX-006 Whitespace and indentation

- Clause: 02 §2
- Input: `⇥a:⇥1⏎      b: 2`, and `a: 1` without a final line ending.
- Expected: `{a: 1, b: 2}` and `{a: 1}`.

## TC-LEX-007 Line and block comments

- Clause: 02 §3
- Input: `// c⏎a: /* x /* y */ z */ 1 // d⏎///// e⏎b: 2`.
- Expected: `{a: 1, b: 2}`, no diagnostics.

## TC-LEX-008 Spanning block comment separates entries

- Clause: 02 §3; 03 §2
- Input: `a: 1 /* x⏎y */ b: 2`, and `a: 1 /* x */ b: 2`.
- Expected: The first is `{a: 1, b: 2}`. The second is GBLD0203 at 1:14.

## TC-LEX-009 Unterminated block comment

- Clause: 02 §3; GBLD0107
- Input: `a: 1 /* x`, and `/* a /* b */`.
- Expected: GBLD0107 at 1:6 and at 1:1.

## TC-LEX-010 Documentation comment

- Clause: 02 §3
- Input: `/// text⏎a: 1`.
- Expected: `{a: 1}`, equal to the document without the comment.

## TC-LEX-011 Entry removal with `/-`

- Clause: 02 §3; 03 §3
- Input: `a: 1⏎/- b: 2⏎c: 3`, `/- x { y: 1 }⏎c: 3`, and `a: 1⏎/- b: ]`.
- Expected: `{a: 1, c: 3}`, `{c: 3}`, and GBLD0201 at 2:7 for the removed entry that is not valid.

## TC-LEX-012 Identifiers and hyphens

- Clause: 02 §4, §4.1, §11
- Input: `build-id: 1⏎_x9: 2⏎a-: 3⏎"content type": 4`; and the characters `$.a` given to the lexer.
- Expected: Keys `build-id`, `_x9`, `a-` and `content type` in this order. `$.a` is the token `$`, `.` and the name
  `a`, with no diagnostic.

## TC-LEX-013 Reserved words as keys

- Clause: 02 §5
- Input: `true: 1⏎null: 2⏎type: "queue"⏎where: "eu"⏎let: 3⏎import: 4`.
- Expected: A map with these six String keys; no diagnostics.

## TC-LEX-014 Characters that start no token

- Clause: 02 §4; 08 §3; GBLD0101
- Input: `a: ^`, and `é: 1`.
- Expected: GBLD0101 at 1:4 and at 1:1. `$` is not such a character (TC-LEX-012).

## TC-LEX-015 Quoted string escapes

- Clause: 02 §6.1
- Input: `a: "\"\\\/\b\f\n\r\t"`, `b: "\u0041\u{1F600}\uD83D\uDE00"`.
- Expected: The code points U+0022, U+005C, U+002F, U+0008, U+000C, U+000A, U+000D, U+0009; then `A` and U+1F600
  twice.

## TC-LEX-016 Invalid escapes

- Clause: 02 §6.1; 08 §3; GBLD0104
- Input: `a: "\q"`, `a: "\u12"`, `a: "\u{110000}"`, `a: "\u{}"`.
- Expected: GBLD0104 at 1:5 for each.

## TC-LEX-017 Escapes that yield no scalar value

- Clause: 02 §6.1; GBLD0105
- Input: `a: "\uD800"`, `a: "\uDC00"`, `a: "\uD800x"`, `a: "\uFFFF"`, `a: "\u{D800}"`.
- Expected: GBLD0105 at 1:5 for each.

## TC-LEX-018 Tab and missing quote

- Clause: 02 §6.1; GBLD0103; GBLD0102
- Input: `a: "x⇥y"`, `a: "x`, and `a: "x⏎b: 1`.
- Expected: GBLD0103 at 1:6, then GBLD0102 at 1:4 twice.

## TC-LEX-019 Raw strings

- Clause: 02 §6.2; 03 §7.2
- Input: `a: r#"^\d+"q""#`, `b: r##"x"#y"##`, `c: r#"1␍⏎2"#`.
- Expected: Strings `^\d+"q"`, `x"#y`, and `1`, LF, `2`.

## TC-LEX-020 Unterminated raw string

- Clause: 02 §6.2; GBLD0106
- Input: `a: r#"x"`, and `a: r##"x"#`.
- Expected: GBLD0106 at 1:4.

## TC-LEX-021 Multi-line string margin

- Clause: 02 §6.3
- Input: `motd: """⏎    Hello,⏎      world⏎⏎    """`.
- Expected: The string `Hello,`, LF, two spaces, `world`, LF, empty last line (so it ends with one LF).

## TC-LEX-022 Multi-line string escapes and line endings

- Clause: 02 §6.3; 03 §7.2
- Input: `a: """␍⏎  x\ty␍⏎  ""\"␍⏎  """;b: 1`.
- Expected: `a` is `x`, tab, `y`, LF, `"""`; `b` is 1.

## TC-LEX-023 Text after the opening delimiter

- Clause: 02 §6.3; GBLD0108
- Input: `a: """x"""`.
- Expected: GBLD0108 at 1:7.

## TC-LEX-024 Line without the margin

- Clause: 02 §6.3; GBLD0109
- Input: `a: """⏎    x⏎  y⏎    """`.
- Expected: GBLD0109 at 3:1.

## TC-LEX-025 Multi-line string not closed

- Clause: 02 §6.3; GBLD0110; GBLD0111
- Input: `a: """⏎x`, then `a: """⏎  x"""⏎  """`.
- Expected: GBLD0110 at 1:4; GBLD0111 at 2:4.

## TC-LEX-026 Raw and multi-line strings as keys or labels

- Clause: 02 §6.3; GBLD0206
- Input: `r#"k"#: 1`, and `a r#"x"# { }`.
- Expected: GBLD0206 at 1:1 and at 1:3.

## TC-LEX-027 Prefix glued to the quote

- Clause: 02 §6.5; 03 §7.1
- Input: `a: b"AA=="`, and `b "x" { }`.
- Expected: `a` is Bytes of one zero octet. The second is `{b: {x: {}}}`.

## TC-LEX-028 Integer forms

- Clause: 02 §7; 04 §4
- Input: `[42, -7, +5, 1_000, 0xFF, 0b1010, -0, 123456789012345678901234567890]`.
- Expected: Integers 42, -7, 5, 1000, 255, 10, 0 and the 30 digit value with every digit.

## TC-LEX-029 Number forms keep their digits

- Clause: 02 §7; 04 §4
- Input: `[19.90, 1E+3, +6.02e23, -0.0, 1_0.5_0]`.
- Expected: Numbers with the normalized text `19.90`, `1e3`, `6.02e23`, `-0.0`, `10.50`.

## TC-LEX-030 Invalid numbers

- Clause: 02 §7; 08 §3; GBLD0112
- Input: `a: 1abc`, `a: 007`, `a: 1__0`, `a: 1_`, `a: 0X1F`, `a: 5-`.
- Expected: GBLD0112 at 1:4 for each.

## TC-LEX-031 Longest token wins

- Clause: 02 §7, §9; 03 §7.1, §7.3; 05 §1.1
- Input: `[2026-12-12, 10:00:00]`, and `a: nullx`.
- Expected: A Date and a Time. The second is a reference, as a word that only starts with a reserved word is an identifier, so it
  is GBLD0301 at 1:4.
