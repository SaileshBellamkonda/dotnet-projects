# Test cases: the pretty writer

A clause names a chapter and section of `docs/guide/lode/` by number. The input of a case is a data model value, given
as a Lode document that is read first, and the expected text is the bytes written. In expected texts `⏎` is LF.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-WRITE-001 Entries and nesting

- Clause: 09 §4.4
- Input: `name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"]`.
- Expected: `name: "api"⏎listen: {⏎  host: "0.0.0.0"⏎  port: 8080⏎}⏎tags: [⏎  "a"⏎  "b"⏎]⏎`.

## TC-WRITE-002 Empty values and roots

- Clause: 09 §4.2, §4.4
- Input: `a:{};b:[]`, then `{}`, `[1]`, `42`.
- Expected: `a: {}⏎b: []⏎`, `{}⏎`, `[⏎  1⏎]⏎` and `42⏎`.

## TC-WRITE-003 Tags

- Clause: 09 §4.2, §4.4
- Input: `shape:@Circle({r:2.5});off:@Off;n:@N(null);l:@L([1])`.
- Expected: `shape: @Circle({⏎  r: 2.5⏎})⏎off: @Off⏎n: @N(null)⏎l: @L([⏎  1⏎])⏎`.

## TC-WRITE-004 Keys

- Clause: 09 §4.2
- Input: `true: 1⏎"a.b": 2⏎"content type": 3⏎"": 4`.
- Expected: `true: 1⏎"a.b": 2⏎"content type": 3⏎"": 4⏎`.

## TC-WRITE-005 Literal before tag

- Clause: 09 §4, §4.1
- Input: `[@duration("90min"), @datetime("2026-12-12T09:30:00.500-00:00"), @date("2026-12-12"), @time("09:30:00.000"),
  @decimal("1E+3"), @decimal("1"), @hex("0A")]`.
- Expected: The elements `1h30min`, `2026-12-12T09:30:00.5Z`, `2026-12-12`, `09:30:00`, `1e3`, `@decimal("1")` and
  `b"Cg=="`, one per line.

## TC-WRITE-006 Values without a literal

- Clause: 09 §4.1
- Input: `[@f64("-inf"), @uuid("6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11"), @ip("2001:DB8:0:0:0:0:0:1"),
  @uri("HTTP://a")]`.
- Expected: `@f64("-inf")`, the uuid in lower case, `@ip("2001:db8::1")` and `@uri("HTTP://a")`.

## TC-WRITE-007 Durations

- Clause: 04 §3; 09 §4.1
- Input: `[90min, 0s, 1500ms, -25h, 0.0001ms, 1.5ms]`.
- Expected: `1h30min`, `0s`, `1s500ms`, `-1d1h`, `0.0001ms`, `1.5ms`.

## TC-WRITE-008 Integers and numbers

- Clause: 09 §4.1
- Input: `[+5, -0, 0xFF, 1_000, 19.90, 1E+03, -0.0, 1e00]`.
- Expected: `5`, `0`, `255`, `1000`, `19.90`, `1e3`, `-0.0`, `1e0`.

## TC-WRITE-009 String escapes

- Clause: 09 §4.1
- Input: A String of `"`, `\`, `/`, backspace, form feed, LF, CR, tab, U+0001, U+007F, U+202E, `é` and U+1F600.
- Expected: `"\"\\/\b\f\n\r\t\u0001\u007f\u202eé😀"`.

## TC-WRITE-010 No comments, shorthands or directives

- Clause: 09 §4, §5
- Input: `%lode 1⏎// c⏎a.b: r#"x"#⏎k "l" { }`.
- Expected: `a: {⏎  b: "x"⏎}⏎k: {⏎  l: {}⏎}⏎`, with no header line.

## TC-WRITE-011 Entry order is kept

- Clause: 04 §2; 09 §4.5
- Input: `b: 1⏎a: 2`.
- Expected: `b: 1⏎a: 2⏎`.

## TC-WRITE-012 Output reads back equal

- Clause: 09 §4; 11 §1
- Input: The value of TC-MODEL-001, nested in a map, a list and a tag payload.
- Expected: Reading the pretty text gives an equal value with no diagnostics.

## TC-WRITE-013 The writer writes UTF-8 to a buffer writer

- Clause: 11 §1
- Input: A 100 KiB String through an `IBufferWriter<byte>` that returns spans of 16 bytes at least.
- Expected: The complete text, without a byte order mark, that reads back equal.

## TC-WRITE-014 Strings that have no text

- Clause: 09 §4.1; GBLD0310
- Input: A model built by a program with U+FFFF, U+FDD0 or a lone U+D800 in a String, in a key and in a tag argument,
  each after a valid entry.
- Expected: GBLD0310 without a position for each, and nothing written.
