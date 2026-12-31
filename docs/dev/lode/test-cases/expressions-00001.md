# Test cases: expression syntax and operators

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Every document
is read under the full profile with default limits and no host function or resolver. An expression `e` stands for the
document `v: (e)`, and its result is the value of `v`. Positions are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-EXPR-001 Precedence and grouping

- Clause: 06 §6; 03 §8
- Input: `1 + 2 * 3`, `(1 + 2) * 3`, `10 - 4 - 3`, `true || false && false`, `false ? 1 : true ? 2 : 3`,
  `null ?? null ?? 4`.
- Expected: 7, 9, 3, true, 2, 4.

## TC-EXPR-002 Minus sign and names

- Clause: 02 §4.1; 03 §7.1; GBLD0208
- Input: The document `a: 5`, `b: 2`, `a-b: 9`, `x: (a - b)`, `y: (a-b)`, `z: (-1)`, `w: (-a)`; then `(a -b)`.
- Expected: x 3, y 9, z -1, w -5. The last is GBLD0208 at the `-`.

## TC-EXPR-003 Longest token in expressions

- Clause: 02 §9
- Input: `true ? 10:00:00 : 12:00:00`, `2026-12-12 == 2026-12-12`.
- Expected: The Time 10:00:00 and true.

## TC-EXPR-004 Expressions only where they may stand

- Clause: 06 §1; 03 §8; GBLD0201
- Input: `v: 1 + 2`, `v: @T([1 + 2])`, and `v: @C({r: (1 + 2)})`.
- Expected: GBLD0203 at the `+`: 1:6 for the first and 1:10 for the second. The third is Tagged `C` with
  `{r: 3}`.

## TC-EXPR-005 Arithmetic on Integer and Number

- Clause: 06 §6.1
- Input: `7 / 2`, `-7 / 2`, `-7 % 2`, `7 % -2`, `1 + 1.5`, `1.20 + 1.3`, `1.5 * 1.5`, `5.5 % 2`,
  `99999999999999999999 * 99999999999999999999`.
- Expected: 3, -3, -1, 1, `2.5`, `2.50`, `2.25`, `1.5`, `9999999999999999999800000000000000000001`.

## TC-EXPR-006 Quotient that does not end

- Clause: 06 §6.1
- Input: `1.0 / 3`, `2.0 / 3`.
- Expected: `0.` followed by 34 `3`; `0.` followed by 33 `6` and `7`.

## TC-EXPR-007 Joining strings and lists

- Clause: 06 §6.1
- Input: `"a" + "b"`, `[1] + [2]`.
- Expected: `ab` and `[1, 2]`.

## TC-EXPR-008 Durations and timestamps

- Clause: 06 §6.1
- Input: `1h + 30min`, `1h - 2h`, `10s * 3`, `3 * 10s`, `1min / 2`, `1min / 30s`, `-(5s)`,
  `2026-12-12T09:00:00+02:00 + 1h`, `2026-12-12T10:00:00Z - 2026-12-12T09:00:00Z`.
- Expected: `1h30min`, `-1h`, `30s`, `30s`, `30s`, the Number 2, `-5s`, `2026-12-12T10:00:00+02:00`, `1h`.

## TC-EXPR-009 Arithmetic errors

- Clause: 06 §6.1; GBLD0407
- Input: `1 / 0`, `1 % 0`, `1.0 / 0`, `1s / 0`, `1s * 0.00000001`, `10000000d * 10000000`,
  `9999-12-31T23:00:00Z + 2h`.
- Expected: GBLD0407 at the operator for each.

## TC-EXPR-010 Operators that do not apply

- Clause: 06 §6, §6.1; GBLD0403
- Input: `1 + "a"`, `@f64("inf") + 1`, `true + true`, `!1`, `-"a"`, `1 && true`, `1 ? 2 : 3`, `"a" < 1`,
  `@f64("inf") < 1`, `1s + 1`.
- Expected: GBLD0403 at the operator for each.

## TC-EXPR-011 Short circuit

- Clause: 06 §6
- Input: `false && (1 / 0 == 1)`, `true || (1 / 0 == 1)`, `1 ?? (1 / 0)`, `true ? 1 : 1 / 0`.
- Expected: false, true, 1 and 1.

## TC-EXPR-012 Equality and order differ

- Clause: 06 §6; 04 §6
- Input: `1 == 1.0`, `19.9 == 19.90`, `1 != "1"`, `1 <= 1.0`, `1 >= 1.0`, `"a" < "b"`, `1h > 59min`,
  `2026-12-12T10:00:00+01:00 <= 2026-12-12T09:00:00Z`.
- Expected: false, false, true, true, true, true, true, true.

## TC-EXPR-013 Pattern match

- Clause: 06 §6; 05 §2.3
- Input: `"abc" =~ "b"`, `"abc" =~ "^b"`.
- Expected: true and false.

## TC-EXPR-014 Invalid pattern

- Clause: 05 §2.3; GBLD0412
- Input: `"a" =~ "("`, `"a" =~ r#"(a)\1"#`, `"a" =~ "(?=a)"`.
- Expected: GBLD0412 for each.

## TC-EXPR-015 Interpolation

- Clause: 06 §5; 02 §6.4
- Input: `t"${"a"}-${true}-${2}-${1.50}-${90min}-${2026-12-12}-\$${1}$"`.
- Expected: `a-true-2-1.50-1h30min-2026-12-12-$1$`.

## TC-EXPR-016 Interpolation of a value without text

- Clause: 06 §5; GBLD0403
- Input: `t"${null}"`, `t"${[1]}"`, `t"${b""}"`, `t"${@f64("nan")}"`, `t"${@T}"`.
- Expected: GBLD0403 for each.

## TC-EXPR-017 Plain strings do not interpolate

- Clause: 06 §5; 05 §1.2
- Input: `"${x}"`.
- Expected: The five characters `${x}`.

## TC-EXPR-018 Comprehensions

- Clause: 06 §7
- Input: `[for p in [8000, 8001, 9000] if p < 9000: {port: p}]`, `[for x in []: x]`.
- Expected: `[{port: 8000}, {port: 8001}]` and `[]`.

## TC-EXPR-019 Comprehension over a non list

- Clause: 06 §7; GBLD0403
- Input: `[for x in {a: 1}: x]`, `[for x in [1] if x: x]`.
- Expected: GBLD0403 for both.
