# Test cases: limits of reading

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Unless a case
says otherwise, the reader has the data profile and default limits. Where a case bounds allocation, it measures the
bytes allocated by the calling thread during the read. Positions are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-LIMIT-001 Defaults

- Clause: 05 §2
- Input: A new `LodeLimits`.
- Expected: Every member has the default of the table: `MaxDocumentBytes` 16777216, `MaxTotalBytes` 67108864,
  `MaxSchemaBytes` 1048576, `MaxDepth` 64, `MaxEvaluationDepth` 512, `MaxNodes` 1000000, `MaxStringBytes` 4194304,
  `MaxKeyBytes` 1024, `MaxNumberChars` 1024, `MaxExpressionOperators` 1000, `MaxExpressionSteps` 1000000,
  `MaxComputedBytes` 67108864, `MaxPatternBytes` 1024, `MaxPatternSize` 1000, `MaxPatterns` 64,
  `MaxValidationSteps` 10000000, `MaxImports` 16, `MaxImportDepth` 8, `ResolveTimeout` 10 s, `HostTimeout` 10 s,
  `MaxDiagnostics` 100.

## TC-LIMIT-002 A limit cannot be switched off

- Clause: 05 §2
- Input: Set each member to 0, then to -1.
- Expected: An `ArgumentOutOfRangeException` each time.

## TC-LIMIT-003 Request defaults

- Clause: 10 §2
- Input: `LodeLimits.Request`.
- Expected: `MaxDocumentBytes` 1048576, `MaxNodes` 100000, every other member as in TC-LIMIT-001.

## TC-LIMIT-004 Document size

- Clause: 05 §2; GBLD0010
- Preconditions: `MaxDocumentBytes` is 8.
- Input: `a: 12345` (8 bytes) and `a: 123456` (9 bytes); then 17 MiB with default limits.
- Expected: The first reads. The second is GBLD0010 without a position. The third is GBLD0010 with less than 1 MiB
  allocated.

## TC-LIMIT-005 Depth of lists and maps

- Clause: 05 §2.1; GBLD0011
- Preconditions: `MaxDepth` is 2.
- Input: `[[1]]`, `[[[1]]]`, `{a: {b: {}}}`, `a.b.c: 1`, `a "x" "y" { }`, `@t(@t(@t(1)))`.
- Expected: The first reads. The others are GBLD0011: at 1:3 for the lists, 1:9 for the maps, 1:3 for the dotted key
  (the segment that creates the level), 1:3 for the label `x` and 1:6 for the tags (the `(`).

## TC-LIMIT-006 Deep nesting stops early

- Clause: 05 §2, §3; GBLD0011
- Input: 1000000 `[`; then 1000000 `/*`.
- Expected: GBLD0011 at 1:65 for the first and at 1:129 for the second, without a stack overflow and with less
  than 1 MiB allocated.

## TC-LIMIT-007 Value count

- Clause: 05 §2.2; GBLD0012
- Preconditions: `MaxNodes` is 4.
- Input: `[1, 2, 3]`, `[1, 2, 3, 4]`, and the removed entry in `/- a: [1, 2, 3, 4]⏎b: 1` (`⏎` is LF).
- Expected: The first reads. The second is GBLD0012 at 1:11. The third is GBLD0012 at 1:14, as removed entries
  and the root count.

## TC-LIMIT-008 Value count with default limits

- Clause: 05 §2; GBLD0012
- Input: `[` followed by 2000000 times `1,` and `]`.
- Expected: GBLD0012 at the 1000000th element, with less than 256 MiB allocated and no data.

## TC-LIMIT-009 String and bytes length

- Clause: 05 §2.2; GBLD0013
- Preconditions: `MaxStringBytes` is 4.
- Input: `a: "abcd"`, `a: "abcde"`, `a: "ééé"`, `a: x"0102030405"`, `a: r#"abcde"#`, `a: @uri("abcde")`,
  `a: "\u{1F600}x"`.
- Expected: The first reads. Each other is GBLD0013 at 1:4, and `@uri` at its argument, 1:9.

## TC-LIMIT-010 A huge string is refused before it is built

- Clause: 05 §2; GBLD0013
- Input: `a: "`, 5 MiB of `x` and `"`.
- Expected: GBLD0013 at 1:4 with less than 1 MiB allocated.

## TC-LIMIT-011 Key, label and tag name length

- Clause: 05 §2; GBLD0014
- Preconditions: `MaxKeyBytes` is 3.
- Input: `abc: 1`, `abcd: 1`, `"éé": 1`, `a "abcd" { }`, `a.abcd: 1`, `a: @abcd`.
- Expected: The first reads. The others are GBLD0014 at 1:1, 1:1, 1:3, 1:3 and at the `@`, 1:4.

## TC-LIMIT-012 Number and duration length

- Clause: 05 §2.2; GBLD0015
- Preconditions: `MaxNumberChars` is 4.
- Input: `a: 1234`, `a: 12345`, `a: -1234`, `a: 1_000`, `a: 1.234`, `a: 1h30min`, `a: @decimal("12345")`, `a: @duration("1000s")`.
- Expected: The first reads. The others are GBLD0015, as every character counts: at 1:4 for the literals, 1:13
  for the `@decimal` argument and 1:14 for the `@duration` argument.

## TC-LIMIT-013 A huge number is refused before it is parsed

- Clause: 05 §2.2; GBLD0015
- Input: `a: ` followed by 1000000 `9`; `a: @decimal("` followed by 1000000 `9` and `")`.
- Expected: GBLD0015 for both, with less than 1 MiB allocated by the reader for each.

## TC-LIMIT-014 A breach stops the read

- Clause: 05 §2; 08 §11
- Preconditions: `MaxDepth` is 1.
- Input: `a: []⏎b: ^` (`⏎` is LF).
- Expected: Only GBLD0011 at 1:4, and no data.

## TC-LIMIT-015 Comment nesting has its own count

- Clause: 05 §2.1; GBLD0011
- Preconditions: `MaxDepth` is 2.
- Input: `a: {} /* /* */ */` and `a: {} /* /* /* */ */ */`.
- Expected: The first reads. The second is GBLD0011 at 1:13.

## TC-LIMIT-016 The root counts as a value

- Clause: 05 §2.2; GBLD0012
- Preconditions: `MaxNodes` is 2.
- Input: `a: 1`, and `a: 1;b: 2`.
- Expected: The first reads. The second is GBLD0012.
