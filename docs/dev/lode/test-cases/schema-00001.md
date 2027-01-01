# Test cases: schema loading and validation

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. `Config` is the
schema of chapter 07 section 1. A value is validated against one type, named in `LodeSchemaOptions.TypeName`. In inputs `⏎` is LF. Positions are
line:column of the validated document unless the case says schema.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-SCHEMA-001 Loading the sample schema

- Clause: 07 §1, §9
- Input: The schema of chapter 07 section 1.
- Expected: It loads with the types `Env`, `Listen` and `Config` and no diagnostics.

## TC-SCHEMA-002 Host functions in a schema

- Clause: 07 §1; GBLD0405
- Preconditions: The program registers `host.env`.
- Input: `type T: int⏎let x: (host.env("A"))`.
- Expected: GBLD0405 at load.

## TC-SCHEMA-003 Type lookup and imports

- Clause: 07 §1
- Preconditions: An imported schema declares `A` and itself imports one that declares `B`.
- Input: `import "a.lode" as a⏎type T: {x: A}`, and `type U: {y: B}` after it.
- Expected: `T` resolves; `B` is GBLD0510.

## TC-SCHEMA-004 Unknown and duplicate type names

- Clause: 07 §1; GBLD0510; GBLD0414
- Input: `type T: {a: Nope}`, `type T: int⏎type T: int`, `type int: string`.
- Expected: GBLD0510 at the name; GBLD0414 twice. The schema validates nothing.

## TC-SCHEMA-005 Type cycles

- Clause: 07 §6; 05 §2.3; GBLD0516
- Input: `type A: B⏎type B: A`, `type A: A | int`, then `type N: {next?: N}`.
- Expected: GBLD0516 for the first two; the third loads.

## TC-SCHEMA-006 Empty range

- Clause: 07 §3; GBLD0517
- Input: `type T: int & 5..1`, `type T: list<int> & len(3..2)`.
- Expected: GBLD0517.

## TC-SCHEMA-007 Invalid type terms

- Clause: 07 §3, §4, §6, §9; GBLD0518
- Input: `type T: @date(string)`, `type T: 1.."z"`, `type T: true..false`, `type T: map<int, string>`.
- Expected: GBLD0518 at the term.

## TC-SCHEMA-008 Pattern errors at load

- Clause: 07 §9, §10; GBLD0412; GBLD0027
- Input: `type T: string & =~"("`; then two patterns with `MaxPatterns` 1.
- Expected: GBLD0412, then GBLD0027.

## TC-SCHEMA-009 Defaults that do not fit

- Clause: 07 §5, §9; GBLD0501; GBLD0502
- Input: `type T: {a: int = "x"}`, `type T: {a: int & 1..2 = 3}`.
- Expected: GBLD0501 and GBLD0502 at load.

## TC-SCHEMA-010 Self completing default

- Clause: 07 §5; GBLD0519
- Input: `type Tree: {child: Tree = {}}`.
- Expected: GBLD0519.

## TC-SCHEMA-011 Schema size

- Clause: 05 §2; GBLD0514
- Preconditions: `MaxSchemaBytes` is 64.
- Input: A schema of 65 bytes, given by a resolver.
- Expected: GBLD0514 and the content is not parsed.

## TC-VALID-001 A valid document and its defaults

- Clause: 07 §1, §5
- Input: The satisfying document of section 1 against `Config`.
- Expected: No diagnostics; `listen.host` `127.0.0.1` and `timeout` `30s` are added after the written fields; the input
  value is unchanged.

## TC-VALID-002 Every violation is reported

- Clause: 07 §9; 08 §11
- Input: The failing document of section 9, named `orders.lode`.
- Expected: GBLD0502 at 2:11 with path `replicas` and GBLD0502 at 3:16 with path `listen.port`, sorted, and no value.

## TC-VALID-003 Built-in types convert nothing

- Clause: 07 §2; GBLD0501
- Input: Each built-in type with one matching value and with `"30s"` for `duration`, `1.0` for `int`, `1.0` for `float`.
- Expected: `any` takes all, `number` takes Integer and Number; each mismatch is GBLD0501.

## TC-VALID-004 Constraints and their codes

- Clause: 07 §3; GBLD0502; GBLD0503; GBLD0504; GBLD0508; GBLD0520
- Input: `int & 1..10` with 0; `int & > 5` with 5; `string & =~"^a"` with `b`; `list<int> & len(2)` with `[1]`;
  `"a"` with `b`; `int & != 0` with 0; and `!= 0` with `0.0`.
- Expected: GBLD0502, GBLD0502, GBLD0503, GBLD0504, GBLD0508, GBLD0520, and no error for the last.

## TC-VALID-005 All terms of a conjunction report

- Clause: 07 §3
- Input: `string & len(1..2) & =~"^a"` with `bbb`.
- Expected: GBLD0503 and GBLD0504.

## TC-VALID-006 Constraint on the wrong kind

- Clause: 07 §3; GBLD0501
- Input: `any & 1..5` with `"a"`, `any & len(1)` with 5, `any & =~"a"` with 5.
- Expected: GBLD0501 each.

## TC-VALID-007 Required, optional and closed records

- Clause: 07 §4; GBLD0505; GBLD0506
- Input: `type R: {a: int; b?: int}` with `{}`, `{a: 1; c: 2}`, `{a: 1; b: null}`.
- Expected: GBLD0505 at the map; GBLD0506 at the key `c`; GBLD0501 for the null.

## TC-VALID-008 Lists and maps

- Clause: 07 §4
- Input: `list<int>` with `[1, "a", "b"]`; `map<string & len(1), int>` with `{a: 1; bb: "x"}`.
- Expected: GBLD0501 twice with paths `[1]`, `[2]`; GBLD0504 and GBLD0501.

## TC-VALID-009 Unions

- Clause: 07 §6; GBLD0508
- Input: `"dev" | "prod"` with `test`; `{a: int; b: int = 1} | {a: string; c: int = 2}` with `{a: "x"}`.
- Expected: One GBLD0508; then `{a: "x", c: 2}` without `b`.

## TC-VALID-010 Tagged unions

- Clause: 07 §6; GBLD0509
- Input: `type Route: @Get(H) | @Post(H)` with `@Put({})`; with `@Get({})` where `H` requires `path`; `@Off` with
  `@Off(null)`.
- Expected: GBLD0509 at the tag; GBLD0505 from `H` only; an error.

## TC-VALID-011 Where rules

- Clause: 07 §7; 06 §12; GBLD0507
- Input: `Config` with `env: "prod"` and `replicas: 1`; `type Port: int where (value % 2 == 0)` with 3; two failing
  clauses on one type.
- Expected: GBLD0507 at the map; GBLD0507; two GBLD0507.

## TC-VALID-012 Names of a where clause

- Clause: 06 §12; 07 §7; GBLD0401; GBLD0403; GBLD0408
- Input: A clause that names an unknown field; one that is not a Boolean; `$.b` for an absent optional `b`; bare `b`
  compared with `null`.
- Expected: GBLD0401 at validation and not at load; GBLD0403; GBLD0408; holds.

## TC-VALID-013 Where is skipped after a field failure

- Clause: 07 §9
- Input: `Config` with `replicas: 100` and `env: "prod"`.
- Expected: Only the field violations.

## TC-VALID-014 Validation budget

- Clause: 05 §2.3; 07 §10; GBLD0023
- Preconditions: `MaxValidationSteps` is 100.
- Input: `list<int>` with 1000 elements; a recursive union of records nested 30 deep with default limits.
- Expected: GBLD0023; the second ends within 5 seconds.

## TC-VALID-015 Depth of validation

- Clause: 05 §2.1; 07 §10; GBLD0028
- Preconditions: `MaxEvaluationDepth` is 8.
- Input: `type L: {n?: L}` with a value nested 20 deep.
- Expected: GBLD0028 without a stack overflow.

## TC-VALID-016 Diagnostics bound

- Clause: 05 §2; 08 §11; GBLD0024
- Input: `list<int>` with 1000 strings, default limits.
- Expected: 100 diagnostics and then GBLD0024; validation fails.

## TC-VALID-017 Filled values count

- Clause: 07 §5; GBLD0012
- Preconditions: `MaxNodes` is 10.
- Input: A list of five empty maps against a record with three defaults.
- Expected: GBLD0012.
