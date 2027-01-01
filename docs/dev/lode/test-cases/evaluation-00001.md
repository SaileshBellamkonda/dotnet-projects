# Test cases: names, references, let, spread and order

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Every document
is read under the full profile with default limits. In inputs `⏎` is LF. Positions are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-EVAL-001 Result holds data only

- Clause: 06 §1; 05 §1.2
- Input: The sample document of chapter 06 section 1.
- Expected: The data of its result; no `let` entry, and the value written compact reads under the data profile.

## TC-EVAL-002 Lookup from the inside out

- Clause: 06 §2.1
- Input: `x: 1⏎a { x: 2; y: (x) }⏎b { y: (x) }⏎c { x: 3; y: ($.x) }`.
- Expected: `a.y` is 2, `b.y` is 1, `c.y` is 1.

## TC-EVAL-003 References without parentheses

- Clause: 02 §11; 03 §8
- Input: `listen { port: 80 }⏎port: $.listen.port⏎p: listen["port"]⏎l: [1, 2]⏎i: l[1]`.
- Expected: `port` 80, `p` 80, `i` 2.

## TC-EVAL-004 Order independence

- Clause: 06 §1
- Input: `a: (b + 1)⏎b: 2`, and the same two entries swapped.
- Expected: `a` is 3 and `b` is 2 in both.

## TC-EVAL-005 Unknown name

- Clause: 06 §1, §2.1; GBLD0401
- Input: `a: (nosuch)`, `a: (false ? nosuch : 1)`.
- Expected: GBLD0401 at the name: 1:5 and 1:13.

## TC-EVAL-006 Missing member or element

- Clause: 06 §2.2; GBLD0408
- Input: `m: {}⏎l: [1]` plus `v: (m.x)`, `v: (l[1])`, `v: (l[-1])`, `v: (l["a"])`, `v: (m[0])`, `v: ($.l.x)`.
- Expected: GBLD0408 at the access for each.

## TC-EVAL-007 Keys that are not identifiers

- Clause: 06 §2.2
- Input: `"content type": "t"⏎v: ($["content type"])`.
- Expected: `v` is `t`.

## TC-EVAL-008 Cycles

- Clause: 06 §2.3; GBLD0402
- Input: `let a: (b + 1)⏎let b: (a + 1)`, `port: (port + 1)`, `m { x: m }`.
- Expected: GBLD0402 at the reference that closes each cycle: 2:9, 1:8 and 1:8.

## TC-EVAL-009 A skipped branch forms no cycle

- Clause: 06 §2.3
- Input: `a: (true ? 1 : a)`.
- Expected: `a` is 1.

## TC-EVAL-010 Let bindings

- Clause: 06 §3, §2.2
- Input: `let n: 2⏎a { v: (n) }`; then `let n: 2⏎v: ($.n)`.
- Expected: The first gives `a.v` 2 without `n`. The second is GBLD0408.

## TC-EVAL-011 Unused let is evaluated

- Clause: 06 §1; GBLD0407
- Input: `let x: (1 / 0)⏎a: 1`.
- Expected: GBLD0407.

## TC-EVAL-012 First error in document order

- Clause: 06 §1
- Input: `a: (1 / 0)⏎b: (1 + "x")`.
- Expected: Only GBLD0407.

## TC-EVAL-013 Scope rule

- Clause: 03 §8; 08 §6; GBLD0414
- Input: `let a: 1⏎let a: 2`, `let a: 1⏎a: 2`, `type T: int⏎type T: int`, `type int: string`,
  `type R: {a: int; a: int}`, `import "x" as a⏎a: 1`.
- Expected: GBLD0414 at the second name for each; no resolver is called.

## TC-EVAL-014 Spread of maps and lists

- Clause: 06 §4
- Input: The sample document of chapter 06 section 4.
- Expected: `service {retries: 3; name: "orders"}` and `tags: ["prod", "eu"]`.

## TC-EVAL-015 Spread of another kind

- Clause: 06 §4; GBLD0409
- Input: `a: [...1]`, `...[1]` as a map entry, `b: [...{}]`.
- Expected: GBLD0409 at the `...`.

## TC-EVAL-016 Spread gives a duplicate key

- Clause: 06 §4; GBLD0302
- Input: `let c: {x: 1}⏎m { ...c; x: 2 }`.
- Expected: GBLD0302.

## TC-EVAL-017 Spread keys are not found by name

- Clause: 06 §2.1
- Input: `let c: {x: 1}⏎m { ...c; y: (x) }`.
- Expected: GBLD0401.

## TC-EVAL-018 Type declarations are left out

- Clause: 06 §1; 13 §1.2
- Input: `type P: int⏎where (value > 0)⏎port: -1`.
- Expected: `{port: -1}`, no validation.

## TC-EVAL-019 Data documents are unchanged under the full profile

- Clause: 05 §1.2
- Input: Every valid data-profile document of the lexical, grammar and data model cases, including keys `let`, `type`,
  `import` and `where`.
- Expected: The full-profile result equals the data-profile result.

## TC-EVAL-020 Profile directive under the full profile

- Clause: 05 §1.1; GBLD0301
- Input: `%profile data⏎a: (1)`, and `%profile full⏎a: (1)`.
- Expected: The first is GBLD0301; the second gives `a` 1.

## TC-STDLIB-001 Length

- Clause: 06 §8
- Input: `len("é😀")`, `len(b"Cg==")`, `len([1, 2])`, `len({a: 1})`.
- Expected: 2, 1, 2, 1.

## TC-STDLIB-002 Keys and merge

- Clause: 06 §8
- Input: `keys({b: 1; a: 2})`, `merge({a: 1; b: {x: 1}}, {c: 3; b: {y: 2}})`, `merge({a: 1})`.
- Expected: `["b", "a"]`; `{a: 1, b: {y: 2}, c: 3}` in this order; `{a: 1}`.

## TC-STDLIB-003 Join and split

- Clause: 06 §8
- Input: `join(["a", "b"], "-")`, `join([], "-")`, `split("a,,b", ",")`, `split("ab", ",")`.
- Expected: `a-b`, the empty string, `["a", "", "b"]`, `["ab"]`.

## TC-STDLIB-004 Case and trim

- Clause: 06 §8
- Input: `upper("straße i")`, `lower("ÀB")`, `trim(" \t\r\n a b \n")`.
- Expected: `STRAßE I` under any culture, `àb`, `a b`.

## TC-STDLIB-005 String

- Clause: 06 §8, §5
- Input: `string(90min)`, `string(true)`, `string(@ip("2001:DB8::1"))`.
- Expected: `1h30min`, `true`, `2001:db8::1`.

## TC-STDLIB-006 Unknown function

- Clause: 06 §1, §8; GBLD0404
- Input: `a: (nosuch(1))`, `a: (false ? nosuch() : 1)`.
- Expected: GBLD0404 at the function name.

## TC-STDLIB-007 Wrong arguments

- Clause: 06 §8; GBLD0406
- Input: `len(1)`, `len()`, `upper("a", "b")`, `join([1], "-")`, `split("a", "")`, `string(null)`, `merge()`.
- Expected: GBLD0406 at the function name for each.

## TC-STDLIB-008 A key does not hide a function

- Clause: 06 §8
- Input: `len: 5⏎v: (len("ab"))`.
- Expected: `v` is 2.
