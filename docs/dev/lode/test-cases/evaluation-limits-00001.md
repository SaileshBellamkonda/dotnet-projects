# Test cases: limits of evaluation

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Documents are
read under the full profile. Where a case bounds allocation, it measures the bytes allocated by the evaluating thread.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-ELIMIT-001 Evaluation depth

- Clause: 05 §2.1; GBLD0028
- Preconditions: `MaxEvaluationDepth` is 8.
- Input: `v: (1 + 1 + 1)`, a chain of 20 `+`, and 20 entries that each refer to the next one.
- Expected: The first evaluates. The others are GBLD0028.

## TC-ELIMIT-002 Depth does not depend on entry order

- Clause: 05 §2.1
- Preconditions: `MaxEvaluationDepth` is 8.
- Input: A chain of 20 references, written first target first and then target last.
- Expected: GBLD0028 both times.

## TC-ELIMIT-003 Left-deep chain with default limits

- Clause: 05 §2.1; GBLD0028
- Input: `v: (` followed by 100000 times `1 + ` and `1)`; then the same with 600 times.
- Expected: Only GBLD0028, on line 1, for both, without a stack overflow: the depth limit is reached before
  `MaxExpressionOperators`.

## TC-ELIMIT-004 Operators of one expression

- Clause: 05 §2.1; GBLD0020
- Preconditions: `MaxExpressionOperators` is 3; `MaxEvaluationDepth` is 512.
- Input: `v: (1 + 1 + 1 + 1)`, `v: (1 + 1 + 1 + 1 + 1)`, and `type T: 1 | 2 | 3 | 4 | 5`.
- Expected: The first evaluates. The second is GBLD0020 at the fourth `+`, 1:19, and the third at the fourth
  `|`, 1:23.

## TC-ELIMIT-005 Evaluation steps

- Clause: 05 §2.3; GBLD0016
- Preconditions: `MaxExpressionSteps` is 50.
- Input: `let l: [` with the integers 1 to 100 `]` on line 1 and `v: ([for x in l: x + 1])` on
  line 2.
- Expected: GBLD0016 on line 2, and no data.

## TC-ELIMIT-006 Nested comprehensions terminate

- Clause: 05 §2.2, §5; 06 §11; GBLD0012
- Input: `let l: [` with 100 integers `]` and `v: ([for a in l: [for b in l: [for c in l: [for d in l: 0]]]])`,
  default limits.
- Expected: GBLD0012, as `MaxNodes` is met before `MaxExpressionSteps`, within 10 seconds.

## TC-ELIMIT-007 Copies count as values

- Clause: 05 §2.2; GBLD0012
- Preconditions: `MaxNodes` is 1000.
- Input: `let a: [1,2,3,4,5,6,7,8,9,10]`, `let b: [a,a,a,a,a,a,a,a,a,a]`, `let c: [b,b,b,b,b,b,b,b,b,b]`.
- Expected: GBLD0012.

## TC-ELIMIT-008 Doubling stops before allocation

- Clause: 05 §2.2; GBLD0013; GBLD0021
- Input: `let s0: "` with 1024 `x`, then on the next lines `let s1: (s0 + s0)` up to `let s30: (s29 + s29)`.
  Run it with default limits, then with `MaxStringBytes` 67108864 and `MaxComputedBytes` 1048576. The literal `s0` does
  not count as computed.
- Expected: First GBLD0013 at entry `s13`, 14:15 (`s12` is exactly 4 MiB). Then only GBLD0021, at entry `s10`,
  11:14. Each with less than 64 MiB allocated.

## TC-ELIMIT-009 Huge product of numbers

- Clause: 06 §6.1; 05 §2.2; GBLD0015
- Input: `v: (1e999999999 + 1.5)`, `v: (1e999999999 * 1.5)`, and repeated squaring of a 1000 digit Integer.
- Expected: GBLD0015 before the digits are written out, with less than 16 MiB allocated; `v: (1e999999999 > 1.0)`
  is true.

## TC-ELIMIT-010 Pattern length

- Clause: 05 §2.3; GBLD0022
- Preconditions: `MaxPatternBytes` is 4.
- Input: `v: ("a" =~ "abcd")`, `v: ("a" =~ "abcde")`.
- Expected: The first evaluates; the second is GBLD0022.

## TC-ELIMIT-011 Pattern size

- Clause: 05 §2.3; GBLD0026
- Input: `"a" =~ "a{1000}"`, `"a" =~ "a{1001}"`, `"a" =~ "(a{100}){100}"`, `"a" =~ "a{1000000000}"`.
- Expected: The first evaluates; the others are GBLD0026 and the engine never builds them.

## TC-ELIMIT-012 Number of patterns

- Clause: 05 §2.3; GBLD0027
- Preconditions: `MaxPatterns` is 2.
- Input: Three entries with three distinct patterns; then three entries with one pattern.
- Expected: GBLD0027 at the third pattern; the second document evaluates.

## TC-ELIMIT-013 Matching is linear

- Clause: 05 §2.3
- Input: `"` followed by 100000 `a` and `!" =~ "^(a+)+$"`.
- Expected: false within 5 seconds.

## TC-ELIMIT-014 Depth and key length of computed values

- Clause: 05 §2.1, §2.2; GBLD0011; GBLD0014
- Preconditions: `MaxDepth` 3, `MaxKeyBytes` 4; `host.f` returns a map with the key `abcde`.
- Input: The document `let a: {b: {c: 1}}`, `m: {n: a}` on two lines; then `v: (host.f())`.
- Expected: GBLD0011 at 2:8, the reference that copies the map too deep; then GBLD0014 at the function name, 1:5.

## TC-ELIMIT-015 Termination on generated input

- Clause: 06 §11; 05 §5
- Input: 10000 documents from a seeded generator of references, spreads, comprehensions and operators.
- Expected: Every evaluation returns a result or diagnostics within 1 second each, and no exception escapes.
